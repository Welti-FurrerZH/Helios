using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Helios.Shared.Infrastructure.Persistence;

/// <summary>
/// Setzt beim Speichern Mandant und Audit-Felder und wandelt das Löschen eines
/// Aggregats in ein Soft Delete um.
/// </summary>
/// <remarks>
/// Bereits gesetzte Erstell-Angaben bleiben erhalten. Damit kann die Datenübernahme
/// die Audit-Angaben des Altsystems mitgeben.
/// </remarks>
public sealed class AuditingInterceptor(
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ITenantContext tenantContext) : SaveChangesInterceptor
{
    /// <summary>Name für Audit-Einträge ohne angemeldeten Benutzer (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Stamp(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = clock.UtcNow;
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    if (entry.Entity is ITenantStamp { TenantId: var tenantId } tenantStamp
                        && tenantId == Guid.Empty
                        && tenantContext.HasTenant)
                    {
                        tenantStamp.SetTenant(tenantContext.CurrentTenant.Value);
                    }

                    if (entry.Entity is ITenantStamp { TenantId: var assigned } && assigned == Guid.Empty)
                    {
                        // Eine Zeile ohne Mandant wäre für jede Anfrage ohne Mandant sichtbar.
                        throw new InvalidOperationException(
                            $"{entry.Metadata.ClrType.Name} kann nicht ohne Mandant gespeichert werden.");
                    }

                    if (entry.Entity is IAuditStamp created && created.CreatedAt == default)
                    {
                        created.SetCreated(now, actor);
                    }

                    break;

                case EntityState.Modified:
                    if (entry.Entity is IAuditStamp modified)
                    {
                        modified.SetModified(now, actor);
                    }

                    break;

                case EntityState.Deleted:
                    if (entry.Entity is ISoftDeleteStamp deleted)
                    {
                        entry.State = EntityState.Modified;
                        deleted.MarkDeleted(now, actor);
                        (entry.Entity as IAuditStamp)?.SetModified(now, actor);
                    }

                    break;
            }
        }
    }
}
