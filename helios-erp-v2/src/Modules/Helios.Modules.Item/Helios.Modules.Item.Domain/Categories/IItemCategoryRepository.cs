using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Domain.Categories;

/// <summary>
/// Zugriff auf Artikelkategorien. Implementierungen liefern nur Kategorien des aktuellen
/// Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IItemCategoryRepository : IRepository<ItemCategory, ItemCategoryId>
{
    /// <summary>Alle nicht gelöschten Artikelkategorien des Mandanten.</summary>
    Task<IReadOnlyList<ItemCategory>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Einträge der Maske «Artikel», die auf diesen Eintrag verweisen.</summary>
    Task<int> CountItemsAsync(ItemCategoryId id, CancellationToken cancellationToken = default);
}
