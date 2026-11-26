namespace Helios.Modules.Quotation.Domain.CalculationTemplates;

/// <summary>Die Angaben einer Zeile eines Kalkulationsschemas, wie sie angelegt oder geändert werden.</summary>
/// <param name="SortOrder">Reihenfolge innerhalb des Schemas (0 bis <see cref="CalculationTemplateLine.SortOrderMax"/>).</param>
/// <param name="Description">Bezeichnung der Kostenzeile.</param>
/// <param name="IsServiceItem">Die Offerte holt den Betrag aus ihren Positionen «Dienstleistung».</param>
/// <param name="IsSalesItem">Die Offerte holt den Betrag aus ihren Positionen «Verkauf».</param>
/// <param name="IsIncluded">Die Zeile zählt zum Total der Kalkulation (Altsystem <c>IsOption</c>).</param>
/// <param name="Price">Kostenpreis in Firmenwährung, höchstens vier Nachkommastellen.</param>
/// <param name="SalesPrice">Verkaufspreis in Firmenwährung, höchstens vier Nachkommastellen.</param>
/// <param name="CalcCode">Kennzeichen «Calc»; ist es gesetzt, sind die Preise der Zeile in der Offerte gesperrt.</param>
public sealed record CalculationTemplateLineData(
    int SortOrder,
    string? Description,
    bool IsServiceItem,
    bool IsSalesItem,
    bool IsIncluded,
    decimal Price,
    decimal SalesPrice,
    string? CalcCode);
