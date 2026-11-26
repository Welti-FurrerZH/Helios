using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Domain.Calculation;

/// <summary>
/// Eingabe der Rechnung einer Rechnung (Entwurf 4.5, 4.18, 8.3).
/// </summary>
/// <param name="DiscountPercent">Gesamtrabatt <c>P1</c> in Prozent.</param>
/// <param name="Discount2Percent">Rabattstufe 2 in Prozent.</param>
/// <param name="Discount3Percent">Rabattstufe 3 in Prozent.</param>
/// <param name="Discount4Percent">Rabattstufe 4 in Prozent.</param>
/// <param name="ExchangeRate">Voller Kurs <c>k</c>; 0 oder kleiner gilt als 1.</param>
/// <param name="RoundTotalsToFiveCentimes">Die Hauswährung ist CHF: der Gesamtbetrag in Hauswährung wird auf 5 Rappen gerundet.</param>
/// <param name="AdvanceAmount">Akonto in Hauswährung (R-51); mindert nur den Zahlbetrag.</param>
/// <param name="AdvanceAmountForeign">Akonto in Fremdwährung.</param>
/// <param name="Lines">Die angekreuzten Positionen.</param>
public sealed record InvoiceAmountsInput(
    decimal DiscountPercent,
    decimal Discount2Percent,
    decimal Discount3Percent,
    decimal Discount4Percent,
    decimal ExchangeRate,
    bool RoundTotalsToFiveCentimes,
    decimal AdvanceAmount,
    decimal AdvanceAmountForeign,
    IReadOnlyList<InvoiceAmountsLine> Lines);

/// <summary>Eine Position für die Rechnung der Beträge (Entwurf 4.5).</summary>
/// <param name="Key">Schlüssel der Position (Id der Rechnungsposition); das Ergebnis trägt denselben Schlüssel.</param>
/// <param name="Kind">Art der Position.</param>
/// <param name="Quantity">Menge <c>q</c>.</param>
/// <param name="Factor">Stunden bzw. Periode <c>h</c>.</param>
/// <param name="UnitPrice">Preis <c>p</c> in Hauswährung.</param>
/// <param name="UnitPriceForeign">Preis <c>pf</c> in Fremdwährung.</param>
/// <param name="DiscountPercent">Rabatt <c>r</c> der Zeile in Prozent.</param>
/// <param name="IsDiscountAllowed">Rabattberechtigt.</param>
/// <param name="IsFlatPrice">«Pauschalpreis»: der Faktor zählt nicht.</param>
/// <param name="VatCodeId">MwSt.-Code; leer = ohne Code.</param>
/// <param name="VatRatePercent">Satz des Codes am Stichtag der Position; leer = am Stichtag gilt kein Satz (R-43).</param>
public sealed record InvoiceAmountsLine(
    Guid Key,
    PriceLineKind Kind,
    decimal Quantity,
    decimal Factor,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    Guid? VatCodeId,
    decimal? VatRatePercent);

/// <summary>Beträge einer Position (Entwurf 4.5, R-30, R-31, R-35).</summary>
/// <param name="Key">Schlüssel der Position.</param>
/// <param name="EffectiveDiscountPercent">Wirksamer Rabatt (V RK-4); er wird als Rabatt der Zeile gespeichert.</param>
/// <param name="Home">Netto, Rabatte je Stufe und Total in Hauswährung.</param>
/// <param name="Foreign">Dasselbe in Fremdwährung.</param>
/// <param name="VatAmount">MwSt. der Zeile in Hauswährung (R-35).</param>
/// <param name="VatAmountForeign">MwSt. der Zeile in Fremdwährung.</param>
/// <param name="GrossAmount">Gesamtbetrag der Zeile <c>T + V</c> in Hauswährung.</param>
/// <param name="GrossAmountForeign">Gesamtbetrag der Zeile in Fremdwährung.</param>
public sealed record InvoiceLineAmounts(
    Guid Key,
    decimal EffectiveDiscountPercent,
    PriceAmounts Home,
    PriceAmounts Foreign,
    decimal VatAmount,
    decimal VatAmountForeign,
    decimal GrossAmount,
    decimal GrossAmountForeign);

/// <summary>MwSt. einer Gruppe (MwSt.-Code, Satz) (Entwurf 4.5, R-33).</summary>
/// <param name="VatCodeId">MwSt.-Code; leer = Positionen ohne Code.</param>
/// <param name="RatePercent">Satz in Prozent; leer = am Stichtag gilt kein Satz (die Gruppe trägt keine MwSt.).</param>
/// <param name="BaseAmount">Bemessungsgrundlage: Summe der Zeilentotale.</param>
/// <param name="VatAmount">MwSt.: <c>R2(BaseAmount × RatePercent / 100)</c>.</param>
/// <param name="BaseAmountForeign">Bemessungsgrundlage in Fremdwährung.</param>
/// <param name="VatAmountForeign">MwSt. in Fremdwährung (R-48).</param>
public sealed record InvoiceVatGroup(
    Guid? VatCodeId,
    decimal? RatePercent,
    decimal BaseAmount,
    decimal VatAmount,
    decimal BaseAmountForeign,
    decimal VatAmountForeign);

/// <summary>Ergebnis der Rechnung einer Rechnung (Entwurf 4.5, 8.3).</summary>
/// <param name="Lines">Beträge je Position, in der Reihenfolge der Eingabe.</param>
/// <param name="VatGroups">Gruppen (Code, Satz): höchster Satz zuerst, Gruppen ohne Satz und ohne Code zuletzt.</param>
/// <param name="NetAmount">Σ Netto der Zeilen (R-32).</param>
/// <param name="DiscountAmount">Σ der Rabattbeträge aller vier Stufen (R-32).</param>
/// <param name="VatAmount">Σ MwSt. der Gruppen (R-33).</param>
/// <param name="GrossAmount">Gesamtbetrag, bei Hauswährung CHF auf 5 Rappen (R-34).</param>
/// <param name="RoundingDifference"><c>GrossAmount − (Σ T + Σ MwSt.)</c> (R-36).</param>
/// <param name="PayableAmount">Zu bezahlen: <c>max(0, GrossAmount − AdvanceAmount)</c> (R-37).</param>
/// <param name="NetAmountForeign">Σ Netto in Fremdwährung.</param>
/// <param name="DiscountAmountForeign">Σ Rabatte in Fremdwährung.</param>
/// <param name="VatAmountForeign">Σ MwSt. in Fremdwährung.</param>
/// <param name="GrossAmountForeign">Gesamtbetrag in Fremdwährung; nie auf 5 Rappen (R-48).</param>
/// <param name="PayableAmountForeign">Zu bezahlen in Fremdwährung.</param>
/// <param name="LinesWithoutVatCode">Anzahl Positionen ohne MwSt.-Code.</param>
/// <param name="GroupsWithoutRate">Anzahl Gruppen mit Code, für die am Stichtag kein Satz gilt (R-43).</param>
public sealed record InvoiceAmountsResult(
    IReadOnlyList<InvoiceLineAmounts> Lines,
    IReadOnlyList<InvoiceVatGroup> VatGroups,
    decimal NetAmount,
    decimal DiscountAmount,
    decimal VatAmount,
    decimal GrossAmount,
    decimal RoundingDifference,
    decimal PayableAmount,
    decimal NetAmountForeign,
    decimal DiscountAmountForeign,
    decimal VatAmountForeign,
    decimal GrossAmountForeign,
    decimal PayableAmountForeign,
    int LinesWithoutVatCode,
    int GroupsWithoutRate)
{
    /// <summary>Ergebnis ohne Positionen: alle Beträge 0 (R-38).</summary>
    public static InvoiceAmountsResult Empty { get; } = new([], [], 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0, 0);
}
