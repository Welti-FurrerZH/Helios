using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Item.Infrastructure.Persistence.Groups;

/// <summary>
/// Datenzugriff auf Artikelgruppen. Mandanten- und Löschfilter sind im Modell hinterlegt
/// und gelten für jede Abfrage.
/// </summary>
internal sealed class ItemGroupRepository(
    ItemDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IItemGroupRepository
{
    private DbSet<ItemGroup> Groups => context.Set<ItemGroup>();

    public Task<ItemGroup?> GetByIdAsync(ItemGroupId id, CancellationToken cancellationToken = default) =>
        Groups.FirstOrDefaultAsync(group => group.Id == id, cancellationToken);

    public async Task AddAsync(ItemGroup entity, CancellationToken cancellationToken = default) =>
        await Groups.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Gruppen werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(ItemGroup entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Groups.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(ItemGroup entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(ItemGroupId id, CancellationToken cancellationToken = default) =>
        Groups.AnyAsync(group => group.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ItemGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        await Groups.ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Der Abfragefilter beschränkt bereits auf die Firma und auf nicht gelöschte Zeilen.</summary>
    public Task<int> CountItemsAsync(ItemGroupId id, CancellationToken cancellationToken = default) =>
        context.Set<ItemDefinition>().CountAsync(entry => entry.GroupId == id, cancellationToken);
}
