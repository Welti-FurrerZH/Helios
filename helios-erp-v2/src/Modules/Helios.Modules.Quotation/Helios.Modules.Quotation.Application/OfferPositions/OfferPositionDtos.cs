using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPositions;

/// <summary>Eine Position der Offerte (Unterreiter «Details» der Etappe; Pakete 3, 4 und 7 über <see cref="IOfferPositionReader"/>).</summary>
/// <param name="Id">Id der Position.</param>
/// <param name="Version">Versionsmarke der Position; beim Ändern und Löschen mitzugeben.</param>
/// <param name="OfferId">Die Offerte.</param>
/// <param name="StageId">Die Etappe.</param>
/// <param name="Kind">Art (Werte von <see cref="PriceLineKind"/>: 1 Verkauf, 2 Dienstleistung, 3 Miete, 31 Lagermiete, 4 Gebühren, 6/7 Pauschal, 0 Übrige).</param>
/// <param name="SortOrder">Reihenfolge innerhalb der Etappe.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="ItemNumber">Artikelnummer (Abschrift).</param>
/// <param name="ItemName">Bezeichnung in der Sprache der Offerte (Abschrift).</param>
/// <param name="UnitNumber">Mengeneinheit (Typ 1072).</param>
/// <param name="IsDiscountAllowed">«Rabatt berechtigt».</param>
/// <param name="IsFlatPrice">«Pauschalpreis».</param>
/// <param name="VatCodeId">MwSt.-Code (Abschrift).</param>
/// <param name="UsesFactor">Stunden bzw. Periode gehen in die Zeile ein.</param>
/// <param name="Period">Stunden bzw. Periode.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="UnitPriceForeign">Preis in Fremdwährung.</param>
/// <param name="DiscountPercent">Wirksamer Rabatt der Zeile in Prozent.</param>
/// <param name="NetAmount">Netto.</param>
/// <param name="DiscountAmount">Rabattbetrag.</param>
/// <param name="TotalAmount">Zeilentotal («Gesamt»).</param>
/// <param name="NetAmountForeign">Netto in Fremdwährung.</param>
/// <param name="DiscountAmountForeign">Rabattbetrag in Fremdwährung.</param>
/// <param name="TotalAmountForeign">Zeilentotal in Fremdwährung.</param>
public sealed record OfferPositionDto(
    Guid Id,
    uint Version,
    Guid OfferId,
    Guid StageId,
    PriceLineKind Kind,
    int SortOrder,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    int UnitNumber,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    Guid? VatCodeId,
    bool UsesFactor,
    decimal Period,
    decimal Quantity,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent,
    decimal NetAmount,
    decimal DiscountAmount,
    decimal TotalAmount,
    decimal NetAmountForeign,
    decimal DiscountAmountForeign,
    decimal TotalAmountForeign);

/// <summary>Summe der Positionen einer Etappe und Art (für Kalkulation und Druck).</summary>
/// <param name="StageId">Die Etappe.</param>
/// <param name="Kind">Die Art.</param>
/// <param name="Total">Summe der Zeilentotale in Hauswährung, ohne 5-Rappen-Rundung.</param>
/// <param name="TotalForeign">Summe der Zeilentotale in Fremdwährung.</param>
public sealed record OfferStageKindTotal(Guid StageId, PriceLineKind Kind, decimal Total, decimal TotalForeign);

/// <summary>
/// Kasten «Währung und Beträge»: die Angaben der Preisrechnung aus dem Kopf und die gerechneten
/// Summen mit MwSt. und Meldungen (Abfrage <c>GetOfferAmounts</c>).
/// </summary>
/// <param name="OfferId">Die Offerte.</param>
/// <param name="OfferVersion">Versionsmarke des Kopfs; gehört zu <c>PUT …/pricing</c>.</param>
/// <param name="DepartmentId">Bereich der Offerte (Auswahl der Preislisten).</param>
/// <param name="OfferDate">Offertdatum: Stichtag für Preis, Kurs und MwSt.</param>
/// <param name="IsLocked">Die Offerte ist gelöscht oder umgewandelt und deshalb gesperrt.</param>
/// <param name="PriceListId">Preisliste der Offerte; leer = Kunde bzw. Standard.</param>
/// <param name="CurrencyId">Fremdwährung; leer = Hauswährung.</param>
/// <param name="ExchangeRate">Kurs der Offerte (ohne Fremdwährung 1).</param>
/// <param name="IsFlatRate">«Pauschal».</param>
/// <param name="FlatTotal">Pauschalbetrag in Hauswährung.</param>
/// <param name="FlatTotalForeign">Pauschalbetrag in Fremdwährung.</param>
/// <param name="DiscountPercent">«Gesamtrabatt (%)».</param>
/// <param name="Subtotal">«Nettobetrag».</param>
/// <param name="Discount">«Rabattbetrag».</param>
/// <param name="TotalExclVat">«Gesamtbetrag» ohne MwSt.</param>
/// <param name="VatAmount">MwSt.; leer bei übernommenen Summen.</param>
/// <param name="TotalInclVat">Total inkl. MwSt.; leer bei übernommenen Summen und im Pauschal-Modus ohne Positionen.</param>
/// <param name="SubtotalForeign">Nettobetrag in Fremdwährung.</param>
/// <param name="DiscountForeign">Rabattbetrag in Fremdwährung.</param>
/// <param name="TotalExclVatForeign">Gesamtbetrag in Fremdwährung.</param>
/// <param name="OptionTotal">Summe der Positionen optionaler Etappen (getrennt ausgewiesen).</param>
/// <param name="OptionTotalForeign">Dasselbe in Fremdwährung.</param>
/// <param name="VatLines">MwSt. je Code, höchster Satz zuerst.</param>
/// <param name="VatCodesWithoutRate">MwSt.-Codes ohne Satz am Offertdatum.</param>
/// <param name="LinesWithoutVatCode">Anzahl Positionen ohne MwSt.-Code.</param>
/// <param name="IsLegacySnapshot">Die Beträge stammen aus der Übernahme und sind noch nicht neu gerechnet.</param>
/// <param name="CalculatedAt">Zeitpunkt der letzten Rechnung.</param>
/// <param name="Warnings">Meldungen der Rechnung in Worten.</param>
/// <param name="ItemsAvailable">Artikel und Preise sind angeschlossen: Positionen lassen sich einfügen.</param>
/// <param name="ExchangeRatesAvailable">Kurse sind angeschlossen: eine Fremdwährung lässt sich wählen.</param>
public sealed record OfferAmountsDto(
    Guid OfferId,
    uint OfferVersion,
    Guid DepartmentId,
    DateOnly OfferDate,
    bool IsLocked,
    Guid? PriceListId,
    Guid? CurrencyId,
    decimal ExchangeRate,
    bool IsFlatRate,
    decimal FlatTotal,
    decimal FlatTotalForeign,
    decimal DiscountPercent,
    decimal Subtotal,
    decimal Discount,
    decimal TotalExclVat,
    decimal? VatAmount,
    decimal? TotalInclVat,
    decimal SubtotalForeign,
    decimal DiscountForeign,
    decimal TotalExclVatForeign,
    decimal OptionTotal,
    decimal OptionTotalForeign,
    IReadOnlyList<VatLine> VatLines,
    IReadOnlyList<Guid> VatCodesWithoutRate,
    int LinesWithoutVatCode,
    bool IsLegacySnapshot,
    DateTimeOffset? CalculatedAt,
    IReadOnlyList<string> Warnings,
    bool ItemsAvailable,
    bool ExchangeRatesAvailable);

internal static class OfferPositionMapping
{
    public static OfferPositionDto ToDto(this OfferPosition position) =>
        new(
            position.Id.Value,
            position.Version,
            position.OfferId,
            position.StageId,
            position.Kind,
            position.SortOrder,
            position.ItemId,
            position.ItemNumber,
            position.ItemName,
            position.UnitNumber,
            position.IsDiscountAllowed,
            position.IsFlatPrice,
            position.VatCodeId,
            position.UsesFactor,
            position.Period,
            position.Quantity,
            position.UnitPrice,
            position.UnitPriceForeign,
            position.DiscountPercent,
            position.NetAmount,
            position.DiscountAmount,
            position.TotalAmount,
            position.NetAmountForeign,
            position.DiscountAmountForeign,
            position.TotalAmountForeign);

    /// <summary>Reihenfolge der Positionen: Art in der Reihenfolge der Anzeige, dann Sortierung und Artikelnummer.</summary>
    public static IEnumerable<OfferPosition> InDisplayOrder(this IEnumerable<OfferPosition> positions) =>
        positions
            .OrderBy(position => DisplayIndex(position.Kind))
            .ThenBy(position => position.SortOrder)
            .ThenBy(position => position.ItemNumber, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(position => position.Id.Value);

    private static int DisplayIndex(PriceLineKind kind)
    {
        var index = PriceLineKinds.DisplayOrder.ToList().IndexOf(kind);
        return index < 0 ? int.MaxValue : index;
    }
}
