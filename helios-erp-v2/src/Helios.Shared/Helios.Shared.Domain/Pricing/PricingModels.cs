namespace Helios.Shared.Domain.Pricing;

/// <summary>
/// Schalter für die beiden Annahmen des Rechenkerns. Die Vorgabe entspricht dem Verhalten des
/// Originals. Der Host liest sie einmal aus <c>Helios:Pricing</c>; kein Modul setzt sie selbst.
/// Fundstelle: <c>docs/geschaeft/geschaeftskern-vertrag.md</c>, Abschnitt 4.1 und 4.2 (Register C-038, C-039).
/// </summary>
/// <param name="OptionStagesCountInTotal">
/// Zeilen optionaler Etappen zählen zur Summe (RK-9). <c>false</c>: nur Zeilen fester Etappen zählen.
/// </param>
/// <param name="HeaderDiscountAppliesToFees">
/// Der Gesamtrabatt wirkt auch auf rabattberechtigte Gebühren (RK-4). <c>false</c>: Gebühren tragen nie einen Rabatt.
/// </param>
public sealed record PricingOptions(bool OptionStagesCountInTotal = true, bool HeaderDiscountAppliesToFees = true);

/// <summary>
/// Angaben des Belegkopfs, die in die Rechnung eingehen.
/// Fundstelle: Vertrag 4.2; Formeln 4.3, RK-4, RK-5, RK-8, RK-10 und RK-11.
/// </summary>
/// <param name="DiscountPercent">Gesamtrabatt <c>P1</c> in Prozent (Stufe 1).</param>
/// <param name="Discount2Percent">Rabattstufe 2 in Prozent (<c>P2</c>); die Offerte übergibt 0.</param>
/// <param name="Discount3Percent">Rabattstufe 3 in Prozent (<c>P3</c>); die Offerte übergibt 0.</param>
/// <param name="Discount4Percent">Rabattstufe 4 in Prozent (<c>P4</c>); die Offerte übergibt 0.</param>
/// <param name="ExchangeRate">
/// Voller Kurs <c>k</c>: Wert einer Einheit Fremdwährung in Hauswährung; 0 oder kleiner gilt als 1.
/// Die Zeilenrechnung liest ihn nicht: Fremdwährungsbeträge entstehen aus dem Preis in Fremdwährung (RK-11).
/// </param>
/// <param name="RoundTotalsToFiveCentimes">Die Hauswährung ist CHF: Summen werden auf 5 Rappen gerundet (RK-8).</param>
/// <param name="IsFlatRate">Pauschal-Modus (RK-10).</param>
/// <param name="FlatTotal">Pauschalbetrag in Hauswährung; gilt nur im Pauschal-Modus.</param>
/// <param name="FlatTotalForeign">Pauschalbetrag in Fremdwährung; gilt nur im Pauschal-Modus.</param>
public sealed record PriceHeader(
    decimal DiscountPercent,
    decimal Discount2Percent,
    decimal Discount3Percent,
    decimal Discount4Percent,
    decimal ExchangeRate,
    bool RoundTotalsToFiveCentimes,
    bool IsFlatRate,
    decimal FlatTotal,
    decimal FlatTotalForeign);

/// <summary>
/// Eine Position, wie der Rechenkern sie braucht. Die Module bilden ihre Positionen darauf ab.
/// Fundstelle: Vertrag 4.2; Formeln 4.3, RK-2 bis RK-6.
/// </summary>
/// <param name="Key">Schlüssel der Position; das Ergebnis trägt denselben Schlüssel.</param>
/// <param name="Kind">Art der Position.</param>
/// <param name="IsOptionStage">Die Position gehört zu einer optionalen Etappe (RK-9).</param>
/// <param name="Quantity">Menge <c>q</c>.</param>
/// <param name="Factor">Faktor <c>h</c>: Stunden bzw. Periode; zählt nur nach RK-2.</param>
/// <param name="UnitPrice">Preis <c>p</c> in Hauswährung.</param>
/// <param name="UnitPriceForeign">Preis <c>pf</c> in Fremdwährung; ohne Fremdwährung derselbe Wert wie <paramref name="UnitPrice"/>.</param>
/// <param name="DiscountPercent">Rabatt <c>r</c> der Zeile in Prozent.</param>
/// <param name="IsDiscountAllowed">Die Position ist rabattberechtigt.</param>
/// <param name="IsFlatPrice">Die Position trägt «Pauschalpreis»: der Faktor zählt nicht.</param>
/// <param name="VatCodeId">MwSt.-Code der Position; leer = ohne Code.</param>
public sealed record PriceLine(
    Guid Key,
    PriceLineKind Kind,
    bool IsOptionStage,
    decimal Quantity,
    decimal Factor,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    Guid? VatCodeId);

/// <summary>
/// Beträge einer Zeile oder einer Summe in einer Währung.
/// Fundstelle: Vertrag 4.2; Formeln 4.3, RK-3, RK-5, RK-6 und RK-8.
/// </summary>
/// <param name="Net">Netto <c>N</c> vor Rabatten.</param>
/// <param name="Discount1">Rabattbetrag <c>D1</c> der Stufe 1 (wirksamer Rabatt der Zeile).</param>
/// <param name="Discount2">Rabattbetrag <c>D2</c> der Stufe 2.</param>
/// <param name="Discount3">Rabattbetrag <c>D3</c> der Stufe 3.</param>
/// <param name="Discount4">Rabattbetrag <c>D4</c> der Stufe 4.</param>
/// <param name="Total">Total <c>T</c>; in der Zeile <c>N − D1 − D2 − D3 − D4</c>.</param>
public sealed record PriceAmounts(
    decimal Net,
    decimal Discount1,
    decimal Discount2,
    decimal Discount3,
    decimal Discount4,
    decimal Total)
{
    /// <summary>
    /// Summe der vier Rabattbeträge. Formel: <c>Discount1 + Discount2 + Discount3 + Discount4</c>.
    /// Fundstelle: Vertrag 4.2.
    /// </summary>
    public decimal Discount => Discount1 + Discount2 + Discount3 + Discount4;

    /// <summary>Alle Beträge 0 (Vertrag 4.2; 4.3, RK-13).</summary>
    public static PriceAmounts Zero { get; } = new(0m, 0m, 0m, 0m, 0m, 0m);
}

/// <summary>
/// Ergebnis der Rechnung einer Zeile.
/// Fundstelle: Vertrag 4.2; Formeln 4.3, RK-3 bis RK-6.
/// </summary>
/// <param name="Key">Schlüssel der Position.</param>
/// <param name="EffectiveDiscountPercent">Wirksamer Rabatt <c>r*</c> (RK-4); er wird als Rabatt der Zeile gespeichert.</param>
/// <param name="Home">Beträge in Hauswährung.</param>
/// <param name="Foreign">Beträge in Fremdwährung, gerechnet aus dem Preis in Fremdwährung.</param>
public sealed record PriceLineResult(Guid Key, decimal EffectiveDiscountPercent, PriceAmounts Home, PriceAmounts Foreign);

/// <summary>
/// Summen eines Belegs oder eines Teils davon.
/// Fundstelle: Vertrag 4.2; Formeln 4.3, RK-8 und RK-10.
/// </summary>
/// <param name="Home">Summen in Hauswährung; <c>Total</c> ist bei CHF auf 5 Rappen gerundet.</param>
/// <param name="Foreign">Summen in Fremdwährung; nie auf 5 Rappen gerundet.</param>
/// <param name="TotalBeforeFiveCentimes"><c>Home.Total</c> vor der 5-Rappen-Rundung.</param>
public sealed record PriceTotals(PriceAmounts Home, PriceAmounts Foreign, decimal TotalBeforeFiveCentimes);

/// <summary>
/// Summe der zählenden Zeilen einer Art. <c>Total</c> ist die Summe der Zeilentotale und nicht auf
/// 5 Rappen gerundet (Testfall T-18).
/// Fundstelle: Vertrag 4.2.
/// </summary>
/// <param name="Kind">Die Art.</param>
/// <param name="Home">Summen in Hauswährung.</param>
/// <param name="Foreign">Summen in Fremdwährung.</param>
public sealed record PriceKindTotal(PriceLineKind Kind, PriceAmounts Home, PriceAmounts Foreign);

/// <summary>
/// Ergebnis der Rechnung eines Belegs: Zeilen und Summen.
/// Fundstelle: Vertrag 4.2; Formeln 4.3, RK-8 bis RK-10 und RK-13.
/// </summary>
/// <param name="Lines">Ergebnis je Zeile, in der Reihenfolge der Eingabe.</param>
/// <param name="Totals">
/// Summen, die für Abnehmer gelten. Im Pauschal-Modus: Netto 0, Rabatte 0, Total = Pauschalbetrag.
/// </param>
/// <param name="LineTotals">Summe der zählenden Zeilen, auch im Pauschal-Modus.</param>
/// <param name="OptionTotals">Summe der Zeilen optionaler Etappen; immer getrennt ausgewiesen.</param>
/// <param name="KindTotals">
/// Summen je Art über die zählenden Zeilen, in der Reihenfolge von <see cref="PriceLineKinds.DisplayOrder"/>.
/// Eine Art ohne zählende Zeile hat keinen Eintrag.
/// </param>
public sealed record PriceCalculation(
    IReadOnlyList<PriceLineResult> Lines,
    PriceTotals Totals,
    PriceTotals LineTotals,
    PriceTotals OptionTotals,
    IReadOnlyList<PriceKindTotal> KindTotals);
