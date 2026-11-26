using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Address.Infrastructure.Persistence.Salutations;

/// <summary>
/// Datenzugriff auf Anreden. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten
/// für jede Abfrage ausser <see cref="ListIncludingDeletedAsync"/>.
/// </summary>
internal sealed class SalutationRepository(
    AddressDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ISalutationRepository
{
    private DbSet<Salutation> Items => context.Set<Salutation>();

    public Task<Salutation?> GetByIdAsync(SalutationId id, CancellationToken cancellationToken = default) =>
        Items.FirstOrDefaultAsync(salutation => salutation.Id == id, cancellationToken);

    public async Task AddAsync(Salutation entity, CancellationToken cancellationToken = default) =>
        await Items.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Anreden werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(Salutation entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Items.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(Salutation entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(SalutationId id, CancellationToken cancellationToken = default) =>
        Items.AnyAsync(salutation => salutation.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Salutation>> ListAsync(CancellationToken cancellationToken = default) =>
        await Items.ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Salutation>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default)
    {
        // Ohne die Filter des Modells muss der Mandant hier ausdrücklich eingeschränkt werden.
        // Nur lesen: Diese Instanzen (auch gelöschte) sollen nie versehentlich gespeichert werden.
        var tenantId = context.CurrentTenantId;
        return await Items
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(salutation => salutation.TenantId == tenantId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
