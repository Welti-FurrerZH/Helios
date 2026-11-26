using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Domain.Groups;

/// <summary>
/// Zugriff auf Artikelgruppen. Implementierungen liefern nur Gruppen des aktuellen
/// Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IItemGroupRepository : IRepository<ItemGroup, ItemGroupId>
{
    /// <summary>Alle nicht gelöschten Artikelgruppen des Mandanten.</summary>
    Task<IReadOnlyList<ItemGroup>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Einträge der Maske «Artikel», die auf diesen Eintrag verweisen.</summary>
    Task<int> CountItemsAsync(ItemGroupId id, CancellationToken cancellationToken = default);
}
