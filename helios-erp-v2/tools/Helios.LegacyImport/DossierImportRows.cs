using System.Globalization;
using System.Text.Json;

namespace Helios.LegacyImport;

// Zeilen der Exporte für die Übernahme des Dossiers (Paket D7; Entwurf Dossier, Abschnitt 7). Die
// Befehle stehen in DossierImport.cs («dossiers»), DossierStepImport.cs («dossier-steps») und
// DossierLinkImport.cs («dossier-links»).

/// <summary>Eine Zeile aus <c>tblProject</c>, wie sie <c>exports/dossiers.tblProject.sql</c> liefert.</summary>
public sealed class LegacyDossierRow : IOrderLegacyRow
{
    public int Id { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public LegacyStamp Stamp { get; init; } = DossierJson.EmptyStamp;

    /// <summary><c>intrProjectNo</c> (bigint): die Dossiernummer; leer, 0 oder negativ heisst «keine».</summary>
    public long? Number { get; init; }

    /// <summary><c>intQuotationID</c>: die Offerte des Dossiers (höchstens eine, Vertrag 2.9).</summary>
    public int QuotationId { get; init; }

    /// <summary><c>intChecklistID</c>: die Dossier-Checkliste.</summary>
    public int ChecklistId { get; init; }

    public int CustomerId { get; init; }

    /// <summary><c>strProjectName</c>: Bezeichnung, Zeile 1.</summary>
    public string? Name1 { get; init; }

    public string? Name2 { get; init; }

    public string? Name3 { get; init; }

    /// <summary><c>dtmDateFrom</c>: «Erstellungsdatum».</summary>
    public DateTime? CreatedOn { get; init; }

    /// <summary><c>dtmDateTo</c>: «Bestelldatum».</summary>
    public DateTime? OrderDate { get; init; }

    /// <summary><c>dtmFirstWorkingDate</c>: «Abschlussdatum».</summary>
    public DateTime? ClosingDate { get; init; }

    /// <summary><c>intProjectUserID</c>: Sachbearbeiter.</summary>
    public int ResponsibleUserId { get; init; }

    /// <summary><c>intExternalUserID</c>: Berater/Vermittler.</summary>
    public int ConsultantUserId { get; init; }

    /// <summary><c>intAccountManagerUserID</c>: Verkäufer.</summary>
    public int SalesUserId { get; init; }

    /// <summary><c>intOrderStatus</c>: wird nicht übernommen, nur gezählt (D-Dos-01).</summary>
    public int? Status { get; init; }

    /// <summary><c>IsActive</c>; leer gilt wie im Original als «nicht aktiv» (<c>usp_PROJ_GetProject.sql:98</c>).</summary>
    public bool IsActive { get; init; }

    /// <summary><c>IsTransfered</c>.</summary>
    public bool IsTransferred { get; init; }

    /// <summary><c>intClosingType</c>: wird nicht übernommen, nur geprüft (D-Dos-02).</summary>
    public int? ClosingType { get; init; }

    /// <summary><c>IsWMS</c>: Jahresdossier der Lager-Schnittstellen.</summary>
    public bool IsWarehouseDossier { get; init; }

    public int DepartmentId { get; init; }

    public int BranchId { get; init; }

    public static LegacyDossierRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intProjectID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = DossierLegacyMapping.ImportStamp(OrderJson.Stamp(row)),
        Number = DossierJson.Long(row, "intrProjectNo"),
        QuotationId = OrderJson.Key(row, "intQuotationID"),
        ChecklistId = OrderJson.Key(row, "intChecklistID"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        Name1 = OrderJson.Text(row, "strProjectName"),
        Name2 = OrderJson.Text(row, "strProjectName2"),
        Name3 = OrderJson.Text(row, "strProjectName3"),
        CreatedOn = OrderJson.Moment(row, "dtmDateFrom"),
        OrderDate = OrderJson.Moment(row, "dtmDateTo"),
        ClosingDate = OrderJson.Moment(row, "dtmFirstWorkingDate"),
        ResponsibleUserId = OrderJson.Key(row, "intProjectUserID"),
        ConsultantUserId = OrderJson.Key(row, "intExternalUserID"),
        SalesUserId = OrderJson.Key(row, "intAccountManagerUserID"),
        Status = OrderJson.NullableInt(row, "intOrderStatus"),
        IsActive = OrderJson.Flag(row, "IsActive"),
        IsTransferred = OrderJson.Flag(row, "IsTransfered"),
        ClosingType = OrderJson.NullableInt(row, "intClosingType"),
        IsWarehouseDossier = OrderJson.Flag(row, "IsWMS"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
        BranchId = OrderJson.Key(row, "intCompDepBraID"),
    };
}

/// <summary>Eine Zeile aus <c>tblProjectDetail</c>, wie sie <c>exports/dossiers.tblProjectDetail.sql</c> liefert.</summary>
public sealed class LegacyDossierDetailRow : IOrderLegacyRow
{
    public int Id { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public LegacyStamp Stamp { get; init; } = DossierJson.EmptyStamp;

    public int ProjectId { get; init; }

    /// <summary><c>intChecklistID</c>: die Auftrags-Checkliste (bei Typ 15).</summary>
    public int ChecklistId { get; init; }

    /// <summary><c>intContextType</c>: 15 = Auftrag, 10 = Offerte.</summary>
    public int ContextType { get; init; }

    /// <summary><c>intDataID</c>: alter Schlüssel des Auftrags (Typ 15) bzw. der Offerte (Typ 10).</summary>
    public int DataId { get; init; }

    public static LegacyDossierDetailRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intProjectDID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = DossierLegacyMapping.ImportStamp(OrderJson.Stamp(row)),
        ProjectId = OrderJson.Key(row, "intProjectID"),
        ChecklistId = OrderJson.Key(row, "intChecklistID"),
        ContextType = OrderJson.Int(row, "intContextType"),
        DataId = OrderJson.Key(row, "intDataID"),
    };
}

/// <summary>Eine Zeile aus <c>tblProjectDetailStep</c>, wie sie <c>exports/dossier-steps.tblProjectDetailStep.sql</c> liefert.</summary>
public sealed class LegacyDossierStepRow : IOrderLegacyRow
{
    public int Id { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public LegacyStamp Stamp { get; init; } = DossierJson.EmptyStamp;

    /// <summary><c>intProjectID</c>: das Dossier; 0, wenn keines eingetragen ist.</summary>
    public int ProjectId { get; init; }

    /// <summary><c>intProjectDID</c>: die Verknüpfung des Auftrags; 0 = Schritt der Dossier-Checkliste.</summary>
    public int ProjectDetailId { get; init; }

    /// <summary><c>intChecklistDID</c>: der Punkt der Projektcheckliste.</summary>
    public int ChecklistStepId { get; init; }

    public bool IsDone { get; init; }

    public bool IsNotNeeded { get; init; }

    public static LegacyDossierStepRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intProjectStepID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = DossierLegacyMapping.ImportStamp(OrderJson.Stamp(row)),
        ProjectId = OrderJson.Key(row, "intProjectID"),
        ProjectDetailId = OrderJson.Key(row, "intProjectDID"),
        ChecklistStepId = OrderJson.Key(row, "intChecklistDID"),
        IsDone = OrderJson.Flag(row, "IsDone"),
        IsNotNeeded = OrderJson.Flag(row, "IsNotNeeded"),
    };
}

/// <summary>
/// Schlüssel, Firma und Löschkennzeichen einer Zeile eines fremden Exports (<c>tblOrder.json</c> des
/// Befehls «orders», <c>tblQuotation.json</c> des Befehls «offers»): genug, um zu entscheiden, ob ein
/// fehlendes Ziel im Altsystem gelöscht ist oder nur noch nicht übernommen.
/// </summary>
/// <param name="Id">Alter Schlüssel.</param>
/// <param name="CompanyId">Firma des Altsystems; 0, wenn keine eingetragen ist.</param>
/// <param name="IsDeleted">Im Altsystem gelöscht (<c>dbStatus = 'D'</c>).</param>
public sealed record LegacyKeyRow(int Id, int CompanyId, bool IsDeleted)
{
    /// <summary>Aus <c>tblOrder.json</c> (Export <c>orders.tblOrder.sql</c>).</summary>
    public static LegacyKeyRow ParseOrder(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intOrderID"),
        OrderJson.Key(row, "intCompanyID"),
        OrderJson.IsDeleted(row));

    /// <summary>Aus <c>tblQuotation.json</c> (Export <c>offers.tblQuotation.sql</c>).</summary>
    public static LegacyKeyRow ParseQuotation(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intQuotationID"),
        OrderJson.Key(row, "intCompanyID"),
        OrderJson.IsDeleted(row));
}

/// <summary>Liest Werte der Dossier-Exporte, die <see cref="LegacyJson"/> und <see cref="OrderJson"/> nicht abdecken.</summary>
internal static class DossierJson
{
    /// <summary>Prüfangaben einer Zeile ohne Angaben.</summary>
    public static readonly LegacyStamp EmptyStamp = new(null, string.Empty, null, string.Empty);

    /// <summary>Ganze Zahl bis 64 Bit (z. B. <c>intrProjectNo</c>, bigint) als Zahl oder Text; leer ergibt <c>null</c>.</summary>
    public static long? Long(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                if (value.TryGetInt64(out var number))
                {
                    return number;
                }

                if (value.TryGetDecimal(out var fraction) && fraction == decimal.Truncate(fraction)
                    && fraction >= long.MinValue && fraction <= long.MaxValue)
                {
                    return (long)fraction;
                }

                throw new FormatException($"{name} ist keine ganze Zahl.");

            case JsonValueKind.String:
                var text = (value.GetString() ?? string.Empty).Trim();
                if (text.Length == 0)
                {
                    return null;
                }

                if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                {
                    return parsed;
                }

                if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedFraction)
                    && parsedFraction == decimal.Truncate(parsedFraction)
                    && parsedFraction >= long.MinValue && parsedFraction <= long.MaxValue)
                {
                    return (long)parsedFraction;
                }

                throw new FormatException($"{name} ist keine ganze Zahl.");

            default:
                return null;
        }
    }
}
