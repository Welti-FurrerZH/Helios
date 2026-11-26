using Helios.Modules.Quotation.Domain.CalculationTemplates;

namespace Helios.Modules.Quotation.Application.CalculationTemplates;

/// <summary>Zeile eines Kalkulationsschemas.</summary>
/// <param name="Id">Id der Zeile; darauf verweist die Kostenzeile einer Offerte.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intCalculationDID</c>), nur für migrierte Zeilen.</param>
/// <param name="SortOrder">Reihenfolge innerhalb des Schemas (0 bis 997).</param>
/// <param name="Description">Bezeichnung der Kostenzeile.</param>
/// <param name="IsServiceItem">«Dienstleistung»: Betrag aus den Positionen Dienstleistung der Offerte.</param>
/// <param name="IsSalesItem">«Verkauf»: Betrag aus den Positionen Verkauf der Offerte.</param>
/// <param name="IsIncluded">Die Zeile zählt zum Total (Altsystem <c>IsOption</c>, dort «Optionen»).</param>
/// <param name="Price">Kostenpreis in Firmenwährung.</param>
/// <param name="SalesPrice">Verkaufspreis in Firmenwährung.</param>
/// <param name="CalcCode">Kennzeichen «Calc».</param>
public sealed record CalculationTemplateLineDto(
    Guid Id,
    int? LegacyId,
    int SortOrder,
    string Description,
    bool IsServiceItem,
    bool IsSalesItem,
    bool IsIncluded,
    decimal Price,
    decimal SalesPrice,
    string CalcCode);

/// <summary>Kalkulationsschema mit seinen nicht gelöschten Zeilen.</summary>
/// <param name="Id">Id des Schemas.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intCalculationID</c>), nur für migrierte Zeilen.</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="CarrierTypeNumber">Nummer des Verkehrsträgers (Typ 1240) oder 0 für alle.</param>
/// <param name="Version">
/// Versionsmarke für die Erkennung gleichzeitiger Änderungen. Sie wechselt auch bei Änderungen
/// an den Zeilen.
/// </param>
/// <param name="Lines">Zeilen in der Reihenfolge des Schemas.</param>
public sealed record CalculationTemplateDto(
    Guid Id,
    int? LegacyId,
    string Name,
    int CarrierTypeNumber,
    uint Version,
    IReadOnlyList<CalculationTemplateLineDto> Lines);

/// <summary>Kalkulationsschema in der Auswahlliste anderer Masken (Offerte), ohne die Zeilen.</summary>
/// <param name="Id">Id des Schemas.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, nur für migrierte Zeilen.</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="CarrierTypeNumber">Nummer des Verkehrsträgers (Typ 1240) oder 0 für alle.</param>
/// <param name="LineCount">Anzahl Zeilen des Schemas.</param>
public sealed record CalculationTemplateOption(Guid Id, int? LegacyId, string Name, int CarrierTypeNumber, int LineCount);

/// <summary>Zeile beim Speichern: ohne <c>Id</c> wird sie angelegt, mit <c>Id</c> geändert.</summary>
/// <param name="Id">Id einer bestehenden Zeile oder <c>null</c> für eine neue.</param>
/// <param name="SortOrder">Reihenfolge innerhalb des Schemas (0 bis 997).</param>
/// <param name="Description">Bezeichnung der Kostenzeile.</param>
/// <param name="IsServiceItem">«Dienstleistung».</param>
/// <param name="IsSalesItem">«Verkauf».</param>
/// <param name="IsIncluded">Die Zeile zählt zum Total.</param>
/// <param name="Price">Kostenpreis in Firmenwährung, höchstens vier Nachkommastellen.</param>
/// <param name="SalesPrice">Verkaufspreis in Firmenwährung, höchstens vier Nachkommastellen.</param>
/// <param name="CalcCode">Kennzeichen «Calc».</param>
public sealed record CalculationTemplateLineInput(
    Guid? Id,
    int SortOrder,
    string? Description,
    bool IsServiceItem,
    bool IsSalesItem,
    bool IsIncluded,
    decimal Price,
    decimal SalesPrice,
    string? CalcCode);

/// <summary>
/// Der ganze Inhalt der Maske «Kalkulationsschema». Zeilen, die in <c>Lines</c> fehlen, werden
/// gelöscht; fehlt die Liste ganz (<c>null</c>), bleiben die Zeilen unverändert.
/// </summary>
public sealed record CalculationTemplateInput(
    string? Name,
    int CarrierTypeNumber,
    IReadOnlyList<CalculationTemplateLineInput>? Lines);

internal static class CalculationTemplateMapping
{
    public static CalculationTemplateDto ToDto(this CalculationTemplate template) =>
        new(
            template.Id.Value,
            template.LegacyId,
            template.Name,
            template.CarrierTypeNumber,
            template.Version,
            template.ActiveLines
                .Select(line => new CalculationTemplateLineDto(
                    line.Id.Value,
                    line.LegacyId,
                    line.SortOrder,
                    line.Description,
                    line.IsServiceItem,
                    line.IsSalesItem,
                    line.IsIncluded,
                    line.Price,
                    line.SalesPrice,
                    line.CalcCode))
                .ToList());

    public static CalculationTemplateOption ToOption(this CalculationTemplate template) =>
        new(
            template.Id.Value,
            template.LegacyId,
            template.Name,
            template.CarrierTypeNumber,
            template.ActiveLines.Count());

    public static CalculationTemplateLineData ToData(this CalculationTemplateLineInput line) =>
        new(
            line.SortOrder,
            line.Description,
            line.IsServiceItem,
            line.IsSalesItem,
            line.IsIncluded,
            line.Price,
            line.SalesPrice,
            line.CalcCode);
}
