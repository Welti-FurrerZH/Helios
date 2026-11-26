using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Domain.Prices;

/// <summary>
/// Zugriff auf Preislisten. Implementierungen liefern nur Listen des aktuellen Mandanten, die
/// nicht gelöscht sind.
/// </summary>
public interface IPriceListRepository : IRepository<PriceList, PriceListId>
{
    /// <summary>Alle Preislisten (im Altsystem einige Dutzend).</summary>
    Task<IReadOnlyList<PriceList>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Die Preisliste mit diesem Schlüssel des Altsystems (<c>tblItemPrice.intPriceID</c>).</summary>
    Task<PriceList?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Zugriff auf die Gültigkeitsperioden der Preislisten. Implementierungen liefern nur Perioden
/// des aktuellen Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IPriceListPeriodRepository : IRepository<PriceListPeriod, PriceListPeriodId>
{
    /// <summary>Alle Perioden aller Preislisten.</summary>
    Task<IReadOnlyList<PriceListPeriod>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Die Perioden einer Preisliste.</summary>
    Task<IReadOnlyList<PriceListPeriod>> ListByPriceListAsync(PriceListId priceListId, CancellationToken cancellationToken = default);
}

/// <summary>Einschränkungen einer Suche nach Preisen einer Periode.</summary>
/// <param name="PeriodId">Die Periode, deren Preise gesucht werden.</param>
/// <param name="Text">
/// Suchtext; gefunden wird, wessen Artikel ihn in der Bezeichnung oder in der Artikelnummer
/// enthält, ohne Rücksicht auf Gross- und Kleinschreibung.
/// </param>
/// <param name="Skip">Anzahl der Treffer, die übersprungen werden.</param>
/// <param name="Take">Höchstzahl der gelieferten Treffer.</param>
public sealed record ItemPriceSearchCriteria(PriceListPeriodId PeriodId, string? Text, int Skip, int Take);

/// <summary>Ein Preis mit den Angaben seines Artikels, wie die Liste der Maske sie zeigt.</summary>
public sealed record ItemPriceListing(
    ItemPrice Price,
    string ItemNumber,
    string ItemName,
    ItemGroupId? GroupId,
    bool ItemIsActive);

/// <summary>Ein Ausschnitt der Treffer einer Suche und die Anzahl aller Treffer.</summary>
public sealed record ItemPriceSearchResult(IReadOnlyList<ItemPriceListing> Items, int TotalCount);

/// <summary>
/// Zugriff auf Artikelpreise. Implementierungen liefern nur Preise des aktuellen Mandanten, die
/// nicht gelöscht sind.
/// </summary>
public interface IItemPriceRepository : IRepository<ItemPrice, ItemPriceId>
{
    /// <summary>
    /// Sucht die Preise einer Periode und liefert einen Ausschnitt, sortiert nach Bezeichnung und
    /// Nummer des Artikels. Gesucht und geblättert wird in der Datenbank. Preise gelöschter
    /// Artikel gehören nicht dazu.
    /// </summary>
    Task<ItemPriceSearchResult> SearchAsync(ItemPriceSearchCriteria criteria, CancellationToken cancellationToken = default);

    /// <summary>Alle Preise einer Periode.</summary>
    /// <param name="onlyActiveItems">Nur Preise von Artikeln, die vorhanden und aktiv sind.</param>
    Task<IReadOnlyList<ItemPrice>> ListByPeriodAsync(
        PriceListPeriodId periodId,
        bool onlyActiveItems,
        CancellationToken cancellationToken = default);

    /// <summary>Alle Preise eines Artikels über alle Perioden (für die Preisfindung).</summary>
    Task<IReadOnlyList<ItemPrice>> ListByItemAsync(ItemId itemId, CancellationToken cancellationToken = default);

    /// <summary>Fügt mehrere Preise hinzu.</summary>
    Task AddRangeAsync(IReadOnlyCollection<ItemPrice> entities, CancellationToken cancellationToken = default);
}
