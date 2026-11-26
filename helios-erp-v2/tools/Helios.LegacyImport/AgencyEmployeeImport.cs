using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Eine Zeile aus <c>tblTempResource</c> mit <c>intResourceType = 1</c>, wie sie
/// <c>exports/agency-employees.tblTempResourceEmployee.sql</c> liefert.
/// </summary>
/// <param name="AgencyId"><c>intTempResourceGroupID</c>: Agentur der Maske «Agentur Kontakt».</param>
/// <param name="Number"><c>intTempResourceNo</c>: Mitarbeiter-Nummer.</param>
/// <param name="Remarks"><c>strRemarks</c>: Bemerkung, im Altsystem RTF.</param>
/// <param name="IsActive"><c>IsActive</c>; <c>null</c>, wenn die Spalte leer ist.</param>
public sealed record LegacyAgencyEmployeeRow(
    int Id,
    int? AgencyId,
    int? Number,
    int? ResourceType,
    int? FunctionId,
    string? AgencyName,
    string? Name,
    string? Street,
    int? CountryId,
    string? PostalCode,
    string? City,
    string? PhonePrivate,
    string? PhoneBusiness,
    string? Remarks,
    int? LicenseType,
    int? IsActive,
    bool IsInternal,
    int? DepartmentId,
    int? CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyAgencyEmployeeRow> ReadFile(string path) => LegacyAgencyEmployeeFiles.Read(path, Parse);

    private static LegacyAgencyEmployeeRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTempResourceID"),
            LegacyJson.ReadInt(row, "intTempResourceGroupID"),
            LegacyJson.ReadInt(row, "intTempResourceNo"),
            LegacyJson.ReadInt(row, "intResourceType"),
            LegacyJson.ReadInt(row, "intFunctionID"),
            LegacyJson.ReadText(row, "strAgencyName"),
            LegacyJson.ReadText(row, "strName"),
            LegacyJson.ReadText(row, "strAddress1"),
            LegacyJson.ReadInt(row, "intCountryID"),
            LegacyJson.ReadText(row, "strZip"),
            LegacyJson.ReadText(row, "strCity"),
            LegacyJson.ReadText(row, "strPhone1"),
            LegacyJson.ReadText(row, "strPhone2"),
            LegacyJson.ReadText(row, "strRemarks"),
            LegacyJson.ReadInt(row, "intLicenseType"),
            LegacyJson.ReadInt(row, "IsActive"),
            LegacyJson.ReadFlag(row, "IsIntern"),
            LegacyJson.ReadInt(row, "intCompDepID"),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>
/// Eine Zeile aus <c>tblTempResourceDetail</c>, wie sie
/// <c>exports/agency-employees.tblTempResourceEmployeeDetail.sql</c> liefert.
/// </summary>
/// <param name="FunctionId"><c>intFunctionID</c>; die Maske setzt es nicht, es wird nur ausgewertet.</param>
public sealed record LegacyAgencyEmployeePeriodRow(
    int Id,
    int EmployeeId,
    int? FunctionId,
    DateTime? DateFrom,
    DateTime? DateTo,
    bool IsDeleted)
{
    public static IReadOnlyList<LegacyAgencyEmployeePeriodRow> ReadFile(string path) => LegacyAgencyEmployeeFiles.Read(path, Parse);

    private static LegacyAgencyEmployeePeriodRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTempResourceDID"),
            LegacyJson.ReadRequiredInt(row, "intTempResourceID"),
            LegacyJson.ReadInt(row, "intFunctionID"),
            LegacyJson.ReadDateTime(row, "dtmDateFrom"),
            LegacyJson.ReadDateTime(row, "dtmDateTo"),
            LegacyJson.ReadIsDeleted(row));
}

internal static class LegacyAgencyEmployeeFiles
{
    public static IReadOnlyList<T> Read<T>(string path, Func<JsonElement, T> parse)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"'{path}' enthält keine Liste von Zeilen.");
        }

        try
        {
            return document.RootElement.EnumerateArray().Select(parse).ToList();
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"'{path}' ist nicht lesbar: {exception.Message}", exception);
        }
    }
}

/// <summary>Ergebnis eines Übernahmelaufs der Agenturmitarbeiter. Zeilen werden nur mit ihrem alten Schlüssel genannt.</summary>
public sealed class AgencyEmployeeImportReport
{
    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Zeilen übernommen werden; <c>null</c>, wenn der Export nur eine Firma enthält.</summary>
    public int? LegacyCompanyId { get; set; }

    // ---- tblTempResource (intResourceType = 1) ----
    public int EmployeeRows { get; set; }

    public int Employees { get; set; }

    public int EmployeesAsDeleted { get; set; }

    public int EmployeesInactive { get; set; }

    public int EmployeesSkipped { get; set; }

    public int EmployeesOtherCompany { get; set; }

    public int EmployeesNotEmployee { get; set; }

    public int EmployeesFailed { get; set; }

    // ---- tblTempResourceDetail ----
    public int PeriodRows { get; set; }

    public int Periods { get; set; }

    public int PeriodsSkipped { get; set; }

    public int PeriodsDeleted { get; set; }

    public int PeriodsWithoutEffect { get; set; }

    public int PeriodsFailed { get; set; }

    public int Failed => EmployeesFailed + PeriodsFailed;

    /// <summary>Agenturmitarbeiter, deren Bemerkung aus RTF in reinen Text gewandelt wurde (<c>intTempResourceID</c>).</summary>
    public List<int> RtfLegacyIds { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"tblTempResource (Mitarbeiter): {EmployeeRows} Quellzeilen, {Employees} übernommen (davon {EmployeesAsDeleted} als gelöscht, " +
        $"{EmployeesInactive} nicht aktiv, {RtfLegacyIds.Count} mit Bemerkung aus RTF), {EmployeesSkipped} übersprungen (bereits vorhanden), " +
        $"{EmployeesOtherCompany} übersprungen (andere Firma), {EmployeesNotEmployee} übersprungen (kein Mitarbeiter), {EmployeesFailed} fehlgeschlagen; " +
        $"tblTempResourceDetail: {PeriodRows} Quellzeilen, {Periods} übernommen, {PeriodsSkipped} übersprungen (bereits vorhanden oder ohne Mitarbeiter), " +
        $"{PeriodsDeleted} gelöschte weggelassen, {PeriodsWithoutEffect} ohne Wirkung weggelassen, {PeriodsFailed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt die Agenturmitarbeiter aus <c>tblTempResource</c> (<c>intResourceType = 1</c>) und ihre
/// Zeiträume aus <c>tblTempResourceDetail</c> (Befehl <c>agency-employees</c>, Maske «Agenturmitarbeiter»).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Gelesen werden <c>&lt;Export-Ordner&gt;/tblTempResourceEmployee.json</c> und
/// <c>&lt;Export-Ordner&gt;/tblTempResourceEmployeeDetail.json</c>, nie eine Datenbank. Die Namen
/// weichen vom Tabellennamen ab, weil die Agenturfahrzeuge aus denselben Tabellen in eigene Dateien
/// exportiert werden.
/// </item>
/// <item>
/// Vorher zu übernehmen: Bereiche (<c>departments</c>), Länder (<c>countries</c>), Funktionen
/// (<c>resource-functions</c>) und Agenturen (<c>agencies</c>).
/// </item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt am Schlüssel des Altsystems) werden übersprungen.</item>
/// <item>
/// Enthält der Export mehrere Firmen, gilt die Firma des Altsystems, mit der die Firma des
/// Mandanten verknüpft ist (<c>Company.LegacyId</c>), sonst Firma 1.
/// </item>
/// <item>
/// Bereich (<c>intCompDepID</c>): Fehlt der Bereich im neuen System, wird die Zeile nicht
/// übernommen. 0 oder leer wird ohne Bereich übernommen und gemeldet.
/// </item>
/// <item>
/// Agentur, Fähigkeit und Land: 0 heisst «keine». Ein unbekannter Verweis wird gemeldet und bleibt
/// leer; der freie Text zur Agentur (<c>strAgencyName</c>) bleibt in jedem Fall erhalten.
/// </item>
/// <item>
/// Mitarbeiter-Nummer (<c>intTempResourceNo</c>): wird übernommen. Fehlt sie, gilt die Nummer, die
/// das Altsystem gebildet hätte (8000000 + Schlüssel). Ist die Nummer im neuen System schon
/// vergeben – an einen Agenturmitarbeiter oder an ein Agenturfahrzeug, mit denen sie eine
/// Nummernfolge teilen –, wird die Zeile nicht übernommen.
/// </item>
/// <item>Bemerkung (<c>strRemarks</c>): RTF wird zu reinem Text; der Bericht nennt die Zeilen.</item>
/// <item>Aktiv: eine leere Spalte gilt als nicht aktiv, wie das Altsystem sie liest (<c>ISNULL(IsActive, 0)</c>).</item>
/// <item>Gelöschte Mitarbeiter (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen, gelöschte Zeiträume nicht.</item>
/// <item>
/// Zeiträume: nur der Tag zählt. Ein Zeitraum ohne «Bis» oder mit «Bis» vor «Von» hat im Altsystem
/// keine Wirkung und wird weggelassen; ein Zeitraum ohne «Von» beginnt wie im Altsystem am 01.01.1900.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class AgencyEmployeeImport
{
    public const string Command = "agency-employees";

    /// <summary>Dateien im Export-Ordner, die die Export-Scripts liefern.</summary>
    public const string EmployeeFileName = "tblTempResourceEmployee.json";
    public const string PeriodFileName = "tblTempResourceEmployeeDetail.json";

    /// <summary><c>tblTempResource.intResourceType</c> eines Agenturmitarbeiters.</summary>
    private const int EmployeeResourceType = 1;

    private const int UserNameMaxLength = 100;

    /// <summary>Spalten, mit denen der Bericht die Zeilen nennt.</summary>
    private const string EmployeeKey = "intTempResourceID";
    private const string PeriodKey = "intTempResourceDID";

    /// <summary>Was das Altsystem für ein leeres Datum liest (<c>ISNULL(dtm, '')</c>).</summary>
    private static readonly DateOnly EmptyDate = new(1900, 1, 1);

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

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

        AgencyEmployeeImportReport report;
        try
        {
            if (tenantId == Guid.Empty)
            {
                throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
            }

            var employeeFile = Path.Combine(exportDirectory, EmployeeFileName);
            var periodFile = Path.Combine(exportDirectory, PeriodFileName);
            foreach (var file in new[] { employeeFile, periodFile })
            {
                if (!File.Exists(file))
                {
                    throw new InvalidDataException($"Die Datei '{file}' fehlt.");
                }
            }

            IReadOnlyList<LegacyAgencyEmployeeRow> employees;
            IReadOnlyList<LegacyAgencyEmployeePeriodRow> periods;
            try
            {
                employees = LegacyAgencyEmployeeRow.ReadFile(employeeFile);
                periods = LegacyAgencyEmployeePeriodRow.ReadFile(periodFile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Eine Export-Datei ist kein gültiges JSON: {exception.Message}", exception);
            }

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();

            // Die Firma wird nur gebraucht, wenn der Export mehrere enthält.
            int? legacyCompanyId = null;
            if (employees.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
            {
                legacyCompanyId = await ResourceFunctionImport.FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            }

            var departments = await LegacyDepartments.LoadAsync(systemAdmin, tenantId, cancellationToken);
            var countries = (await CountryImport.LoadIdMapAsync(
                    services.GetRequiredService<AddressDbContext>(), tenantId, cancellationToken))
                .ToDictionary(pair => pair.Key, pair => pair.Value.Value);

            var context = services.GetRequiredService<EmployeeDbContext>();
            report = await ImportAsync(
                context, employees, periods, departments, countries, tenantId, legacyCompanyId, dryRun, cancellationToken);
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

    /// <summary>Übernimmt die Zeilen in den Kontext und speichert, ausser im Probelauf.</summary>
    /// <param name="departments">Bereiche des neuen Systems: alter Schlüssel (<c>intCompDepID</c>) → neue Id.</param>
    /// <param name="countries">Länder des neuen Systems: alter Schlüssel (<c>intCountryID</c>) → neue Id.</param>
    /// <param name="legacyCompanyId">
    /// Nur Zeilen dieser Firma des Altsystems übernehmen; <c>null</c> übernimmt alle (der Export
    /// enthält dann nur eine Firma).
    /// </param>
    public static async Task<AgencyEmployeeImportReport> ImportAsync(
        EmployeeDbContext context,
        IReadOnlyList<LegacyAgencyEmployeeRow> employeeRows,
        IReadOnlyList<LegacyAgencyEmployeePeriodRow> periodRows,
        IReadOnlyDictionary<int, Guid> departments,
        IReadOnlyDictionary<int, Guid> countries,
        Guid tenantId,
        int? legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(employeeRows);
        ArgumentNullException.ThrowIfNull(periodRows);
        ArgumentNullException.ThrowIfNull(departments);
        ArgumentNullException.ThrowIfNull(countries);

        if (legacyCompanyId is null && employeeRows.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
        {
            throw new InvalidDataException(
                "Der Export enthält Agenturmitarbeiter mehrerer Firmen des Altsystems; die zu übernehmende Firma ist nicht angegeben.");
        }

        EnsureUnique(employeeRows.Select(row => row.Id), "intTempResourceID");
        EnsureUnique(periodRows.Select(row => row.Id), "intTempResourceDID");

        var report = new AgencyEmployeeImportReport
        {
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            EmployeeRows = employeeRows.Count,
            PeriodRows = periodRows.Count,
        };

        var employeeSet = context.Set<AgencyEmployee>();

        // Agenturen und Funktionen des Mandanten (auch gelöschte): alter Schlüssel -> neue Id.
        var agencies = (await context.Set<Agency>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(agency => agency.TenantId == tenantId && agency.LegacyId != null)
                .Select(agency => new { LegacyId = agency.LegacyId!.Value, agency.Id })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => entry.Id);

        var functions = (await context.Set<ResourceFunction>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(function => function.TenantId == tenantId && function.LegacyId != null)
                .Select(function => new { LegacyId = function.LegacyId!.Value, function.Id, function.Kind })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => (entry.Id, entry.Kind));

        // Bereits übernommene Agenturmitarbeiter (auch gelöschte): alter Schlüssel -> Mitarbeiter.
        var known = (await employeeSet
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(employee => employee.TenantId == tenantId && employee.LegacyId != null)
                .ToListAsync(cancellationToken))
            .ToDictionary(employee => employee.LegacyId!.Value);

        // Vergebene Mitarbeiter-Nummern des Mandanten, auch die gelöschter und neu erfasster Mitarbeiter.
        var usedNumbers = (await employeeSet
                .IgnoreQueryFilters()
                .Where(employee => employee.TenantId == tenantId && employee.EmployeeNumber > 0)
                .Select(employee => employee.EmployeeNumber)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Agenturmitarbeiter und Agenturfahrzeuge teilen eine Nummernfolge: Auch die Nummer eines
        // Agenturfahrzeugs (auch eines gelöschten) ist vergeben.
        usedNumbers.UnionWith(await context.Set<AgencyVehicle>()
            .IgnoreQueryFilters()
            .Where(vehicle => vehicle.TenantId == tenantId)
            .Select(vehicle => vehicle.Number)
            .ToListAsync(cancellationToken));

        // ---- Agenturmitarbeiter ---------------------------------------------------------------

        var created = new Dictionary<int, AgencyEmployee>();
        var withoutDepartment = new List<int>();
        var withoutName = new List<int>();
        var unknownAgency = new List<int>();
        var unknownFunction = new List<int>();
        var vehicleFunction = new List<int>();
        var unknownCountry = new List<int>();
        var inactiveByDefault = new List<int>();
        var numberDerived = new List<int>();

        foreach (var row in employeeRows.OrderBy(source => source.Id))
        {
            if (legacyCompanyId is not null && (row.CompanyId ?? 0) != legacyCompanyId)
            {
                report.EmployeesOtherCompany++;
                continue;
            }

            if (row.ResourceType is { } resourceType && resourceType != EmployeeResourceType)
            {
                // Der Export liefert nur Mitarbeiter; eine andere Zeile gehört zur Maske «Agenturfahrzeug».
                report.EmployeesNotEmployee++;
                continue;
            }

            if (known.ContainsKey(row.Id))
            {
                report.EmployeesSkipped++;
                continue;
            }

            Guid? departmentId = null;
            if (row.DepartmentId is { } legacyDepartmentId and not 0)
            {
                if (!departments.TryGetValue(legacyDepartmentId, out var mappedDepartment))
                {
                    report.EmployeesFailed++;
                    report.Issues.Add(
                        $"Agenturmitarbeiter {row.Id}: Den Bereich {legacyDepartmentId} (intCompDepID) gibt es im neuen System nicht " +
                        "(Befehl «departments» zuerst ausführen). Nicht übernommen.");
                    continue;
                }

                departmentId = mappedDepartment;
            }

            Guid? agencyId = null;
            var hasUnknownAgency = false;
            if (row.AgencyId is { } legacyAgencyId and not 0)
            {
                if (agencies.TryGetValue(legacyAgencyId, out var mappedAgency))
                {
                    agencyId = mappedAgency.Value;
                }
                else
                {
                    hasUnknownAgency = true;
                }
            }

            Guid? functionId = null;
            var hasUnknownFunction = false;
            var hasVehicleFunction = false;
            if (row.FunctionId is { } legacyFunctionId and not 0)
            {
                if (functions.TryGetValue(legacyFunctionId, out var mappedFunction))
                {
                    functionId = mappedFunction.Id.Value;
                    hasVehicleFunction = ResourceFunctionKinds.IsForVehicles(mappedFunction.Kind);
                }
                else
                {
                    hasUnknownFunction = true;
                }
            }

            Guid? countryId = null;
            var hasUnknownCountry = false;
            if (row.CountryId is { } legacyCountryId and not 0)
            {
                if (countries.TryGetValue(legacyCountryId, out var mappedCountry))
                {
                    countryId = mappedCountry;
                }
                else
                {
                    hasUnknownCountry = true;
                }
            }

            // Ohne Nummer gilt die, die das Altsystem beim Speichern gebildet hätte.
            var hasDerivedNumber = row.Number is null or <= 0;
            var number = hasDerivedNumber ? AgencyEmployee.NumberBase + row.Id : row.Number!.Value;
            if (usedNumbers.Contains(number))
            {
                report.EmployeesFailed++;
                report.Issues.Add(
                    $"Agenturmitarbeiter {row.Id}: Die Mitarbeiter-Nummer (intTempResourceNo) ist im neuen System bereits vergeben. Nicht übernommen.");
                continue;
            }

            var wasRtf = LegacyContractText.IsRtf(row.Remarks);
            var remarks = LegacyContractText.ToPlainText(row.Remarks);

            AgencyEmployee employee;
            try
            {
                employee = AgencyEmployee.Create(
                    AgencyEmployeeId.New(),
                    number,
                    new AgencyEmployeeDetails(
                        agencyId,
                        row.AgencyName,
                        row.Name,
                        row.Street,
                        row.PostalCode,
                        row.City,
                        countryId,
                        row.PhonePrivate,
                        row.PhoneBusiness,
                        remarks,
                        functionId,
                        row.LicenseType is > 0 ? row.LicenseType : null,
                        (row.IsActive ?? 0) != 0,
                        row.IsInternal,
                        departmentId),
                    legacyId: row.Id);
            }
            catch (DomainException exception)
            {
                report.EmployeesFailed++;
                report.Issues.Add($"Agenturmitarbeiter {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            employee.SetTenant(tenantId);
            employee.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                employee.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                employee.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.EmployeesAsDeleted++;
            }

            if (!employee.IsActive)
            {
                report.EmployeesInactive++;
            }

            if (wasRtf)
            {
                report.RtfLegacyIds.Add(row.Id);
            }

            AddIf(withoutDepartment, departmentId is null, row.Id);
            AddIf(withoutName, employee.Name.Length == 0, row.Id);
            AddIf(unknownAgency, hasUnknownAgency, row.Id);
            AddIf(unknownFunction, hasUnknownFunction, row.Id);
            AddIf(vehicleFunction, hasVehicleFunction, row.Id);
            AddIf(unknownCountry, hasUnknownCountry, row.Id);
            AddIf(inactiveByDefault, row.IsActive is null, row.Id);
            AddIf(numberDerived, hasDerivedNumber, row.Id);

            report.Employees++;
            usedNumbers.Add(number);
            created.Add(row.Id, employee);
            await employeeSet.AddAsync(employee, cancellationToken);
        }

        // ---- Zeiträume ------------------------------------------------------------------------

        // Die Zeiträume sind eigene Zeilen mit Mandant, wie beim Agenturfahrzeug.
        var periodSet = context.Set<AgencyEmployeePeriod>();

        // Bereits übernommene Zeiträume des Mandanten (auch gelöschte): alter Schlüssel.
        var knownPeriodIds = (await periodSet
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(period => period.TenantId == tenantId && period.LegacyId != null)
                .Select(period => period.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var withoutFrom = new List<int>();
        var withoutEffect = new List<int>();
        var withFunction = 0;

        foreach (var row in periodRows.OrderBy(source => source.Id))
        {
            if (row.IsDeleted)
            {
                report.PeriodsDeleted++;
                continue;
            }

            if (knownPeriodIds.Contains(row.Id))
            {
                report.PeriodsSkipped++;
                continue;
            }

            if (!created.TryGetValue(row.EmployeeId, out var employee) && !known.TryGetValue(row.EmployeeId, out employee))
            {
                // Der Mitarbeiter gehört zu einer anderen Firma, ist nicht übernommen worden oder fehlt.
                report.PeriodsSkipped++;
                continue;
            }

            var dateFrom = ToDate(row.DateFrom);
            var dateTo = ToDate(row.DateTo);

            // Das Altsystem bietet den Mitarbeiter an einem Tag an, wenn weder «Bis» vor dem Tag noch
            // «Von» nach dem Tag liegt; ein leeres Datum liest es als 01.01.1900. Ohne «Bis» und mit
            // «Bis» vor «Von» trifft das auf keinen Tag zu.
            if (dateTo is null || (dateFrom is { } start && dateTo.Value < start))
            {
                report.PeriodsWithoutEffect++;
                withoutEffect.Add(row.Id);
                continue;
            }

            // Überschneidungen mit anderen Zeiträumen desselben Mitarbeiters werden übernommen, wie
            // das Altsystem sie führte; die Maske lässt sie weiter ändern und löschen.
            AgencyEmployeePeriod period;
            try
            {
                period = AgencyEmployeePeriod.Create(
                    AgencyEmployeePeriodId.New(), employee.Id, dateFrom ?? EmptyDate, dateTo.Value, legacyId: row.Id);
            }
            catch (DomainException exception)
            {
                report.PeriodsFailed++;
                report.Issues.Add($"Zeitraum {row.Id} (Agenturmitarbeiter {row.EmployeeId}): {exception.Message} Nicht übernommen.");
                continue;
            }

            // Der Export der Zeiträume trägt keine Änderungsangaben; es gelten die des Mitarbeiters.
            period.SetTenant(tenantId);
            period.SetCreated(employee.CreatedAt, employee.CreatedBy);
            await periodSet.AddAsync(period, cancellationToken);

            AddIf(withoutFrom, dateFrom is null, row.Id);
            if (row.FunctionId is not null and not 0)
            {
                withFunction++;
            }

            knownPeriodIds.Add(row.Id);
            report.Periods++;
        }

        AddIssue(
            report,
            report.RtfLegacyIds,
            EmployeeKey,
            "Agenturmitarbeiter tragen eine formatierte Bemerkung (RTF); sie wurde als reiner Text übernommen, die Formatierung ist verloren");
        AddIssue(
            report,
            withoutDepartment,
            EmployeeKey,
            "Agenturmitarbeiter haben im Altsystem keinen Bereich (intCompDepID leer oder 0); sie wurden ohne Bereich übernommen und lassen sich erst mit einem Bereich speichern");
        AddIssue(report, withoutName, EmployeeKey, "Agenturmitarbeiter haben im Altsystem keinen Namen; sie wurden ohne Namen übernommen");
        AddIssue(
            report,
            unknownAgency,
            EmployeeKey,
            "Agenturmitarbeiter verweisen auf eine Agentur, die es im neuen System nicht gibt (Befehl «agencies» zuerst ausführen); sie wurden ohne Agentur übernommen");
        AddIssue(
            report,
            unknownFunction,
            EmployeeKey,
            "Agenturmitarbeiter verweisen auf eine Funktion, die es im neuen System nicht gibt (Befehl «resource-functions» zuerst ausführen); sie wurden ohne Fähigkeit übernommen");
        AddIssue(
            report,
            vehicleFunction,
            EmployeeKey,
            "Agenturmitarbeiter tragen als Fähigkeit einen Fahrzeugtyp; der Verweis wurde übernommen, in der Maske lässt er sich nur durch eine Funktion für Mitarbeiter ersetzen");
        AddIssue(
            report,
            unknownCountry,
            EmployeeKey,
            "Agenturmitarbeiter verweisen auf ein Land, das es im neuen System nicht gibt (Befehl «countries» zuerst ausführen); sie wurden ohne Land übernommen");
        AddIssue(
            report,
            inactiveByDefault,
            EmployeeKey,
            "Agenturmitarbeiter haben im Altsystem kein Kennzeichen «Aktiv» (Spalte leer); sie wurden als nicht aktiv übernommen");
        AddIssue(
            report,
            numberDerived,
            EmployeeKey,
            "Agenturmitarbeiter haben im Altsystem keine Mitarbeiter-Nummer; sie erhielten die Nummer 8000000 + Schlüssel");
        AddIssue(
            report,
            withoutEffect,
            PeriodKey,
            "Zeiträume haben kein «Datum (Bis)» oder es liegt vor «Datum (Von)»; sie hatten im Altsystem keine Wirkung und wurden weggelassen");
        AddIssue(
            report,
            withoutFrom,
            PeriodKey,
            "Zeiträume haben kein «Datum (Von)»; sie beginnen wie im Altsystem am 01.01.1900");

        if (withFunction > 0)
        {
            report.Issues.Add(
                $"{withFunction} übernommene Zeiträume tragen im Altsystem eine eigene Funktion (tblTempResourceDetail.intFunctionID); " +
                "die Maske setzt sie nicht, sie wurde nicht übernommen.");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    private static void EnsureUnique(IEnumerable<int> ids, string column)
    {
        var duplicates = ids.GroupBy(id => id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"Der Export enthält {column} mehrfach: {string.Join(", ", duplicates)}.");
        }
    }

    private static void AddIf(List<int> legacyIds, bool condition, int legacyId)
    {
        if (condition)
        {
            legacyIds.Add(legacyId);
        }
    }

    private static void AddIssue(AgencyEmployeeImportReport report, List<int> legacyIds, string column, string text)
    {
        if (legacyIds.Count > 0)
        {
            report.Issues.Add($"{legacyIds.Count} {text} ({column}: {string.Join(", ", legacyIds)}).");
        }
    }

    /// <summary>Nur der Tag zählt. Der 01.01.1900 und alles davor gilt als leer.</summary>
    private static DateOnly? ToDate(DateTime? value)
    {
        if (value is not { } moment)
        {
            return null;
        }

        var date = DateOnly.FromDateTime(moment);
        return date <= EmptyDate ? null : date;
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
