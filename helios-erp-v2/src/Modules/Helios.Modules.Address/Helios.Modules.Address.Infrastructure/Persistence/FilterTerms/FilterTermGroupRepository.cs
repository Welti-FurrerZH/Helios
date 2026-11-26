using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Address.Infrastructure.Persistence.FilterTerms;

/// <summary>
/// Datenzugriff auf die Gruppen der Filterbegriffe. Mandanten- und Löschfilter der Gruppen
/// sowie das Mitladen der Begriffe sind im Modell hinterlegt und gelten für jede Abfrage ausser
/// <see cref="ListIncludingDeletedAsync"/>. Die Begriffe tragen keinen Löschfilter: Eine Gruppe
/// wird mit allen ihren Begriffen geladen, auch den gelöschten.
/// </summary>
internal sealed class FilterTermGroupRepository(
    AddressDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IFilterTermGroupRepository
{
    private DbSet<FilterTermGroup> Groups => context.Set<FilterTermGroup>();

    public Task<FilterTermGroup?> GetByIdAsync(FilterTermGroupId id, CancellationToken cancellationToken = default) =>
        Groups.FirstOrDefaultAsync(group => group.Id == id, cancellationToken);

    public async Task AddAsync(FilterTermGroup entity, CancellationToken cancellationToken = default) =>
        await Groups.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Gruppen werden von EF Core verfolgt; geänderte Felder und neue Begriffe erkennt
    /// es selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(FilterTermGroup entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Groups.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: Die Zeile bleibt mit ihren Begriffen als Historie erhalten.</summary>
    public void Remove(FilterTermGroup entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(FilterTermGroupId id, CancellationToken cancellationToken = default) =>
        Groups.AnyAsync(group => group.Id == id, cancellationToken);

    public async Task<IReadOnlyList<FilterTermGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        await Groups.ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FilterTermGroup>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default)
    {
        // Ohne die Filter des Modells muss der Mandant hier ausdrücklich eingeschränkt werden;
        // die mitgeladenen Begriffe gehören zum Mandanten ihrer Gruppe.
        // Nur lesen: Diese Instanzen (auch gelöschte) sollen nie versehentlich gespeichert werden.
        var tenantId = context.CurrentTenantId;
        return await Groups
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
