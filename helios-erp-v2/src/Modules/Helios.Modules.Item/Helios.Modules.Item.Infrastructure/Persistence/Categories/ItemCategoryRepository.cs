using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Categories;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Item.Infrastructure.Persistence.Categories;

/// <summary>
/// Datenzugriff auf Artikelkategorien. Mandanten- und Löschfilter sind im Modell hinterlegt
/// und gelten für jede Abfrage.
/// </summary>
internal sealed class ItemCategoryRepository(
    ItemDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IItemCategoryRepository
{
    private DbSet<ItemCategory> Categories => context.Set<ItemCategory>();

    public Task<ItemCategory?> GetByIdAsync(ItemCategoryId id, CancellationToken cancellationToken = default) =>
        Categories.FirstOrDefaultAsync(category => category.Id == id, cancellationToken);

    public async Task AddAsync(ItemCategory entity, CancellationToken cancellationToken = default) =>
        await Categories.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Kategorien werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(ItemCategory entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Categories.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(ItemCategory entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(ItemCategoryId id, CancellationToken cancellationToken = default) =>
        Categories.AnyAsync(category => category.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ItemCategory>> ListAsync(CancellationToken cancellationToken = default) =>
        await Categories.ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Der Abfragefilter beschränkt bereits auf die Firma und auf nicht gelöschte Zeilen.</summary>
    public Task<int> CountItemsAsync(ItemCategoryId id, CancellationToken cancellationToken = default) =>
        context.Set<ItemDefinition>().CountAsync(entry => entry.CategoryId == id, cancellationToken);
}
