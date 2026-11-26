using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblEmployee</c>, wie sie <c>exports/employees.tblEmployee.sql</c> liefert.</summary>
/// <param name="PersonId"><c>intEmpAddrID</c>: die Person in <c>tblEmployeeAddress</c>; <c>null</c> ohne.</param>
/// <param name="EmployeeType"><c>intType</c>: Art des Mitarbeiters (Typ 1012); <c>null</c> ohne (im Altsystem 0).</param>
/// <param name="HasPicture">Ein Bild ist vorhanden; das Bild selbst wird nicht exportiert.</param>
/// <param name="HasGoodConductCertificate"><c>IsGoodConductCertificate</c>: ein Führungszeugnis liegt vor (heikle Angabe).</param>
/// <param name="HasSensitiveColumns">Der Export enthält die Spalte des Führungszeugnisses; <c>false</c> bei einem älteren Export.</param>
public sealed record LegacyEmployeeRow(
    int Id,
    int? PersonId,
    int? EmployeeType,
    bool IsActive,
    bool HasPicture,
    int? DepartmentId,
    int? CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp,
    bool HasGoodConductCertificate = false,
    bool HasSensitiveColumns = false)
{
    public static IReadOnlyList<LegacyEmployeeRow> ReadFile(string path) => LegacyVehicleFiles.Read(path, Parse);

    private static LegacyEmployeeRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intEmployeeID"),
            Positive(LegacyJson.ReadInt(row, "intEmpAddrID")),
            Positive(LegacyJson.ReadInt(row, "intType")),
            LegacyJson.ReadFlag(row, "IsActive"),
            LegacyJson.ReadFlag(row, "HasPicture"),
            Positive(LegacyJson.ReadInt(row, "intCompDepID")),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row),
            LegacyJson.ReadFlag(row, "IsGoodConductCertificate"),
            row.TryGetProperty("IsGoodConductCertificate", out _));

    /// <summary>Das Altsystem schreibt 0 (oder -1), wo es keinen Verweis gibt.</summary>
    internal static int? Positive(int? value) => value > 0 ? value : null;
}

/// <summary>Eine Zeile aus <c>tblEmployeeAddress</c>: die Angaben zur Person eines Mitarbeiters.</summary>
/// <param name="PersonnelNumber"><c>intAbacusID</c>.</param>
/// <param name="LanguageCode">Sprachcode aus <c>xst_Language</c>, z. B. «de-DE».</param>
/// <param name="SalaryType"><c>intSaleryTyp</c>: Lohnart (1 = Monatslohn, 2 = Stundenlohn); <c>null</c> ohne (heikle Angabe).</param>
/// <param name="HolidayBalance"><c>decHolidayBalance</c>: Feriensaldo; <c>null</c> ohne (heikle Angabe).</param>
/// <param name="HasSensitiveColumns">Der Export enthält Lohnart und Feriensaldo; <c>false</c> bei einem älteren Export.</param>
public sealed record LegacyEmployeePersonRow(
    int Id,
    int PersonnelNumber,
    int? SalutationId,
    int? LanguageId,
    string? LanguageCode,
    int? CountryId,
    IReadOnlyDictionary<string, string?> Texts,
    DateTime? DateOfBirth,
    DateTime? DateOfJoining,
    DateTime? DateOfLeaving,
    bool IsDeleted,
    int? SalaryType = null,
    decimal? HolidayBalance = null,
    bool HasSensitiveColumns = false)
{
    /// <summary>Textspalten des Exports.</summary>
    public static readonly IReadOnlyList<string> TextColumns =
    [
        "strBatchID", "strShortName", "strName", "strFirstName", "strTitle", "strAddress1", "strAddress2", "strAddress3",
        "strAddress4", "strAddress5", "strZip", "strCity", "strPhone1", "strPhone2", "strFax", "strMobile", "strEMail",
        "strRemarks", "strDesignation",
    ];

    public string? Text(string column) => Texts.TryGetValue(column, out var value) ? value : null;

    public static IReadOnlyList<LegacyEmployeePersonRow> ReadFile(string path) => LegacyVehicleFiles.Read(path, Parse);

    private static LegacyEmployeePersonRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intEmpAddrID"),
            Math.Max(LegacyJson.ReadInt(row, "intAbacusID") ?? 0, 0),
            LegacyEmployeeRow.Positive(LegacyJson.ReadInt(row, "intSalutationID")),
            LegacyEmployeeRow.Positive(LegacyJson.ReadInt(row, "intLanguageID")),
            LegacyJson.ReadText(row, "strLangCode"),
            LegacyEmployeeRow.Positive(LegacyJson.ReadInt(row, "intCountryID")),
            TextColumns.ToDictionary(column => column, column => LegacyJson.ReadText(row, column)),
            LegacyJson.ReadDateTime(row, "dtmDateOfBirth"),
            LegacyJson.ReadDateTime(row, "dtmDateOfJoining"),
            LegacyJson.ReadDateTime(row, "dtmDateOfLeaving"),
            LegacyJson.ReadIsDeleted(row),
            LegacyEmployeeRow.Positive(LegacyJson.ReadInt(row, "intSaleryTyp")),
            LegacyVehicleFiles.ReadDecimal(row, "decHolidayBalance"),
            row.TryGetProperty("intSaleryTyp", out _) && row.TryGetProperty("decHolidayBalance", out _));
}

/// <summary>Eine Zeile aus <c>tblEmployeeLicense</c>.</summary>
/// <param name="Kind"><c>intType</c>: 1 = Führerschein, 2 = Bewilligung.</param>
public sealed record LegacyEmployeeLicenseRow(int Id, int EmployeeId, int Kind, int LicenseType, bool IsDeleted)
{
    public static IReadOnlyList<LegacyEmployeeLicenseRow> ReadFile(string path) => LegacyVehicleFiles.Read(path, Parse);

    private static LegacyEmployeeLicenseRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intEmplLicenseID"),
            LegacyJson.ReadInt(row, "intEmployeeID") ?? 0,
            LegacyJson.ReadInt(row, "intType") ?? 0,
            LegacyJson.ReadInt(row, "intLicenseType") ?? 0,
            LegacyJson.ReadIsDeleted(row));
}

/// <summary>Eine Zeile aus <c>tblEmployeeDetail</c>: Funktion, Fähigkeit oder Beurteilung mit Punkten.</summary>
/// <param name="Kind"><c>intType</c>: 1 = Funktion, 2 = Fähigkeit, 3 = Beurteilung.</param>
public sealed record LegacyEmployeeDetailRow(int Id, int EmployeeId, int Kind, int FunctionId, int Points, bool IsDeleted)
{
    public static IReadOnlyList<LegacyEmployeeDetailRow> ReadFile(string path) => LegacyVehicleFiles.Read(path, Parse);

    private static LegacyEmployeeDetailRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intEmployeeDID"),
            LegacyJson.ReadInt(row, "intEmployeeID") ?? 0,
            LegacyJson.ReadInt(row, "intType") ?? 0,
            LegacyJson.ReadInt(row, "intFunctionID") ?? 0,
            LegacyJson.ReadInt(row, "intPoints") ?? 0,
            LegacyJson.ReadIsDeleted(row));
}

/// <summary>Eine Zeile aus <c>tblEmployeeLeaveDetail</c>.</summary>
/// <param name="LeaveReason"><c>intEmployeeLeave</c>: Grund der Absenz (Typ 1024); <c>null</c> ohne (heikle Angabe).</param>
/// <param name="HasReasonColumn">Der Export enthält den Grund der Absenz; <c>false</c> bei einem älteren Export.</param>
public sealed record LegacyEmployeeLeaveRow(
    int Id,
    int EmployeeId,
    DateTime? Date,
    DateTime? TimeFrom,
    DateTime? TimeTo,
    bool IsDeleted,
    LegacyStamp Stamp,
    int? LeaveReason = null,
    bool HasReasonColumn = false)
{
    public static IReadOnlyList<LegacyEmployeeLeaveRow> ReadFile(string path) => LegacyVehicleFiles.Read(path, Parse);

    private static LegacyEmployeeLeaveRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intEmpLeaveID"),
            LegacyJson.ReadInt(row, "intEmployeeID") ?? 0,
            LegacyJson.ReadDateTime(row, "dtmLeaveDate"),
            LegacyJson.ReadDateTime(row, "dtmTimeFrom"),
            LegacyJson.ReadDateTime(row, "dtmTimeTo"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row),
            LegacyEmployeeRow.Positive(LegacyJson.ReadInt(row, "intEmployeeLeave")),
            row.TryGetProperty("intEmployeeLeave", out _));
}

/// <summary>Die exportierten Zeilen aller fünf Tabellen der Mitarbeiter.</summary>
public sealed record EmployeeImportSource(
    IReadOnlyList<LegacyEmployeeRow> Employees,
    IReadOnlyList<LegacyEmployeePersonRow> Persons,
    IReadOnlyList<LegacyEmployeeLicenseRow> Licenses,
    IReadOnlyList<LegacyEmployeeDetailRow> Details,
    IReadOnlyList<LegacyEmployeeLeaveRow> Leaves);

/// <summary>Ids des neuen Systems zu den Schlüsseln des Altsystems, auf die ein Mitarbeiter verweist.</summary>
/// <param name="Departments"><c>intCompDepID</c> zu Bereich.</param>
/// <param name="Salutations"><c>intSalutationID</c> zu Anrede.</param>
/// <param name="Countries"><c>intCountryID</c> zu Land.</param>
public sealed record EmployeeImportLookups(
    IReadOnlyDictionary<int, Guid> Departments,
    IReadOnlyDictionary<int, Guid> Salutations,
    IReadOnlyDictionary<int, Guid> Countries);

/// <summary>Ergebnis eines Übernahmelaufs der Mitarbeiter. Zeilen werden nur mit ihrem alten Schlüssel genannt.</summary>
public sealed class EmployeeImportReport
{
    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Mitarbeiter übernommen werden; <c>null</c>, wenn der Export nur eine Firma enthält.</summary>
    public int? LegacyCompanyId { get; set; }

    // ---- tblEmployee / tblEmployeeAddress ----
    public int EmployeeRows { get; set; }

    public int PersonRows { get; set; }

    public int Employees { get; set; }

    public int EmployeesAsDeleted { get; set; }

    public int EmployeesInactive { get; set; }

    public int EmployeesSkipped { get; set; }

    public int EmployeesOtherCompany { get; set; }

    public int EmployeesFailed { get; set; }

    /// <summary>Mitarbeiter (<c>intEmployeeID</c>), deren Bemerkungen aus RTF in reinen Text gewandelt wurden.</summary>
    public List<int> RtfRemarksLegacyIds { get; } = [];

    /// <summary>Mitarbeiter (<c>intEmployeeID</c>) mit einem Bild; Bilder werden nicht übernommen.</summary>
    public List<int> PictureLegacyIds { get; } = [];

    // ---- Heikle Angaben (Führungszeugnis, Lohnart, Feriensaldo, Grund der Absenz): nur Anzahlen ----

    /// <summary>Neu übernommene Mitarbeiter, die mindestens eine heikle Angabe führen.</summary>
    public int SensitiveEmployees { get; set; }

    /// <summary>Bereits übernommene Mitarbeiter, denen die heiklen Angaben nachgetragen wurden.</summary>
    public int SensitiveEmployeesBackfilled { get; set; }

    /// <summary>
    /// Bereits übernommene Mitarbeiter mit heiklen Angaben im Altsystem, die unberührt blieben: Sie
    /// führen schon heikle Angaben oder wurden im neuen System geändert.
    /// </summary>
    public int SensitiveEmployeesUntouched { get; set; }

    /// <summary>Neu übernommene Absenzen mit einem Grund.</summary>
    public int LeaveReasons { get; set; }

    /// <summary>Bereits übernommene Absenzen, denen der Grund nachgetragen wurde.</summary>
    public int LeaveReasonsBackfilled { get; set; }

    /// <summary>
    /// Bereits übernommene Absenzen mit einem Grund im Altsystem, die unberührt blieben: Sie führen
    /// schon einen Grund oder wurden im neuen System geändert.
    /// </summary>
    public int LeaveReasonsUntouched { get; set; }

    // ---- tblEmployeeLicense ----
    public int LicenseRows { get; set; }

    public int Licenses { get; set; }

    public int LicensesSkipped { get; set; }

    public int LicensesDeleted { get; set; }

    public int LicensesFailed { get; set; }

    // ---- tblEmployeeDetail ----
    public int DetailRows { get; set; }

    public int Qualifications { get; set; }

    public int QualificationsSkipped { get; set; }

    public int QualificationsDeleted { get; set; }

    public int QualificationsFailed { get; set; }

    // ---- tblEmployeeLeaveDetail ----
    public int LeaveRows { get; set; }

    public int Leaves { get; set; }

    public int LeavesAsDeleted { get; set; }

    public int LeavesSkipped { get; set; }

    /// <summary>Absenzen von Mitarbeitern, die nicht übernommen werden (andere Firma oder Mitarbeiter nicht vorhanden).</summary>
    public int LeavesWithoutEmployee { get; set; }

    public int LeavesFailed { get; set; }

    // ---- Fahrzeuge: Fahrer und stellvertretender Fahrer ----

    /// <summary>Fahrzeuge, bei denen der Fahrer aus dem Schlüssel des Altsystems gesetzt wurde.</summary>
    public int VehicleDriversLinked { get; set; }

    /// <summary>Fahrzeuge, bei denen der stellvertretende Fahrer aus dem Schlüssel des Altsystems gesetzt wurde.</summary>
    public int VehicleDeputyDriversLinked { get; set; }

    /// <summary>Verweise von Fahrzeugen auf einen Mitarbeiter, den es unter den übernommenen nicht gibt.</summary>
    public int VehicleDriversUnresolved { get; set; }

    public int VehiclesFailed { get; set; }

    public int Failed => EmployeesFailed + LicensesFailed + QualificationsFailed + LeavesFailed + VehiclesFailed;

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"tblEmployee: {EmployeeRows} Quellzeilen ({PersonRows} Personen in tblEmployeeAddress), {Employees} übernommen " +
        $"(davon {EmployeesAsDeleted} als gelöscht, {EmployeesInactive} nicht aktiv, {RtfRemarksLegacyIds.Count} mit Bemerkungen aus RTF), " +
        $"{EmployeesSkipped} übersprungen (bereits vorhanden), {EmployeesOtherCompany} übersprungen (andere Firma), {EmployeesFailed} fehlgeschlagen; " +
        $"tblEmployeeLicense: {LicenseRows} Quellzeilen, {Licenses} übernommen, {LicensesSkipped} übersprungen (bereits vorhanden, doppelt oder ohne Mitarbeiter), " +
        $"{LicensesDeleted} gelöschte weggelassen, {LicensesFailed} fehlgeschlagen; " +
        $"tblEmployeeDetail: {DetailRows} Quellzeilen, {Qualifications} übernommen, {QualificationsSkipped} übersprungen (bereits vorhanden, doppelt, ohne Mitarbeiter oder ohne Funktion), " +
        $"{QualificationsDeleted} gelöschte weggelassen, {QualificationsFailed} fehlgeschlagen; " +
        $"tblEmployeeLeaveDetail: {LeaveRows} Quellzeilen, {Leaves} übernommen (davon {LeavesAsDeleted} als gelöscht), " +
        $"{LeavesSkipped} übersprungen (bereits vorhanden), {LeavesWithoutEmployee} ohne übernommenen Mitarbeiter, {LeavesFailed} fehlgeschlagen; " +
        $"Fahrzeuge: {VehicleDriversLinked} Fahrer und {VehicleDeputyDriversLinked} stellvertretende Fahrer zugeordnet, " +
        $"{VehicleDriversUnresolved} Verweise ohne übernommenen Mitarbeiter, {VehiclesFailed} fehlgeschlagen; " +
        $"heikle Angaben (nur für Administratoren sichtbar): {SensitiveEmployees} neue Mitarbeiter mit solchen Angaben, " +
        $"{SensitiveEmployeesBackfilled} bestehenden nachgetragen, {SensitiveEmployeesUntouched} bestehende unberührt; " +
        $"{LeaveReasons} neue Absenzen mit Grund, {LeaveReasonsBackfilled} bestehenden der Grund nachgetragen, " +
        $"{LeaveReasonsUntouched} bestehende unberührt" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt die Mitarbeiter aus <c>tblEmployee</c> mit den Angaben zur Person aus
/// <c>tblEmployeeAddress</c>, ihre Führerscheine und Bewilligungen aus <c>tblEmployeeLicense</c>,
/// ihre Qualifikationen aus <c>tblEmployeeDetail</c> und ihre Absenzen aus
/// <c>tblEmployeeLeaveDetail</c> (Befehl <c>employees</c>). Danach setzt sie bei den Fahrzeugen
/// Fahrer und stellvertretenden Fahrer aus den festgehaltenen Schlüsseln des Altsystems.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen werden die fünf JSON-Dateien im Export-Ordner, nie eine Datenbank.</item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt am Schlüssel des Altsystems) werden übersprungen.</item>
/// <item>
/// Enthält der Export mehrere Firmen, gilt die Firma des Altsystems, mit der die Firma des
/// Mandanten verknüpft ist (<c>Company.LegacyId</c>), sonst Firma 1. Führerscheine, Qualifikationen
/// und Absenzen folgen ihrem Mitarbeiter.
/// </item>
/// <item>
/// Vorher zu übernehmen: Funktionen (<c>resource-functions</c>), Bereiche (<c>departments</c>),
/// Anreden (<c>salutations</c>), Länder (<c>countries</c>) und Fahrzeuge (<c>vehicles</c>). Ein
/// Verweis, dessen Ziel fehlt, bleibt leer und steht im Bericht.
/// </item>
/// <item>Nicht übernommen wird das Bild; der Export liefert es nicht.</item>
/// <item>
/// Heikle Angaben (Führungszeugnis, Lohnart, Feriensaldo, Grund einer Absenz) werden übernommen
/// und bei bereits übernommenen Mitarbeitern und Absenzen nachgetragen. Nachgetragen wird nur, wo
/// die Zeile noch keine solche Angabe führt und seit der Übernahme nicht geändert wurde (letzte
/// Änderung nicht nach dem jüngsten Zeitstempel des Exports); im neuen System geänderte Zeilen
/// bleiben unberührt. Der Grund der Absenzen wird in Stapeln nachgetragen, ohne die Audit-Felder zu
/// ändern. Der Bericht nennt dazu nur Anzahlen.
/// </item>
/// <item>
/// Daten vor 1901 gelten als leer (das Altsystem schreibt für ein leeres Datum den 1.1.1900).
/// Bemerkungen sind im Altsystem formatierter Text (RTF) und werden reiner Text; der Bericht nennt
/// die betroffenen Mitarbeiter.
/// </item>
/// <item>Texte, die länger sind als das neue Feld, werden gekürzt; der Bericht nennt Mitarbeiter und Feld.</item>
/// <item>
/// Gelöschte Mitarbeiter und Absenzen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen,
/// gelöschte Führerscheine, Bewilligungen und Qualifikationen weggelassen.
/// </item>
/// <item>
/// Mitarbeiter, Unterlisten und die Zuordnung bei den Fahrzeugen werden in einem Zug gespeichert,
/// die Absenzen danach in Stapeln. Bricht ein Stapel ab, holt ein zweiter Lauf den Rest nach.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Namen und ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class EmployeeImport
{
    public const string Command = "employees";

    public const string EmployeeFileName = "tblEmployee.json";
    public const string PersonFileName = "tblEmployeeAddress.json";
    public const string LicenseFileName = "tblEmployeeLicense.json";
    public const string DetailFileName = "tblEmployeeDetail.json";
    public const string LeaveFileName = "tblEmployeeLeaveDetail.json";

    /// <summary>Anzahl Absenzen je Speichervorgang.</summary>
    public const int DefaultLeaveBatchSize = 5000;

    private const int UserNameMaxLength = 100;

    /// <summary>So viele Schlüssel nennt eine Sammelmeldung höchstens; der Rest wird gezählt.</summary>
    private const int MaxListedIds = 50;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    private static readonly DateTime EmptyDateLimit = new(1901, 1, 1);

    private static readonly StaffSensitiveData NoSensitive = new();

    /// <summary>Führt die Übernahme aus und gibt den Exit-Code zurück (0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen).</summary>
    public static async Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);

        EmployeeImportReport report;
        try
        {
            if (tenantId == Guid.Empty)
            {
                throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
            }

            var source = new EmployeeImportSource(
                LegacyEmployeeRow.ReadFile(Path.Combine(exportDirectory, EmployeeFileName)),
                LegacyEmployeePersonRow.ReadFile(Path.Combine(exportDirectory, PersonFileName)),
                LegacyEmployeeLicenseRow.ReadFile(Path.Combine(exportDirectory, LicenseFileName)),
                LegacyEmployeeDetailRow.ReadFile(Path.Combine(exportDirectory, DetailFileName)),
                LegacyEmployeeLeaveRow.ReadFile(Path.Combine(exportDirectory, LeaveFileName)));

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();

            // Die Firma wird nur gebraucht, wenn der Export mehrere enthält.
            int? legacyCompanyId = null;
            if (source.Employees.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
            {
                legacyCompanyId = await ResourceFunctionImport.FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            }

            var lookups = await LoadLookupsAsync(
                services.GetRequiredService<AddressDbContext>(), systemAdmin, tenantId, cancellationToken);

            var context = services.GetRequiredService<EmployeeDbContext>();
            report = await ImportAsync(
                context, source, lookups, tenantId, legacyCompanyId, dryRun, DefaultLeaveBatchSize, cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde.
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return 1;
        }

        Console.WriteLine(report.Summary());
        foreach (var issue in report.Issues)
        {
            Console.WriteLine("  ! " + issue);
        }

        if (reportPath is not null)
        {
            var jsonOptions = new JsonSerializerOptions
            {
                WriteIndented = true,

                // Umlaute lesbar statt als Escape-Folge; der Bericht wird von Menschen geprüft.
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            };

            var fullPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, jsonOptions), cancellationToken);
            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? 2 : 0;
    }

    /// <summary>
    /// Sammelt die Ids des neuen Systems für Bereiche, Anreden und Länder, jeweils einschliesslich
    /// gelöschter Einträge: Ein Mitarbeiter behält seinen Verweis.
    /// </summary>
    public static async Task<EmployeeImportLookups> LoadLookupsAsync(
        AddressDbContext addresses,
        SystemAdminDbContext systemAdmin,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        ArgumentNullException.ThrowIfNull(systemAdmin);

        var departments = await LegacyDepartments.LoadAsync(systemAdmin, tenantId, cancellationToken);

        var salutations = await addresses.Set<Salutation>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(salutation => salutation.TenantId == tenantId && salutation.LegacyId != null)
            .Select(salutation => new { salutation.Id, LegacyId = salutation.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var countries = await CountryImport.LoadIdMapAsync(addresses, tenantId, cancellationToken);

        return new EmployeeImportLookups(
            departments,
            salutations.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value),
            countries.ToDictionary(entry => entry.Key, entry => entry.Value.Value));
    }

    /// <summary>Übernimmt die Zeilen in den Kontext und speichert, ausser im Probelauf.</summary>
    /// <param name="legacyCompanyId">
    /// Nur Mitarbeiter dieser Firma des Altsystems übernehmen; <c>null</c> übernimmt alle (der Export
    /// enthält dann nur eine Firma).
    /// </param>
    /// <param name="leaveBatchSize">Anzahl Absenzen je Speichervorgang.</param>
    public static async Task<EmployeeImportReport> ImportAsync(
        EmployeeDbContext context,
        EmployeeImportSource source,
        EmployeeImportLookups lookups,
        Guid tenantId,
        int? legacyCompanyId,
        bool dryRun,
        int leaveBatchSize = DefaultLeaveBatchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(lookups);
        ArgumentOutOfRangeException.ThrowIfLessThan(leaveBatchSize, 1);

        if (legacyCompanyId is null && source.Employees.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
        {
            throw new InvalidDataException(
                "Der Export enthält Mitarbeiter mehrerer Firmen des Altsystems; die zu übernehmende Firma ist nicht angegeben.");
        }

        EnsureUnique(source.Employees.Select(row => row.Id), "intEmployeeID");
        EnsureUnique(source.Persons.Select(row => row.Id), "intEmpAddrID");
        EnsureUnique(source.Licenses.Select(row => row.Id), "intEmplLicenseID");
        EnsureUnique(source.Details.Select(row => row.Id), "intEmployeeDID");
        EnsureUnique(source.Leaves.Select(row => row.Id), "intEmpLeaveID");

        var report = new EmployeeImportReport
        {
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            EmployeeRows = source.Employees.Count,
            PersonRows = source.Persons.Count,
            LicenseRows = source.Licenses.Count,
            DetailRows = source.Details.Count,
            LeaveRows = source.Leaves.Count,
        };

        var memberSet = context.Set<StaffMember>();
        var persons = source.Persons.ToDictionary(row => row.Id);

        // Heikle Angaben: Was nach dem jüngsten Zeitstempel des Exports geändert wurde, ist im neuen
        // System geändert worden und bleibt beim Nachtragen unberührt.
        var cutoff = ExportCutoff(source);
        if (source.Employees.Any(row => !row.HasSensitiveColumns)
            || source.Persons.Any(row => !row.HasSensitiveColumns)
            || source.Leaves.Any(row => !row.HasReasonColumn))
        {
            report.Issues.Add(
                "Der Export enthält die heiklen Angaben nicht vollständig (IsGoodConductCertificate, intSaleryTyp, decHolidayBalance, intEmployeeLeave): " +
                "Er stammt aus älteren Abfragen. Fehlende Angaben werden weder übernommen noch nachgetragen; " +
                "den Export mit den aktuellen Dateien employees.*.sql wiederholen.");
        }

        // Funktionen des Mandanten (auch gelöschte): alter Schlüssel -> neue Id und Art.
        var functions = (await context.Set<ResourceFunction>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(function => function.TenantId == tenantId && function.LegacyId != null)
                .Select(function => new { LegacyId = function.LegacyId!.Value, function.Id, function.Kind })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => (entry.Id, entry.Kind));

        // Bereits übernommene Mitarbeiter (auch gelöschte) samt Unterlisten: alter Schlüssel -> Mitarbeiter.
        var known = (await memberSet
                .IgnoreQueryFilters()
                .AsSplitQuery()
                .Where(member => member.TenantId == tenantId && member.LegacyId != null)
                .ToListAsync(cancellationToken))
            .ToDictionary(member => member.LegacyId!.Value);

        // ---- Mitarbeiter --------------------------------------------------------------------

        var created = new List<StaffMember>();
        var withoutPerson = new List<int>();
        var withoutName = new List<int>();
        var deletedPerson = new List<int>();
        var unknownLanguage = new List<int>();
        var leavingBeforeJoining = new List<int>();
        var personUse = new Dictionary<int, List<int>>();

        foreach (var row in source.Employees.OrderBy(entry => entry.Id))
        {
            if (legacyCompanyId is not null && (row.CompanyId ?? 0) != legacyCompanyId)
            {
                report.EmployeesOtherCompany++;
                continue;
            }

            if (known.TryGetValue(row.Id, out var existing))
            {
                report.EmployeesSkipped++;
                BackfillSensitive(existing, row, persons, cutoff, report);
                continue;
            }

            LegacyEmployeePersonRow? person = null;
            if (row.PersonId is { } personId && persons.TryGetValue(personId, out person))
            {
                if (!personUse.TryGetValue(personId, out var users))
                {
                    users = [];
                    personUse[personId] = users;
                }

                users.Add(row.Id);
                if (person.IsDeleted && !row.IsDeleted)
                {
                    deletedPerson.Add(row.Id);
                }
            }
            else
            {
                withoutPerson.Add(row.Id);
            }

            Guid? Resolve(int? legacyId, IReadOnlyDictionary<int, Guid> map, string what)
            {
                if (legacyId is not { } key)
                {
                    return null;
                }

                if (map.TryGetValue(key, out var id))
                {
                    return id;
                }

                report.Issues.Add($"Mitarbeiter {row.Id}: {what} {key} gibt es unter den übernommenen nicht; ohne diese Angabe übernommen.");
                return null;
            }

            var remarksSource = person?.Text("strRemarks");
            if (LegacyContractText.IsRtf(remarksSource))
            {
                report.RtfRemarksLegacyIds.Add(row.Id);
            }

            string? Fit(string column, int maxLength, bool multiLine = false)
            {
                var value = person?.Text(column);
                var text = multiLine
                    ? StaffMember.NormalizeText(LegacyContractText.ToPlainText(value))
                    : StaffMember.NormalizeLine(value);
                if (text.Length <= maxLength)
                {
                    return text;
                }

                report.Issues.Add($"Mitarbeiter {row.Id}: {column} ist länger als {maxLength} Zeichen und wurde gekürzt.");
                return text[..maxLength].TrimEnd();
            }

            var language = MapLanguage(person);
            if (language.Length == 0 && person?.LanguageId is not null)
            {
                unknownLanguage.Add(row.Id);
            }

            var joining = ToDate(person?.DateOfJoining);
            var leaving = ToDate(person?.DateOfLeaving);
            if (joining is not null && leaving is not null && leaving < joining)
            {
                leavingBeforeJoining.Add(row.Id);
            }

            StaffMember member;
            try
            {
                member = StaffMember.Create(
                    StaffMemberId.New(),
                    new StaffMemberData
                    {
                        DepartmentId = Resolve(row.DepartmentId, lookups.Departments, "Den Bereich"),
                        EmployeeType = row.EmployeeType,
                        IsActive = row.IsActive,
                        PersonnelNumber = person?.PersonnelNumber ?? 0,
                        BatchId = Fit("strBatchID", StaffMember.TextMaxLength),
                        SalutationId = Resolve(person?.SalutationId, lookups.Salutations, "Die Anrede"),
                        Title = Fit("strTitle", StaffMember.TextMaxLength),
                        LastName = Fit("strName", StaffMember.TextMaxLength),
                        FirstName = Fit("strFirstName", StaffMember.TextMaxLength),
                        ShortName = Fit("strShortName", StaffMember.TextMaxLength),
                        Language = language,
                        AddressSupplement = Fit("strAddress1", StaffMember.TextMaxLength),
                        Street1 = Fit("strAddress2", StaffMember.TextMaxLength),
                        Street2 = Fit("strAddress3", StaffMember.TextMaxLength),
                        Street3 = Fit("strAddress4", StaffMember.TextMaxLength),
                        Street4 = Fit("strAddress5", StaffMember.TextMaxLength),
                        ZipCode = Fit("strZip", StaffMember.ZipCodeMaxLength),
                        City = Fit("strCity", StaffMember.TextMaxLength),
                        CountryId = Resolve(person?.CountryId, lookups.Countries, "Das Land"),
                        PhonePrivate = Fit("strPhone1", StaffMember.PhoneMaxLength),
                        PhoneBusiness = Fit("strPhone2", StaffMember.PhoneMaxLength),
                        Fax = Fit("strFax", StaffMember.PhoneMaxLength),
                        Mobile = Fit("strMobile", StaffMember.PhoneMaxLength),
                        Email = Fit("strEMail", StaffMember.TextMaxLength),
                        Designation = Fit("strDesignation", StaffMember.DesignationMaxLength),
                        DateOfBirth = ToDate(person?.DateOfBirth),
                        DateOfJoining = joining,
                        DateOfLeaving = leaving,
                        Remarks = Fit("strRemarks", StaffMember.RemarksMaxLength, multiLine: true),
                        Sensitive = SensitiveOf(row, person),
                    },
                    legacyId: row.Id,
                    legacyAddressId: person?.Id);
            }
            catch (DomainException exception)
            {
                report.EmployeesFailed++;
                report.Issues.Add($"Mitarbeiter {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (person is not null && member.LastName.Length == 0)
            {
                withoutName.Add(row.Id);
            }

            if (row.HasPicture)
            {
                report.PictureLegacyIds.Add(row.Id);
            }

            member.SetTenant(tenantId);
            member.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                member.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                member.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.EmployeesAsDeleted++;
            }

            if (!row.IsActive)
            {
                report.EmployeesInactive++;
            }

            if (SensitiveOf(row, person) != NoSensitive)
            {
                report.SensitiveEmployees++;
            }

            report.Employees++;
            known[row.Id] = member;
            created.Add(member);
        }

        // ---- Führerscheine und Bewilligungen: für neue und für bereits übernommene Mitarbeiter ----

        var knownLicenseIds = known.Values
            .SelectMany(member => member.Licenses)
            .Where(license => license.LegacyId is not null)
            .Select(license => license.LegacyId!.Value)
            .ToHashSet();
        var licensesWithoutEmployee = new List<int>();
        var licensesInvalid = new List<int>();

        foreach (var row in source.Licenses.OrderBy(entry => entry.Id))
        {
            if (row.IsDeleted)
            {
                report.LicensesDeleted++;
                continue;
            }

            if (knownLicenseIds.Contains(row.Id))
            {
                report.LicensesSkipped++;
                continue;
            }

            if (!known.TryGetValue(row.EmployeeId, out var member))
            {
                // Mitarbeiter einer anderen Firma, nicht übernommen oder nicht im Export.
                report.LicensesSkipped++;
                licensesWithoutEmployee.Add(row.Id);
                continue;
            }

            if (!StaffLicenseKinds.IsKnown(row.Kind) || row.LicenseType <= 0)
            {
                report.LicensesFailed++;
                licensesInvalid.Add(row.Id);
                continue;
            }

            try
            {
                if (member.AddLicense(row.Kind, row.LicenseType, row.Id))
                {
                    report.Licenses++;
                }
                else
                {
                    // Derselbe Eintrag steht beim Mitarbeiter bereits (im Altsystem doppelt erfasst).
                    report.LicensesSkipped++;
                }
            }
            catch (DomainException exception)
            {
                report.LicensesFailed++;
                report.Issues.Add($"Führerschein/Bewilligung {row.Id}: {exception.Message} Nicht übernommen.");
            }
        }

        // ---- Qualifikationen ----------------------------------------------------------------

        var knownDetailIds = known.Values
            .SelectMany(member => member.Qualifications)
            .Where(qualification => qualification.LegacyId is not null)
            .Select(qualification => qualification.LegacyId!.Value)
            .ToHashSet();
        var detailsWithoutEmployee = new List<int>();
        var detailsWithoutFunction = new List<int>();
        var detailsOtherKind = new List<int>();
        var detailsPointsAdjusted = new List<int>();
        var detailsDuplicate = new List<int>();

        foreach (var row in source.Details.OrderBy(entry => entry.Id))
        {
            if (row.IsDeleted)
            {
                report.QualificationsDeleted++;
                continue;
            }

            if (knownDetailIds.Contains(row.Id))
            {
                report.QualificationsSkipped++;
                continue;
            }

            if (!known.TryGetValue(row.EmployeeId, out var member))
            {
                report.QualificationsSkipped++;
                detailsWithoutEmployee.Add(row.Id);
                continue;
            }

            if (!functions.TryGetValue(row.FunctionId, out var function))
            {
                report.QualificationsSkipped++;
                detailsWithoutFunction.Add(row.Id);
                continue;
            }

            if (function.Kind != row.Kind)
            {
                detailsOtherKind.Add(row.Id);
            }

            var points = Math.Clamp(row.Points, 0, StaffQualification.PointsMax);
            if (points != row.Points)
            {
                detailsPointsAdjusted.Add(row.Id);
            }

            try
            {
                if (member.AddQualification(function.Id, points, row.Id))
                {
                    report.Qualifications++;
                }
                else
                {
                    // Dieselbe Funktion steht beim Mitarbeiter bereits (im Altsystem doppelt erfasst).
                    report.QualificationsSkipped++;
                    detailsDuplicate.Add(row.Id);
                }
            }
            catch (DomainException exception)
            {
                report.QualificationsFailed++;
                report.Issues.Add($"Qualifikation {row.Id}: {exception.Message} Nicht übernommen.");
            }
        }

        foreach (var member in created)
        {
            await memberSet.AddAsync(member, cancellationToken);
        }

        // ---- Fahrzeuge: Fahrer und stellvertretender Fahrer aus den alten Schlüsseln ---------

        await LinkVehicleDriversAsync(context, known, tenantId, report, cancellationToken);

        // ---- Sammelmeldungen zu Mitarbeitern und Unterlisten ---------------------------------

        var duplicateNumbers = known.Values
            .Where(member => !member.IsDeleted && member.PersonnelNumber > 0)
            .GroupBy(member => member.PersonnelNumber)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Select(member => member.LegacyId!.Value))
            .Order()
            .ToList();
        var sharedPersons = personUse.Values.Where(users => users.Count > 1).SelectMany(users => users).Order().ToList();

        AddCollected(
            report, withoutPerson, "intEmployeeID",
            "Mitarbeiter haben keine Person in tblEmployeeAddress (intEmpAddrID leer oder ohne Ziel); ohne Namen und Anschrift übernommen");
        AddCollected(
            report, withoutName, "intEmployeeID",
            "Mitarbeiter haben keinen Namen; ohne Namen übernommen, in der Maske ist er neu Pflicht");
        AddCollected(
            report, deletedPerson, "intEmployeeID",
            "Mitarbeiter verweisen auf eine gelöschte Person in tblEmployeeAddress; die Angaben zur Person wurden trotzdem übernommen");
        AddCollected(
            report, sharedPersons, "intEmployeeID",
            "Mitarbeiter teilen ihre Person (intEmpAddrID) mit einem anderen Mitarbeiter; jeder erhielt eine eigene Abschrift der Angaben");
        AddCollected(
            report, duplicateNumbers, "intEmployeeID",
            "Mitarbeiter teilen ihre Personalnummer mit einem anderen, nicht gelöschten Mitarbeiter; unverändert übernommen, " +
            "die Nummer vergibt Abacus und ändert in der Maske nur ein Administrator");
        AddCollected(
            report, unknownLanguage, "intEmployeeID",
            "Mitarbeiter haben eine Sprache, die keine der vier Sprachen ist; ohne Sprache übernommen");
        AddCollected(
            report, leavingBeforeJoining, "intEmployeeID",
            "Mitarbeiter haben ein Austrittsdatum vor dem Eintrittsdatum; unverändert übernommen, in der Maske ist das neu ein Fehler");
        AddCollected(
            report, report.PictureLegacyIds, "intEmployeeID",
            "Mitarbeiter haben ein Bild; Bilder werden nicht übernommen");
        AddCollected(
            report, report.RtfRemarksLegacyIds, "intEmployeeID",
            "Mitarbeiter haben formatierte Bemerkungen (RTF); übernommen als reiner Text, die Formatierung geht verloren");
        AddCollected(
            report, licensesWithoutEmployee, "intEmplLicenseID",
            "Führerscheine/Bewilligungen gehören zu einem Mitarbeiter, der nicht übernommen wurde (andere Firma oder nicht im Export); nicht übernommen");
        AddCollected(
            report, licensesInvalid, "intEmplLicenseID",
            "Zeilen in tblEmployeeLicense sind weder Führerschein noch Bewilligung (intType) oder haben keinen Wert (intLicenseType); nicht übernommen");
        AddCollected(
            report, detailsWithoutEmployee, "intEmployeeDID",
            "Qualifikationen gehören zu einem Mitarbeiter, der nicht übernommen wurde (andere Firma oder nicht im Export); nicht übernommen");
        AddCollected(
            report, detailsWithoutFunction, "intEmployeeDID",
            "Qualifikationen verweisen auf eine Funktion, die es unter den übernommenen Funktionen nicht gibt; nicht übernommen");
        AddCollected(
            report, detailsDuplicate, "intEmployeeDID",
            "Qualifikationen wiederholen eine Funktion, die der Mitarbeiter schon hat; nur die erste Zeile wurde übernommen");
        AddCollected(
            report, detailsOtherKind, "intEmployeeDID",
            "Qualifikationen tragen eine andere Art (intType) als ihre Funktion; übernommen, es gilt die Art der Funktion");
        AddCollected(
            report, detailsPointsAdjusted, "intEmployeeDID",
            $"Qualifikationen haben Punkte ausserhalb von 0 bis {StaffQualification.PointsMax}; auf den nächsten gültigen Wert gesetzt");

        // Neue Ids der Mitarbeiter; nach dem Speichern werden die Mitarbeiter nicht mehr verfolgt.
        var memberIds = known.ToDictionary(entry => entry.Key, entry => entry.Value.Id);

        if (!dryRun)
        {
            // Ein Speichervorgang: Mitarbeiter, Unterlisten und die Zuordnung bei den Fahrzeugen
            // entstehen gemeinsam oder gar nicht.
            await context.SaveChangesAsync(cancellationToken);
            context.ChangeTracker.Clear();
        }

        // ---- Absenzen: in Stapeln -----------------------------------------------------------

        await ImportLeavesAsync(context, source.Leaves, memberIds, tenantId, dryRun, leaveBatchSize, cutoff, report, cancellationToken);

        return report;
    }

    /// <summary>
    /// Setzt bei den Fahrzeugen des Mandanten Fahrer und stellvertretenden Fahrer aus den
    /// Schlüsseln des Altsystems, die die Übernahme der Fahrzeuge festgehalten hat. Wiederholbar:
    /// Gesetzt wird nur, wo noch kein Mitarbeiter eingetragen ist und das Fahrzeug den alten
    /// Schlüssel noch führt. Ändert oder leert ein Benutzer den Fahrer, entfernt das Fahrzeug den
    /// alten Schlüssel (<see cref="Vehicle.Change"/>); ein erneuter Lauf setzt ihn deshalb nicht wieder.
    /// </summary>
    private static async Task LinkVehicleDriversAsync(
        EmployeeDbContext context,
        Dictionary<int, StaffMember> known,
        Guid tenantId,
        EmployeeImportReport report,
        CancellationToken cancellationToken)
    {
        var vehicles = await context.Set<Vehicle>()
            .IgnoreQueryFilters()
            .Where(vehicle => vehicle.TenantId == tenantId
                && ((vehicle.DriverEmployeeLegacyId != null && vehicle.DriverEmployeeId == null)
                    || (vehicle.DeputyDriverEmployeeLegacyId != null && vehicle.DeputyDriverEmployeeId == null)))
            .ToListAsync(cancellationToken);

        var unresolved = new List<int>();

        foreach (var vehicle in vehicles.OrderBy(entry => entry.LegacyId ?? 0))
        {
            // Ohne alten Schlüssel des Fahrzeugs steht in der Meldung 0.
            var vehicleKey = vehicle.LegacyId ?? 0;

            Guid? Find(int? legacyEmployeeId, Guid? current)
            {
                if (current is not null || legacyEmployeeId is not { } key)
                {
                    return null;
                }

                if (known.TryGetValue(key, out var member))
                {
                    return member.Id.Value;
                }

                // Im Altsystem stehen hier auch temporäre Ressourcen (Schlüssel ab 100000).
                report.VehicleDriversUnresolved++;
                unresolved.Add(vehicleKey);
                return null;
            }

            var driver = Find(vehicle.DriverEmployeeLegacyId, vehicle.DriverEmployeeId);
            var deputy = Find(vehicle.DeputyDriverEmployeeLegacyId, vehicle.DeputyDriverEmployeeId);
            if (driver is null && deputy is null)
            {
                continue;
            }

            // Das Fahrzeug trägt nur ein, wo es den alten Schlüssel noch führt und kein Mitarbeiter
            // eingetragen ist; die übrigen Angaben und die alten Schlüssel bleiben unberührt.
            var (driverLinked, deputyLinked) = vehicle.AdoptLegacyDrivers(driver, deputy);

            if (driverLinked)
            {
                report.VehicleDriversLinked++;
            }

            if (deputyLinked)
            {
                report.VehicleDeputyDriversLinked++;
            }
        }

        AddCollected(
            report, unresolved.Distinct().Order().ToList(), "intVehicleID",
            "Fahrzeuge verweisen als Fahrer oder stellvertretender Fahrer auf einen Mitarbeiter, den es unter den übernommenen nicht gibt " +
            "(andere Firma, nicht im Export oder temporäre Ressource); ohne Zuordnung belassen");
    }

    private static async Task ImportLeavesAsync(
        EmployeeDbContext context,
        IReadOnlyList<LegacyEmployeeLeaveRow> rows,
        Dictionary<int, StaffMemberId> memberIds,
        Guid tenantId,
        bool dryRun,
        int batchSize,
        DateTimeOffset? cutoff,
        EmployeeImportReport report,
        CancellationToken cancellationToken)
    {
        var leaveSet = context.Set<StaffLeave>();

        var knownLeaveIds = (await leaveSet
                .IgnoreQueryFilters()
                .Where(leave => leave.TenantId == tenantId && leave.LegacyId != null)
                .Select(leave => leave.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var adjustedTimes = new List<int>();
        var withoutDate = new List<int>();
        var pending = 0;

        foreach (var row in rows.OrderBy(entry => entry.Id))
        {
            if (knownLeaveIds.Contains(row.Id))
            {
                report.LeavesSkipped++;
                continue;
            }

            if (!memberIds.TryGetValue(row.EmployeeId, out var memberId))
            {
                report.LeavesWithoutEmployee++;
                continue;
            }

            if (ToDate(row.Date) is not { } date)
            {
                report.LeavesFailed++;
                withoutDate.Add(row.Id);
                continue;
            }

            var (timeFrom, timeTo, adjusted) = ToTimes(row.TimeFrom, row.TimeTo);
            if (adjusted)
            {
                adjustedTimes.Add(row.Id);
            }

            StaffLeave leave;
            try
            {
                leave = StaffLeave.Create(StaffLeaveId.New(), memberId, date, timeFrom, timeTo, row.Id, row.LeaveReason);
            }
            catch (DomainException exception)
            {
                report.LeavesFailed++;
                report.Issues.Add($"Absenz {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            leave.SetTenant(tenantId);
            leave.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                leave.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                leave.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.LeavesAsDeleted++;
            }

            report.Leaves++;
            if (row.LeaveReason is not null)
            {
                report.LeaveReasons++;
            }

            if (dryRun)
            {
                continue;
            }

            await leaveSet.AddAsync(leave, cancellationToken);
            pending++;
            if (pending >= batchSize)
            {
                await context.SaveChangesAsync(cancellationToken);
                context.ChangeTracker.Clear();
                pending = 0;
            }
        }

        if (!dryRun && pending > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
            context.ChangeTracker.Clear();
        }

        // Grund der Absenz bei den Absenzen nachtragen, die schon vor diesem Lauf übernommen waren.
        await BackfillLeaveReasonsAsync(
            context,
            rows.Where(row => row.LeaveReason is not null && knownLeaveIds.Contains(row.Id)).ToList(),
            tenantId,
            dryRun,
            batchSize,
            cutoff,
            report,
            cancellationToken);

        AddCollected(
            report, withoutDate, "intEmpLeaveID",
            "Absenzen haben keinen Tag (dtmLeaveDate leer); nicht übernommen");
        AddCollected(
            report, adjustedTimes, "intEmpLeaveID",
            "Absenzen haben Zeiten, die keinen Abschnitt des Tages ergeben (Ende nicht nach dem Beginn); " +
            "ein Ende um Mitternacht wurde zu 23:59, alle übrigen gelten den ganzen Tag");

        if (report.LeavesWithoutEmployee > 0)
        {
            report.Issues.Add(
                $"{report.LeavesWithoutEmployee} Absenzen gehören zu einem Mitarbeiter, der nicht übernommen wurde (andere Firma oder nicht im Export); nicht übernommen.");
        }
    }

    /// <summary>
    /// Trägt den Grund der Absenz bei bereits übernommenen Absenzen nach: je Grund und in Stapeln mit
    /// einer Anweisung an die Datenbank, ohne die Zeilen zu laden und ohne ihre Audit-Felder zu
    /// ändern. Die Anweisung selbst lässt jede Zeile aus, die schon einen Grund führt oder nach dem
    /// Export geändert wurde; ein zweiter Lauf ändert deshalb nichts mehr. Im Probelauf wird nur gezählt.
    /// </summary>
    private static async Task BackfillLeaveReasonsAsync(
        EmployeeDbContext context,
        IReadOnlyList<LegacyEmployeeLeaveRow> rows,
        Guid tenantId,
        bool dryRun,
        int batchSize,
        DateTimeOffset? cutoff,
        EmployeeImportReport report,
        CancellationToken cancellationToken)
    {
        foreach (var sameReason in rows.GroupBy(row => row.LeaveReason!.Value).OrderBy(entry => entry.Key))
        {
            int? leaveReason = sameReason.Key;

            foreach (var chunk in sameReason.Select(row => row.Id).Order().Chunk(batchSize))
            {
                var legacyIds = chunk.ToList();
                var open = context.Set<StaffLeave>()
                    .IgnoreQueryFilters()
                    .Where(leave => leave.TenantId == tenantId
                        && leave.LegacyId != null
                        && legacyIds.Contains(leave.LegacyId.Value)
                        && leave.LeaveReason == null);

                // Ohne Zeitstempel im Export gilt nur als unverändert, was nie geändert wurde.
                open = cutoff is { } limit
                    ? open.Where(leave => leave.ModifiedAt == null || leave.ModifiedAt <= limit)
                    : open.Where(leave => leave.ModifiedAt == null);

                var filled = dryRun
                    ? await open.CountAsync(cancellationToken)
                    : await open.ExecuteUpdateAsync(
                        setters => setters.SetProperty(leave => leave.LeaveReason, leaveReason),
                        cancellationToken);

                report.LeaveReasonsBackfilled += filled;
                report.LeaveReasonsUntouched += legacyIds.Count - filled;
            }
        }
    }

    /// <summary>
    /// Trägt einem bereits übernommenen Mitarbeiter die heiklen Angaben des Altsystems nach, wenn er
    /// noch keine führt und seit der Übernahme nicht geändert wurde. Der Bericht zählt nur.
    /// </summary>
    private static void BackfillSensitive(
        StaffMember existing,
        LegacyEmployeeRow row,
        Dictionary<int, LegacyEmployeePersonRow> persons,
        DateTimeOffset? cutoff,
        EmployeeImportReport report)
    {
        var person = row.PersonId is { } personId && persons.TryGetValue(personId, out var found) ? found : null;
        var legacy = SensitiveOf(row, person);
        if (legacy == NoSensitive)
        {
            return;
        }

        if (existing.ModifiedAt is { } modifiedAt && (cutoff is not { } limit || modifiedAt > limit))
        {
            // Im neuen System geändert.
            report.SensitiveEmployeesUntouched++;
            return;
        }

        try
        {
            if (existing.AdoptLegacySensitive(legacy))
            {
                report.SensitiveEmployeesBackfilled++;
            }
            else
            {
                report.SensitiveEmployeesUntouched++;
            }
        }
        catch (DomainException)
        {
            // Die Meldung nennt den Mitarbeiter, nicht den Inhalt.
            report.EmployeesFailed++;
            report.Issues.Add($"Mitarbeiter {row.Id}: Eine heikle Angabe des Altsystems ist ungültig; nichts nachgetragen.");
        }
    }

    /// <summary>Die heiklen Angaben eines Mitarbeiters aus <c>tblEmployee</c> und <c>tblEmployeeAddress</c>.</summary>
    private static StaffSensitiveData SensitiveOf(LegacyEmployeeRow row, LegacyEmployeePersonRow? person) => new()
    {
        HasGoodConductCertificate = row.HasGoodConductCertificate,
        SalaryType = person?.SalaryType,
        HolidayBalance = person?.HolidayBalance,
    };

    /// <summary>
    /// Jüngster Zeitstempel des Exports (Anlage oder Änderung eines Mitarbeiters oder einer Absenz).
    /// Was im neuen System später geändert wurde, gilt als dort geändert.
    /// </summary>
    private static DateTimeOffset? ExportCutoff(EmployeeImportSource source)
    {
        DateTime? latest = null;
        foreach (var stamp in source.Employees.Select(row => row.Stamp).Concat(source.Leaves.Select(row => row.Stamp)))
        {
            foreach (var value in new[] { stamp.CreatedAt, stamp.UpdatedAt })
            {
                if (value is { } moment && (latest is null || moment > latest))
                {
                    latest = moment;
                }
            }
        }

        return latest is null ? null : ToOffset(latest);
    }

    /// <summary>
    /// Sprache aus dem Code in <c>xst_Language</c> («de-DE» → «de»); leer, wenn keine oder keine der
    /// vier Sprachen erfasst ist.
    /// </summary>
    private static string MapLanguage(LegacyEmployeePersonRow? person)
    {
        var code = (person?.LanguageCode ?? string.Empty).Trim();
        if (code.Length < 2)
        {
            return string.Empty;
        }

        var prefix = code[..2];
        return StaffMember.Languages.FirstOrDefault(language => string.Equals(language, prefix, StringComparison.OrdinalIgnoreCase))
            ?? string.Empty;
    }

    private static void EnsureUnique(IEnumerable<int> ids, string column)
    {
        var duplicates = ids.GroupBy(id => id).Where(group => group.Count() > 1).Select(group => group.Key).Take(MaxListedIds).ToList();
        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"Der Export enthält {column} mehrfach: {string.Join(", ", duplicates)}.");
        }
    }

    private static void AddCollected(EmployeeImportReport report, IReadOnlyList<int> ids, string column, string text)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var listed = string.Join(", ", ids.Take(MaxListedIds));
        var more = ids.Count > MaxListedIds ? $" und {ids.Count - MaxListedIds} weitere" : string.Empty;
        report.Issues.Add($"{ids.Count} {text} ({column}: {listed}{more}).");
    }

    /// <summary>Datum ohne Uhrzeit; leer und alles vor 1901 gilt als «kein Datum».</summary>
    private static DateOnly? ToDate(DateTime? value) =>
        value is { } date && date >= EmptyDateLimit ? DateOnly.FromDateTime(date) : null;

    /// <summary>
    /// Beginn und Ende einer Absenz aus den Zeitanteilen. Beide leer oder beide 00:00 heisst
    /// «ganzer Tag». Liegt das Ende nicht nach dem Beginn, wird ein Ende um Mitternacht zu 23:59;
    /// sonst gilt der ganze Tag.
    /// </summary>
    private static (TimeOnly? From, TimeOnly? To, bool Adjusted) ToTimes(DateTime? timeFrom, DateTime? timeTo)
    {
        var start = TimeOnly.FromDateTime(timeFrom ?? default);
        var end = TimeOnly.FromDateTime(timeTo ?? default);

        if (start == TimeOnly.MinValue && end == TimeOnly.MinValue)
        {
            return (null, null, false);
        }

        if (start < end)
        {
            return (start, end, false);
        }

        return end == TimeOnly.MinValue
            ? (start, new TimeOnly(23, 59), true)
            : (null, null, true);
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
