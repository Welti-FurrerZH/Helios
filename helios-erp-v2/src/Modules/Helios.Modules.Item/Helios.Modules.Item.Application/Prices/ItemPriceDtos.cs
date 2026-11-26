using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Prices;

namespace Helios.Modules.Item.Application.Prices;

/// <summary>Angaben einer Preisliste beim Anlegen und Ändern.</summary>
/// <param name="Name">Bezeichnung (Pflicht).</param>
/// <param name="DepartmentId">Bereich (Maske «Bereich»); ohne Angabe gilt die Liste für alle Bereiche.</param>
public sealed record PriceListData(string Name, Guid? DepartmentId);

/// <summary>Angaben einer Gültigkeitsperiode beim Anlegen und Ändern.</summary>
/// <param name="Name">Bezeichnung; darf leer sein.</param>
/// <param name="ValidFrom">Erster Tag, an dem die Preise gelten.</param>
/// <param name="ValidTo">Letzter Tag, an dem die Preise gelten.</param>
public sealed record PriceListPeriodData(string? Name, DateOnly ValidFrom, DateOnly ValidTo);

/// <summary>Gültigkeitsperiode einer Preisliste.</summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intPriceID</c> der Kindzeile), nur bei übernommenen Perioden.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record PriceListPeriodDto(
    Guid Id,
    Guid PriceListId,
    string Name,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    int? LegacyId,
    uint Version);

/// <summary>Preisliste mit ihren Perioden, wie die Maske «Artikelpreise» sie zeigt.</summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intPriceID</c>), nur bei übernommenen Listen.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
/// <param name="Periods">Die Perioden, sortiert nach Von-Datum.</param>
public sealed record PriceListDto(
    Guid Id,
    string Name,
    Guid? DepartmentId,
    int? LegacyId,
    uint Version,
    IReadOnlyList<PriceListPeriodDto> Periods);

/// <summary>Preisliste für die Auswahl in anderen Masken (Offerte, Auftrag, Kunde, Bereich, Firma).</summary>
/// <param name="LegacyId">
/// Schlüssel im Altsystem; Bereich und Firma tragen ihre Preisliste noch unter diesem Schlüssel.
/// </param>
public sealed record PriceListOptionDto(Guid Id, string Name, Guid? DepartmentId, int? LegacyId);

/// <summary>Preis eines Artikels in einer Periode, mit den Angaben des Artikels.</summary>
/// <param name="ItemNumber">Artikelnummer; leer, wenn es den Artikel nicht mehr gibt.</param>
/// <param name="GroupName">Bezeichnung der Artikelgruppe; leer ohne Gruppe.</param>
/// <param name="Price">Preis je Einheit in Hauswährung.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intPriceDID</c>), nur bei übernommenen Preisen.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record ItemPriceDto(
    Guid Id,
    Guid PeriodId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    Guid? GroupId,
    string GroupName,
    bool ItemIsActive,
    decimal Price,
    int? LegacyId,
    uint Version);

/// <summary>Ergebnis der Preisabfrage «Preis für Artikel X am Datum D».</summary>
/// <param name="HasPrice">Es wurde ein Preis gefunden; sonst sind alle Beträge 0.</param>
/// <param name="Source">
/// Herkunft: «none» (kein Preis), «priceList» (Preisliste des Belegs) oder «fallbackPriceList»
/// (Standardpreisliste).
/// </param>
/// <param name="PriceListId">Preisliste, aus der der Preis stammt.</param>
/// <param name="PriceListName">Bezeichnung dieser Preisliste.</param>
/// <param name="PeriodId">Periode, aus der der Preis stammt.</param>
/// <param name="UnitPrice">Preis je Einheit in Hauswährung.</param>
/// <param name="UnitPriceForeign">Preis je Einheit in der Währung des Belegs.</param>
/// <param name="ExchangeRate">Verwendeter Kurs; 1 ohne Fremdwährung.</param>
/// <param name="Amount">Menge mal Preis je Einheit in Hauswährung.</param>
/// <param name="AmountForeign">Menge mal Preis je Einheit in der Währung des Belegs.</param>
/// <param name="IsFlatPrice">Der Artikel ist ein Pauschalpreis (Schalter am Artikel); der Preis bleibt davon unberührt.</param>
/// <param name="IsOverwritable">Bezeichnung und Preis des Artikels dürfen im Beleg überschrieben werden.</param>
/// <param name="IsDiscountAllowed">Der Artikel ist rabattberechtigt.</param>
public sealed record PriceQuoteDto(
    Guid ItemId,
    DateOnly Date,
    bool HasPrice,
    string Source,
    Guid? PriceListId,
    string PriceListName,
    Guid? PeriodId,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal ExchangeRate,
    decimal Quantity,
    decimal Amount,
    decimal AmountForeign,
    bool IsFlatPrice,
    bool IsOverwritable,
    bool IsDiscountAllowed);

internal static class ItemPriceMapping
{
    public static PriceListPeriodDto ToDto(this PriceListPeriod period) =>
        new(
            period.Id.Value,
            period.PriceListId.Value,
            period.Name,
            period.ValidFrom,
            period.ValidTo,
            period.LegacyId,
            period.Version);

    public static PriceListDto ToDto(this PriceList list, IEnumerable<PriceListPeriod> periods) =>
        new(
            list.Id.Value,
            list.Name,
            list.DepartmentId,
            list.LegacyId,
            list.Version,
            periods
                .Where(period => period.PriceListId == list.Id)
                .OrderBy(period => period.ValidFrom)
                .ThenBy(period => period.ValidTo)
                .ThenBy(period => period.Id.Value)
                .Select(period => period.ToDto())
                .ToList());

    public static PriceListOptionDto ToOption(this PriceList list) =>
        new(list.Id.Value, list.Name, list.DepartmentId, list.LegacyId);

    public static ItemPriceDto ToDto(this ItemPriceListing listing, IReadOnlyDictionary<ItemGroupId, ItemGroup> groups) =>
        new(
            listing.Price.Id.Value,
            listing.Price.PeriodId.Value,
            listing.Price.ItemId.Value,
            listing.ItemNumber,
            listing.ItemName,
            listing.GroupId?.Value,
            listing.GroupId is { } groupId && groups.TryGetValue(groupId, out var group) ? group.Name : string.Empty,
            listing.ItemIsActive,
            listing.Price.Price,
            listing.Price.LegacyId,
            listing.Price.Version);

    public static string ToText(this PriceSource source) => source switch
    {
        PriceSource.PriceList => "priceList",
        PriceSource.FallbackPriceList => "fallbackPriceList",
        _ => "none",
    };
}
