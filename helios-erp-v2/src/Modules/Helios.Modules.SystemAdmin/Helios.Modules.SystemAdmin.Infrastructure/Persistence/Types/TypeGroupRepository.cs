using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Types;

/// <summary>
/// Datenzugriff auf Typen. Mandanten- und Löschfilter der Typen sowie das Mitladen der Werte
/// sind im Modell hinterlegt und gelten für jede Abfrage. Die Werte tragen keinen Löschfilter:
/// ein Typ wird mit allen seinen Werten geladen, auch den gelöschten.
/// </summary>
internal sealed class TypeGroupRepository(
    SystemAdminDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ITypeGroupRepository
{
    private DbSet<TypeGroup> Groups => context.Set<TypeGroup>();

    public async Task<IReadOnlyList<TypeGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        await Groups.ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<TypeGroup?> GetByIdAsync(TypeGroupId id, CancellationToken cancellationToken = default) =>
        Groups.FirstOrDefaultAsync(group => group.Id == id, cancellationToken);

    public Task<TypeGroup?> FindByKeyAsync(int key, CancellationToken cancellationToken = default) =>
        Groups.AsNoTracking().FirstOrDefaultAsync(group => group.Key == key, cancellationToken);

    /// <summary>
    /// Zählt auch gelöschte Typen mit, damit deren Schlüssel nicht neu vergeben wird. Vergeben
    /// zwei Anfragen gleichzeitig denselben Schlüssel, lässt der eindeutige Index nur eine zu;
    /// die andere erhält beim Speichern einen Konflikt (HTTP 409).
    /// </summary>
    public async Task<int> NextKeyAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = context.CurrentTenantId;
        var highest = await Groups
            .IgnoreQueryFilters()
            .Where(group => group.TenantId == tenantId)
            .MaxAsync(group => (int?)group.Key, cancellationToken)
            .ConfigureAwait(false);

        return Math.Max(highest ?? 0, TypeGroup.FirstNewKey - 1) + 1;
    }

    public async Task AddAsync(TypeGroup group, CancellationToken cancellationToken = default) =>
        await Groups.AddAsync(group, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Typen werden von EF Core verfolgt; geänderte Felder und neue Werte erkennt es
    /// selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(TypeGroup group)
    {
        if (context.Entry(group).State == EntityState.Detached)
        {
            Groups.Update(group);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt mit ihren Werten als Historie erhalten.</summary>
    public void Remove(TypeGroup group)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        group.MarkDeleted(clock.UtcNow, actor);
    }
}
