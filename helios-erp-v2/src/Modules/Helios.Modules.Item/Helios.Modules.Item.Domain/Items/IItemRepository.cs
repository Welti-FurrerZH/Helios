using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Domain.Items;

/// <summary>Einschränkungen einer Suche nach Artikeln. Ohne Angabe gilt eine Einschränkung nicht.</summary>
/// <param name="Text">
/// Suchtext; gefunden wird, wer ihn in der Bezeichnung (in einer der vier Sprachen) oder in einer
/// der fünf Artikelnummern enthält, ohne Rücksicht auf Gross- und Kleinschreibung.
/// </param>
/// <param name="IsActive">Nur aktive (<c>true</c>) oder nur nicht aktive (<c>false</c>) Artikel.</param>
/// <param name="GroupId">Nur Artikel dieser Gruppe.</param>
/// <param name="CategoryId">Nur Artikel dieser Kategorie.</param>
/// <param name="GroupTypeNumber">
/// Nur Artikel, deren (nicht gelöschte) Gruppe diesen Typ trägt (Nummer im Typ 1078). Artikel
/// ohne Gruppe gehören dann nicht dazu.
/// </param>
/// <param name="ExcludeHelperItems">Artikel mit einer 4. Artikelnummer (Hilfsartikel) weglassen.</param>
/// <param name="Skip">Anzahl der Treffer, die übersprungen werden.</param>
/// <param name="Take">Höchstzahl der gelieferten Treffer.</param>
public sealed record ItemSearchCriteria(
    string? Text,
    bool? IsActive,
    ItemGroupId? GroupId,
    ItemCategoryId? CategoryId,
    int? GroupTypeNumber,
    bool ExcludeHelperItems,
    int Skip,
    int Take);

/// <summary>Ein Ausschnitt der Treffer einer Suche und die Anzahl aller Treffer.</summary>
public sealed record ItemSearchResult(IReadOnlyList<ItemDefinition> Items, int TotalCount);

/// <summary>
/// Zugriff auf Artikel. Implementierungen liefern nur Artikel des aktuellen Mandanten, die
/// nicht gelöscht sind.
/// </summary>
public interface IItemRepository : IRepository<ItemDefinition, ItemId>
{
    /// <summary>
    /// Sucht Artikel und liefert einen Ausschnitt, sortiert nach Artikelnummer, dann Bezeichnung.
    /// Gesucht und geblättert wird in der Datenbank.
    /// </summary>
    Task<ItemSearchResult> SearchAsync(ItemSearchCriteria criteria, CancellationToken cancellationToken = default);

    /// <summary>
    /// Anzahl der nicht gelöschten Preise der Maske «Artikelpreise», die auf diesen Artikel
    /// verweisen. Preise einer gelöschten Periode (oder Preisliste) zählen nicht: Sie gelten nicht
    /// mehr und sind in der Maske nicht mehr erreichbar.
    /// </summary>
    Task<int> CountPricesAsync(ItemId id, CancellationToken cancellationToken = default);
}
