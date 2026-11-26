using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblTempResource</c>, wie sie <c>exports/agency-vehicles.tblTempResourceVehicle.sql</c> liefert.</summary>
/// <param name="AgencyId"><c>intTempResourceGroupID</c>: Agentur; 0 oder leer ohne.</param>
/// <param name="Number"><c>intTempResourceNo</c>: vom Altsystem vergebene Nummer.</param>
/// <param name="ResourceType"><c>intResourceType</c>: 2 für Fahrzeuge.</param>
/// <param name="IsActive"><c>IsActive</c>; <c>null</c>, wenn die Spalte leer ist.</param>
/// <param name="HasContactData">Die Zeile trägt Anschrift, Telefon oder Bemerkungen, die nicht übernommen werden.</param>
public sealed record LegacyAgencyVehicleRow(
    int Id,
    int? AgencyId,
    int? Number,
    int? ResourceType,
    int? FunctionId,
    string? AgencyName,
    string? Name,
    int? LicenseType,
    int? IsActive,
    bool IsInternal,
    int? DepartmentId,
    int? CompanyId,
    bool HasContactData,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyAgencyVehicleRow> ReadFile(string path) => LegacyAgencyVehicleFiles.Read(path, Parse);

    private static LegacyAgencyVehicleRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTempResourceID"),
            LegacyJson.ReadInt(row, "intTempResourceGroupID"),
            LegacyJson.ReadInt(row, "intTempResourceNo"),
            LegacyJson.ReadInt(row, "intResourceType"),
            LegacyJson.ReadInt(row, "intFunctionID"),
            LegacyJson.ReadText(row, "strAgencyName"),
            LegacyJson.ReadText(row, "strName"),
            LegacyJson.ReadInt(row, "intLicenseType"),
            LegacyJson.ReadInt(row, "IsActive"),
            LegacyJson.ReadFlag(row, "IsIntern"),
            LegacyJson.ReadInt(row, "intCompDepID"),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadFlag(row, "HasContactData"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>Eine Zeile aus <c>tblTempResourceDetail</c>, wie sie <c>exports/agency-vehicles.tblTempResourceDetailVehicle.sql</c> liefert.</summary>
/// <param name="VehicleId"><c>intTempResourceID</c>: das Agenturfahrzeug.</param>
/// <param name="FunctionId"><c>intFunctionID</c> der Detailzeile; wird nicht übernommen, nur verglichen.</param>
public sealed record LegacyAgencyVehiclePeriodRow(
    int Id,
    int VehicleId,
    int? FunctionId,
    DateTime? DateFrom,
    DateTime? DateTo,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyAgencyVehiclePeriodRow> ReadFile(string path) => LegacyAgencyVehicleFiles.Read(path, Parse);

    private static LegacyAgencyVehiclePeriodRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTempResourceDID"),
            LegacyJson.ReadRequiredInt(row, "intTempResourceID"),
            LegacyJson.ReadInt(row, "intFunctionID"),
            LegacyJson.ReadDateTime(row, "dtmDateFrom"),
            LegacyJson.ReadDateTime(row, "dtmDateTo"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

internal static class LegacyAgencyVehicleFiles
{
    /// <summary>Liest eine exportierte Datei: eine Liste flacher Objekte.</summary>
    public static IReadOnlyList<TRow> Read<TRow>(string path, Func<JsonElement, TRow> parse)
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

/// <summary>Ergebnis eines Übernahmelaufs der Agenturfahrzeuge. Zeilen werden nur mit ihrem alten Schlüssel genannt.</summary>
public sealed class AgencyVehicleImportReport
{
    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Fahrzeuge übernommen werden; <c>null</c>, wenn der Export nur eine Firma enthält.</summary>
    public int? LegacyCompanyId { get; set; }

    public int VehicleRows { get; set; }

    public int VehiclesImported { get; set; }

    public int VehiclesImportedAsDeleted { get; set; }

    public int VehiclesImportedInactive { get; set; }

    public int VehiclesSkipped { get; set; }

    public int VehiclesOtherCompany { get; set; }

    /// <summary>Zeilen, die kein Fahrzeug sind (<c>intResourceType</c> ungleich 2); der Export sollte keine enthalten.</summary>
    public int VehiclesNotAVehicle { get; set; }

    public int PeriodRows { get; set; }

    public int PeriodsImported { get; set; }

    public int PeriodsImportedAsDeleted { get; set; }

    public int PeriodsSkipped { get; set; }

    /// <summary>Zeiträume von Fahrzeugen des Exports, die nicht übernommen wurden (andere Firma, kein Fahrzeug oder fehlgeschlagen).</summary>
    public int PeriodsOfSkippedVehicles { get; set; }

    /// <summary>Zeiträume ohne Beginn oder Ende oder mit dem Ende vor dem Beginn; sie decken keinen Tag und werden nicht übernommen.</summary>
    public List<int> PeriodsWithoutValidRange { get; } = [];

    public int Failed { get; set; }

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"tblTempResource (Fahrzeuge): {VehicleRows} Quellzeilen, {VehiclesImported} übernommen (davon {VehiclesImportedAsDeleted} als gelöscht, " +
        $"{VehiclesImportedInactive} nicht aktiv), {VehiclesSkipped} übersprungen (bereits vorhanden), " +
        $"{VehiclesOtherCompany} übersprungen (andere Firma), {VehiclesNotAVehicle} übersprungen (kein Fahrzeug); " +
        $"tblTempResourceDetail: {PeriodRows} Quellzeilen, {PeriodsImported} übernommen (davon {PeriodsImportedAsDeleted} als gelöscht), " +
        $"{PeriodsSkipped} übersprungen (bereits vorhanden), {PeriodsOfSkippedVehicles} übersprungen (Fahrzeug nicht übernommen), " +
        $"{PeriodsWithoutValidRange.Count} ohne gültigen Zeitraum; {Failed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt die Agenturfahrzeuge aus <c>tblTempResource</c> (<c>intResourceType = 2</c>) und ihre
/// Zeiträume aus <c>tblTempResourceDetail</c> (Befehl <c>agency-vehicles</c>, Maske «Agenturfahrzeug»).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Gelesen werden <c>&lt;Export-Ordner&gt;/tblTempResourceVehicle.json</c> und
/// <c>&lt;Export-Ordner&gt;/tblTempResourceDetailVehicle.json</c>, nie eine Datenbank. Die Dateien tragen
/// einen eigenen Namen, weil die Agenturmitarbeiter aus denselben Tabellen in eigene Dateien exportiert werden.
/// </item>
/// <item>
/// Wiederholbar: bereits übernommene Fahrzeuge (erkannt an <c>intTempResourceID</c>) und Zeiträume
/// (<c>intTempResourceDID</c>) werden übersprungen; ein zweiter Lauf ergänzt fehlende Zeiträume.
/// </item>
/// <item>
/// Enthält der Export mehrere Firmen, gilt die Firma des Altsystems, mit der die Firma des
/// Mandanten verknüpft ist (<c>Company.LegacyId</c>, gesetzt vom Befehl <c>identity</c>), sonst Firma 1.
/// </item>
/// <item>
/// Vorher zu übernehmen: Bereiche (<c>departments</c>), Funktionen (<c>resource-functions</c>) und
/// Agenturen (<c>agencies</c>). Fehlt der Bereich im neuen System, wird das Fahrzeug nicht
/// übernommen; 0 oder leer wird ohne Bereich übernommen und gemeldet. Eine unbekannte Funktion
/// oder Agentur wird gemeldet und bleibt leer.
/// </item>
/// <item>
/// Nummer: <c>intTempResourceNo</c>; fehlt sie, wird sie wie im Altsystem aus dem Schlüssel
/// gebildet (8 000 000 + <c>intTempResourceID</c>).
/// </item>
/// <item>
/// Aktiv: Eine leere Spalte gilt als nicht aktiv, wie die Maske des Altsystems sie zeigt und die
/// Einsatzplanung sie behandelt (<c>IsActive = 1</c>).
/// </item>
/// <item>
/// Anschrift, Telefon und Bemerkungen der Tabelle zeigt die Maske «Agenturfahrzeug» nicht; sie
/// werden nicht übernommen. Der Bericht nennt die Fahrzeuge, die dort trotzdem etwas tragen.
/// </item>
/// <item>
/// Zeiträume: nur das Datum. Zeilen ohne Beginn oder Ende oder mit dem Ende vor dem Beginn decken
/// keinen Tag; sie werden nicht übernommen und genannt. Funktion und Bereich der Detailzeile
/// werden nicht übernommen (sie stehen am Fahrzeug).
/// </item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class AgencyVehicleImport
{
    public const string Command = "agency-vehicles";

    /// <summary>Dateien im Export-Ordner, die die Export-Scripts liefern.</summary>
    public const string VehicleFileName = "tblTempResourceVehicle.json";
    public const string PeriodFileName = "tblTempResourceDetailVehicle.json";

    /// <summary><c>intResourceType</c> eines Fahrzeugs in <c>tblTempResource</c>.</summary>
    public const int VehicleResourceType = 2;

    private const string VehicleKey = "intTempResourceID";
    private const string PeriodKey = "intTempResourceDID";
    private const int UserNameMaxLength = 100;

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

        AgencyVehicleImportReport report;
        try
        {
            if (tenantId == Guid.Empty)
            {
                throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
            }

            var vehicleRows = ReadRows(Path.Combine(exportDirectory, VehicleFileName), LegacyAgencyVehicleRow.ReadFile);
            var periodRows = ReadRows(Path.Combine(exportDirectory, PeriodFileName), LegacyAgencyVehiclePeriodRow.ReadFile);

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();

            // Die Firma wird nur gebraucht, wenn der Export mehrere enthält.
            int? legacyCompanyId = null;
            if (vehicleRows.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
            {
                legacyCompanyId = await ResourceFunctionImport.FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            }

            var departments = await LegacyDepartments.LoadAsync(systemAdmin, tenantId, cancellationToken);

            var context = services.GetRequiredService<EmployeeDbContext>();
            report = await ImportAsync(context, vehicleRows, periodRows, departments, tenantId, legacyCompanyId, dryRun, cancellationToken);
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
    /// <param name="legacyCompanyId">
    /// Nur Fahrzeuge dieser Firma des Altsystems übernehmen; <c>null</c> übernimmt alle (der Export
    /// enthält dann nur eine Firma).
    /// </param>
    public static async Task<AgencyVehicleImportReport> ImportAsync(
        EmployeeDbContext context,
        IReadOnlyList<LegacyAgencyVehicleRow> vehicleRows,
        IReadOnlyList<LegacyAgencyVehiclePeriodRow> periodRows,
        IReadOnlyDictionary<int, Guid> departments,
        Guid tenantId,
        int? legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(vehicleRows);
        ArgumentNullException.ThrowIfNull(periodRows);
        ArgumentNullException.ThrowIfNull(departments);

        if (legacyCompanyId is null && vehicleRows.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
        {
            throw new InvalidDataException(
                "Der Export enthält Agenturfahrzeuge mehrerer Firmen des Altsystems; die zu übernehmende Firma ist nicht angegeben.");
        }

        EnsureUnique(vehicleRows.Select(row => row.Id), VehicleKey);
        EnsureUnique(periodRows.Select(row => row.Id), PeriodKey);

        var report = new AgencyVehicleImportReport
        {
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            VehicleRows = vehicleRows.Count,
            PeriodRows = periodRows.Count,
        };

        var vehicleSet = context.Set<AgencyVehicle>();
        var periodSet = context.Set<AgencyVehiclePeriod>();

        // Funktionen des Mandanten (auch gelöschte): alter Schlüssel -> neue Id und Art.
        var functions = (await context.Set<ResourceFunction>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(function => function.TenantId == tenantId && function.LegacyId != null)
                .Select(function => new { LegacyId = function.LegacyId!.Value, function.Id, function.Kind })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => (entry.Id, entry.Kind));

        // Agenturen des Mandanten (auch gelöschte): alter Schlüssel -> neue Id und Bereich.
        var agencies = (await context.Set<Agency>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(agency => agency.TenantId == tenantId && agency.LegacyId != null)
                .Select(agency => new { LegacyId = agency.LegacyId!.Value, agency.Id, agency.DepartmentId })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => (entry.Id, entry.DepartmentId));

        // Bereits übernommene Fahrzeuge (auch gelöschte): alter Schlüssel -> neue Id.
        var vehicleIds = (await vehicleSet
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(vehicle => vehicle.TenantId == tenantId && vehicle.LegacyId != null)
                .Select(vehicle => new { LegacyId = vehicle.LegacyId!.Value, vehicle.Id })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => entry.Id);

        // Nummern der nicht gelöschten Fahrzeuge; sie sind eindeutig.
        var activeNumbers = (await vehicleSet
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(vehicle => vehicle.TenantId == tenantId && !vehicle.IsDeleted)
                .Select(vehicle => vehicle.Number)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Agenturfahrzeuge und Agenturmitarbeiter teilen eine Nummernfolge: Auch die Nummer eines
        // Agenturmitarbeiters (auch eines gelöschten) ist vergeben.
        activeNumbers.UnionWith(await context.Set<AgencyEmployee>()
            .IgnoreQueryFilters()
            .Where(employee => employee.TenantId == tenantId && employee.EmployeeNumber > 0)
            .Select(employee => employee.EmployeeNumber)
            .ToListAsync(cancellationToken));

        var importedPeriods = (await periodSet
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(period => period.TenantId == tenantId && period.LegacyId != null)
                .Select(period => period.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // ---- Fahrzeuge ----------------------------------------------------------------------

        // Funktion jedes Fahrzeugs des Exports (alter Schlüssel), auch der nicht übernommenen.
        var legacyFunctionOfVehicle = new Dictionary<int, int>();
        var withoutDepartment = new List<int>();
        var withoutName = new List<int>();
        var withoutAgency = new List<int>();
        var unknownAgency = new List<int>();
        var agencyOtherDepartment = new List<int>();
        var unknownFunction = new List<int>();
        var notVehicleType = new List<int>();
        var inactiveByDefault = new List<int>();
        var numberFromKey = new List<int>();
        var withContactData = new List<int>();

        foreach (var row in vehicleRows.OrderBy(source => source.Id))
        {
            legacyFunctionOfVehicle[row.Id] = row.FunctionId ?? 0;

            if (legacyCompanyId is not null && (row.CompanyId ?? 0) != legacyCompanyId)
            {
                report.VehiclesOtherCompany++;
                continue;
            }

            if (row.ResourceType != VehicleResourceType)
            {
                report.VehiclesNotAVehicle++;
                continue;
            }

            if (vehicleIds.ContainsKey(row.Id))
            {
                report.VehiclesSkipped++;
                continue;
            }

            Guid? departmentId = null;
            if (row.DepartmentId is { } legacyDepartmentId and not 0)
            {
                if (!departments.TryGetValue(legacyDepartmentId, out var mappedDepartment))
                {
                    report.Failed++;
                    report.Issues.Add(
                        $"Agenturfahrzeug {row.Id}: Den Bereich {legacyDepartmentId} (intCompDepID) gibt es im neuen System nicht " +
                        "(Befehl «departments» zuerst ausführen). Nicht übernommen.");
                    continue;
                }

                departmentId = mappedDepartment;
            }

            Guid? functionId = null;
            var hasUnknownFunction = false;
            var isNotVehicleType = false;
            if (row.FunctionId is { } legacyFunctionId and not 0)
            {
                if (functions.TryGetValue(legacyFunctionId, out var function))
                {
                    functionId = function.Id.Value;
                    isNotVehicleType = !ResourceFunctionKinds.IsForVehicles(function.Kind);
                }
                else
                {
                    hasUnknownFunction = true;
                }
            }

            Guid? agencyId = null;
            var hasUnknownAgency = false;
            var hasAgencyOfOtherDepartment = false;
            if (row.AgencyId is { } legacyAgencyId and not 0)
            {
                if (agencies.TryGetValue(legacyAgencyId, out var agency))
                {
                    agencyId = agency.Id.Value;
                    hasAgencyOfOtherDepartment = agency.DepartmentId is not null && agency.DepartmentId != departmentId;
                }
                else
                {
                    hasUnknownAgency = true;
                }
            }

            var number = row.Number is > 0 ? row.Number.Value : AgencyVehicle.NumberBase + row.Id;
            if (!row.IsDeleted && activeNumbers.Contains(number))
            {
                report.Failed++;
                report.Issues.Add(
                    $"Agenturfahrzeug {row.Id}: Die Nummer {number} trägt bereits ein anderes Agenturfahrzeug oder ein Agenturmitarbeiter. Nicht übernommen.");
                continue;
            }

            AgencyVehicle vehicle;
            try
            {
                vehicle = AgencyVehicle.Create(
                    AgencyVehicleId.New(),
                    number,
                    new AgencyVehicleDetails(
                        row.Name,
                        agencyId,
                        row.AgencyName,
                        functionId,
                        row.LicenseType is > 0 ? row.LicenseType : null,
                        (row.IsActive ?? 0) != 0,
                        row.IsInternal,
                        departmentId),
                    legacyId: row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Agenturfahrzeug {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            vehicle.SetTenant(tenantId);
            vehicle.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                vehicle.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                vehicle.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.VehiclesImportedAsDeleted++;
            }
            else
            {
                activeNumbers.Add(number);
            }

            if (!vehicle.IsActive)
            {
                report.VehiclesImportedInactive++;
            }

            AddIf(withoutDepartment, departmentId is null, row.Id);
            AddIf(withoutName, vehicle.Name.Length == 0, row.Id);
            AddIf(withoutAgency, row.AgencyId is null or 0, row.Id);
            AddIf(unknownAgency, hasUnknownAgency, row.Id);
            AddIf(agencyOtherDepartment, hasAgencyOfOtherDepartment, row.Id);
            AddIf(unknownFunction, hasUnknownFunction, row.Id);
            AddIf(notVehicleType, isNotVehicleType, row.Id);
            AddIf(inactiveByDefault, row.IsActive is null, row.Id);
            AddIf(numberFromKey, row.Number is not > 0, row.Id);
            AddIf(withContactData, row.HasContactData, row.Id);

            report.VehiclesImported++;
            vehicleIds[row.Id] = vehicle.Id;
            await vehicleSet.AddAsync(vehicle, cancellationToken);
        }

        // ---- Zeiträume ----------------------------------------------------------------------

        var orphans = new List<int>();
        var functionDiffers = new List<int>();

        foreach (var row in periodRows.OrderBy(source => source.Id))
        {
            if (importedPeriods.Contains(row.Id))
            {
                report.PeriodsSkipped++;
                continue;
            }

            if (!vehicleIds.TryGetValue(row.VehicleId, out var vehicleId))
            {
                // Der Export kennt das Fahrzeug: Es gehört zu einer anderen Firma, ist kein Fahrzeug
                // oder ist oben fehlgeschlagen und dort gemeldet.
                if (legacyFunctionOfVehicle.ContainsKey(row.VehicleId))
                {
                    report.PeriodsOfSkippedVehicles++;
                }
                else
                {
                    orphans.Add(row.Id);
                }

                continue;
            }

            if (row.DateFrom is not { } firstDay || row.DateTo is not { } lastDay || lastDay.Date < firstDay.Date)
            {
                report.PeriodsWithoutValidRange.Add(row.Id);
                continue;
            }

            AgencyVehiclePeriod period;
            try
            {
                period = AgencyVehiclePeriod.Create(
                    AgencyVehiclePeriodId.New(),
                    vehicleId,
                    DateOnly.FromDateTime(firstDay),
                    DateOnly.FromDateTime(lastDay),
                    legacyId: row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Zeitraum {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            period.SetTenant(tenantId);
            period.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                period.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                period.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.PeriodsImportedAsDeleted++;
            }

            AddIf(
                functionDiffers,
                row.FunctionId is { } detailFunction and not 0
                    && legacyFunctionOfVehicle.TryGetValue(row.VehicleId, out var vehicleFunction)
                    && detailFunction != vehicleFunction,
                row.Id);

            report.PeriodsImported++;
            importedPeriods.Add(row.Id);
            await periodSet.AddAsync(period, cancellationToken);
        }

        AddIssue(
            report,
            withoutDepartment,
            VehicleKey,
            "Agenturfahrzeuge haben im Altsystem keinen Bereich (intCompDepID leer oder 0); sie wurden ohne Bereich übernommen und lassen sich erst mit einem Bereich speichern");
        AddIssue(report, withoutName, VehicleKey, "Agenturfahrzeuge haben im Altsystem keinen Namen; sie wurden ohne Namen übernommen");
        AddIssue(
            report,
            withoutAgency,
            VehicleKey,
            "Agenturfahrzeuge verweisen im Altsystem auf keine Agentur (intTempResourceGroupID leer oder 0); sie erscheinen in keiner Bestellung");
        AddIssue(
            report,
            unknownAgency,
            VehicleKey,
            "Agenturfahrzeuge verweisen auf eine Agentur, die es im neuen System nicht gibt (Befehl «agencies» zuerst ausführen); sie wurden ohne Agentur übernommen");
        AddIssue(
            report,
            agencyOtherDepartment,
            VehicleKey,
            "Agenturfahrzeuge verweisen auf eine Agentur eines anderen Bereichs; sie wurden so übernommen, «Agentur Bestellung» fand sie schon im Altsystem nicht");
        AddIssue(
            report,
            unknownFunction,
            VehicleKey,
            "Agenturfahrzeuge verweisen auf eine Funktion, die es im neuen System nicht gibt (Befehl «resource-functions» zuerst ausführen); sie wurden ohne Funktion übernommen");
        AddIssue(
            report,
            notVehicleType,
            VehicleKey,
            "Agenturfahrzeuge verweisen auf eine Funktion, die kein Fahrzeugtyp ist; der Verweis wurde übernommen und ist in der Maske zu berichtigen");
        AddIssue(
            report,
            inactiveByDefault,
            VehicleKey,
            "Agenturfahrzeuge haben im Altsystem kein Kennzeichen «Aktiv» (Spalte leer); sie wurden als nicht aktiv übernommen");
        AddIssue(
            report,
            numberFromKey,
            VehicleKey,
            "Agenturfahrzeuge haben im Altsystem keine Nummer (intTempResourceNo leer oder 0); sie wurde aus dem Schlüssel gebildet");
        AddIssue(
            report,
            withContactData,
            VehicleKey,
            "Agenturfahrzeuge tragen im Altsystem Anschrift, Telefon oder Bemerkungen, die die Maske «Agenturfahrzeug» nicht zeigt; diese Angaben wurden nicht übernommen");
        AddIssue(
            report,
            report.PeriodsWithoutValidRange,
            PeriodKey,
            "Zeiträume haben keinen Beginn, kein Ende oder das Ende liegt vor dem Beginn; sie decken keinen Tag und wurden nicht übernommen");
        AddIssue(
            report,
            orphans,
            PeriodKey,
            "Zeiträume verweisen auf ein Agenturfahrzeug, das der Export nicht enthält; sie wurden nicht übernommen");
        AddIssue(
            report,
            functionDiffers,
            PeriodKey,
            "Zeiträume tragen im Altsystem eine andere Funktion als ihr Fahrzeug; übernommen wurde nur der Zeitraum, es gilt die Funktion des Fahrzeugs");

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    private static IReadOnlyList<TRow> ReadRows<TRow>(string sourceFile, Func<string, IReadOnlyList<TRow>> read)
    {
        if (!File.Exists(sourceFile))
        {
            throw new InvalidDataException($"Die Datei '{sourceFile}' fehlt.");
        }

        try
        {
            return read(sourceFile);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"'{sourceFile}' ist kein gültiges JSON: {exception.Message}", exception);
        }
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

    private static void AddIssue(AgencyVehicleImportReport report, List<int> legacyIds, string column, string text)
    {
        if (legacyIds.Count > 0)
        {
            report.Issues.Add($"{legacyIds.Count} {text} ({column}: {string.Join(", ", legacyIds)}).");
        }
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
