using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblVehicle</c>, wie sie <c>exports/vehicles.tblVehicle.sql</c> liefert.</summary>
/// <param name="FunctionId"><c>intFunctionID</c>: Fahrzeugtyp (Funktion der Art 4); <c>null</c> ohne (im Altsystem auch 0).</param>
/// <param name="TrailerCouplingType"><c>intType</c>: Anhängerkupplung (Typ 1132).</param>
/// <param name="HasPicture">Mindestens eines der beiden Bilder ist vorhanden; die Bilder selbst werden nicht exportiert.</param>
public sealed record LegacyVehicleRow(
    int Id,
    int VehicleNumber,
    int? FunctionId,
    int? DepartmentId,
    int? DriverId,
    int? DeputyDriverId,
    int? TrailerId,
    int? TrailerCouplingType,
    bool IsActive,
    bool HasPicture,
    IReadOnlyDictionary<string, string?> Texts,
    IReadOnlyDictionary<string, decimal?> Measures,
    DateTime? PurchaseDate,
    DateTime? InspectionDate,
    bool HasTrailerPowerOutlet,
    bool HasMotorwaySticker,
    int? PalletCount,
    int? ContainerCount,
    int? CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    /// <summary>Textspalten des Exports.</summary>
    public static readonly IReadOnlyList<string> TextColumns =
    [
        "strDescription", "strPayload", "strLiftingPlatform", "strNoOfSeats", "strMatriculation", "strInsurance",
        "strIdentityNo", "strRemarks", "strVehicleSetup", "strEmissionStandard", "strSuspension", "strTrailerLoad",
        "strAirCoupling", "strCompatibleTrailer", "strSwapBody", "strSpecialEquipment", "strChassisHeight",
        "strTireDimensionFrontWinter", "strTireDimensionFrontSummer", "strTireDimensionRearWinter", "strTireDimensionRearSummer",
    ];

    /// <summary>Dezimalspalten des Exports.</summary>
    public static readonly IReadOnlyList<string> MeasureColumns =
    [
        "decVolume", "decVehicleWeight", "decInternalHeight", "decInternalLength", "decInternalBreadth", "decExternalHeight",
        "decExternalLength", "decExternalBreadth", "decHatchbackHeight", "decHorsePower", "decTotalKm", "decTareWeight",
        "decTareWeightComposition", "decLiftingPlateLength",
    ];

    public string? Text(string column) => Texts.TryGetValue(column, out var value) ? value : null;

    /// <summary>
    /// Wert einer Dezimalspalte; 0 gilt als «nicht erfasst», weil das Altsystem leere Werte als 0
    /// zeigt und beim Speichern als 0 zurückschreibt.
    /// </summary>
    public decimal? Measure(string column) => Measures.TryGetValue(column, out var value) && value != 0m ? value : null;

    public static IReadOnlyList<LegacyVehicleRow> ReadFile(string path) => LegacyVehicleFiles.Read(path, Parse);

    private static LegacyVehicleRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intVehicleID"),
            LegacyJson.ReadInt(row, "intVehicleNo") ?? 0,
            Positive(LegacyJson.ReadInt(row, "intFunctionID")),
            Positive(LegacyJson.ReadInt(row, "intCompDepID")),
            Positive(LegacyJson.ReadInt(row, "intEmployeeID")),
            Positive(LegacyJson.ReadInt(row, "intAlterEmployeeID")),
            Positive(LegacyJson.ReadInt(row, "intTrollyVehicleID")),
            Positive(LegacyJson.ReadInt(row, "intType")),
            LegacyJson.ReadFlag(row, "IsActive"),
            LegacyJson.ReadFlag(row, "HasPicture1") || LegacyJson.ReadFlag(row, "HasPicture2"),
            TextColumns.ToDictionary(column => column, column => LegacyJson.ReadText(row, column)),
            MeasureColumns.ToDictionary(column => column, column => LegacyVehicleFiles.ReadDecimal(row, column)),
            LegacyJson.ReadDateTime(row, "dtmYearOfPurchase"),
            LegacyJson.ReadDateTime(row, "dtmDateOfGovApproval"),
            LegacyJson.ReadFlag(row, "IsPowerOutletTrailer"),
            LegacyJson.ReadFlag(row, "IsMotorwayChargeSticker"),
            Positive(LegacyJson.ReadInt(row, "intPaletteQty")),
            Positive(LegacyJson.ReadInt(row, "intContainerQty")),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));

    /// <summary>Das Altsystem schreibt 0 (oder -1), wo es keinen Verweis und keine Anzahl gibt.</summary>
    private static int? Positive(int? value) => value > 0 ? value : null;
}

/// <summary>Eine Zeile aus <c>tblVehicleLicense</c>.</summary>
public sealed record LegacyVehicleLicenseRow(int Id, int VehicleId, int LicenseType, bool IsDeleted)
{
    public static IReadOnlyList<LegacyVehicleLicenseRow> ReadFile(string path) => LegacyVehicleFiles.Read(path, Parse);

    private static LegacyVehicleLicenseRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intVehicleDID"),
            LegacyJson.ReadInt(row, "intVehicleID") ?? 0,
            LegacyJson.ReadInt(row, "intType") ?? 0,
            LegacyJson.ReadIsDeleted(row));
}

/// <summary>Eine Zeile aus <c>tblVehicleLeaveDetail</c>.</summary>
public sealed record LegacyVehicleLeaveRow(
    int Id,
    int VehicleId,
    int LeaveType,
    DateTime? Date,
    DateTime? TimeFrom,
    DateTime? TimeTo,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyVehicleLeaveRow> ReadFile(string path) => LegacyVehicleFiles.Read(path, Parse);

    private static LegacyVehicleLeaveRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intVehicleLeaveID"),
            LegacyJson.ReadInt(row, "intVehicleID") ?? 0,
            Math.Max(LegacyJson.ReadInt(row, "intVehicleLeave") ?? 0, 0),
            LegacyJson.ReadDateTime(row, "dtmLeaveDate"),
            LegacyJson.ReadDateTime(row, "dtmTimeFrom"),
            LegacyJson.ReadDateTime(row, "dtmTimeTo"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>Lesen der exportierten Dateien der Fahrzeuge.</summary>
internal static class LegacyVehicleFiles
{
    public static IReadOnlyList<TRow> Read<TRow>(string path, Func<JsonElement, TRow> parse)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"Die Datei '{path}' fehlt.");
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"'{path}' enthält keine Liste von Zeilen.");
            }

            return document.RootElement.EnumerateArray().Select(parse).ToList();
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"'{path}' ist kein gültiges JSON: {exception.Message}", exception);
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"'{path}' ist nicht lesbar: {exception.Message}", exception);
        }
    }

    /// <summary>Dezimalzahl als Zahl oder als Text mit Punkt als Dezimalzeichen.</summary>
    public static decimal? ReadDecimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.GetDecimal();

            case JsonValueKind.String:
                var text = (value.GetString() ?? string.Empty).Trim();
                if (text.Length == 0)
                {
                    return null;
                }

                return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : throw new FormatException($"{name} ist keine Zahl.");

            default:
                return null;
        }
    }
}

/// <summary>Ergebnis eines Übernahmelaufs der Fahrzeuge. Zeilen werden nur mit ihrem alten Schlüssel genannt.</summary>
public sealed class VehicleImportReport
{
    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Fahrzeuge übernommen werden; <c>null</c>, wenn der Export nur eine Firma enthält.</summary>
    public int? LegacyCompanyId { get; set; }

    // ---- tblVehicle ----
    public int VehicleRows { get; set; }

    public int Vehicles { get; set; }

    public int VehiclesAsDeleted { get; set; }

    public int VehiclesInactive { get; set; }

    public int VehiclesSkipped { get; set; }

    public int VehiclesOtherCompany { get; set; }

    public int VehiclesFailed { get; set; }

    /// <summary>Übernommene Fahrzeuge mit Standard-Anhänger.</summary>
    public int Trailers { get; set; }

    /// <summary>Übernommene Fahrzeuge mit Fahrer oder stellvertretendem Fahrer (als Schlüssel des Altsystems festgehalten).</summary>
    public int WithLegacyDrivers { get; set; }

    /// <summary>Fahrzeuge (<c>intVehicleID</c>), deren Bemerkungen aus RTF in reinen Text gewandelt wurden.</summary>
    public List<int> RtfRemarksLegacyIds { get; } = [];

    /// <summary>Fahrzeuge (<c>intVehicleID</c>) mit mindestens einem Bild; Bilder werden nicht übernommen.</summary>
    public List<int> PictureLegacyIds { get; } = [];

    // ---- tblVehicleLicense ----
    public int LicenseRows { get; set; }

    public int Licenses { get; set; }

    public int LicensesSkipped { get; set; }

    public int LicensesDeleted { get; set; }

    public int LicensesFailed { get; set; }

    // ---- tblVehicleLeaveDetail ----
    public int LeaveRows { get; set; }

    public int Leaves { get; set; }

    public int LeavesAsDeleted { get; set; }

    public int LeavesSkipped { get; set; }

    /// <summary>Ausfälle von Fahrzeugen, die nicht übernommen werden (andere Firma oder Fahrzeug nicht vorhanden).</summary>
    public int LeavesWithoutVehicle { get; set; }

    public int LeavesFailed { get; set; }

    public int Failed => VehiclesFailed + LicensesFailed + LeavesFailed;

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"tblVehicle: {VehicleRows} Quellzeilen, {Vehicles} übernommen (davon {VehiclesAsDeleted} als gelöscht, {VehiclesInactive} nicht aktiv, " +
        $"{Trailers} mit Standard-Anhänger, {RtfRemarksLegacyIds.Count} mit Bemerkungen aus RTF), {VehiclesSkipped} übersprungen (bereits vorhanden), " +
        $"{VehiclesOtherCompany} übersprungen (andere Firma), {VehiclesFailed} fehlgeschlagen; " +
        $"tblVehicleLicense: {LicenseRows} Quellzeilen, {Licenses} übernommen, {LicensesSkipped} übersprungen (bereits vorhanden oder ohne Fahrzeug), " +
        $"{LicensesDeleted} gelöschte weggelassen, {LicensesFailed} fehlgeschlagen; " +
        $"tblVehicleLeaveDetail: {LeaveRows} Quellzeilen, {Leaves} übernommen (davon {LeavesAsDeleted} als gelöscht), " +
        $"{LeavesSkipped} übersprungen (bereits vorhanden), {LeavesWithoutVehicle} ohne übernommenes Fahrzeug, {LeavesFailed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt die Fahrzeuge aus <c>tblVehicle</c>, ihre Führerschein-Kategorien aus
/// <c>tblVehicleLicense</c> und ihre Ausfälle aus <c>tblVehicleLeaveDetail</c> (Befehl <c>vehicles</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen werden die drei JSON-Dateien im Export-Ordner, nie eine Datenbank.</item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt am Schlüssel des Altsystems) werden übersprungen.</item>
/// <item>
/// Enthält der Export mehrere Firmen, gilt die Firma des Altsystems, mit der die Firma des
/// Mandanten verknüpft ist (<c>Company.LegacyId</c>), sonst Firma 1. Führerscheine und Ausfälle
/// folgen ihrem Fahrzeug.
/// </item>
/// <item>
/// Vorher zu übernehmen: Funktionen (Befehl <c>resource-functions</c>) und Bereiche
/// (<c>departments</c>). Ein Verweis, dessen Ziel fehlt, bleibt leer und steht im Bericht.
/// </item>
/// <item>
/// Fahrer und stellvertretender Fahrer werden als Schlüssel des Altsystems festgehalten
/// (<see cref="Vehicle.DriverEmployeeLegacyId"/>), bis die Mitarbeiter übernommen sind.
/// </item>
/// <item>Der Standard-Anhänger wird gesetzt, nachdem alle Fahrzeuge angelegt sind.</item>
/// <item>
/// Masse mit dem Wert 0 gelten als nicht erfasst. Daten vor 1901 gelten als leer (das Altsystem
/// schreibt für ein leeres Datum den 1.1.1900).
/// </item>
/// <item>
/// Bemerkungen sind im Altsystem formatierter Text (RTF) und werden reiner Text; der Bericht nennt
/// die betroffenen Fahrzeuge. Bilder werden nicht übernommen; der Bericht nennt die Fahrzeuge mit Bild.
/// </item>
/// <item>Texte, die länger sind als das neue Feld, werden gekürzt; der Bericht nennt Fahrzeug und Feld.</item>
/// <item>Gelöschte Fahrzeuge und Ausfälle (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen, gelöschte Führerscheine weggelassen.</item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class VehicleImport
{
    public const string Command = "vehicles";

    public const string VehicleFileName = "tblVehicle.json";
    public const string LicenseFileName = "tblVehicleLicense.json";
    public const string LeaveFileName = "tblVehicleLeaveDetail.json";

    private const int UserNameMaxLength = 100;

    /// <summary>So viele Schlüssel nennt eine Sammelmeldung höchstens; der Rest wird gezählt.</summary>
    private const int MaxListedIds = 50;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    private static readonly DateTime EmptyDateLimit = new(1901, 1, 1);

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

        VehicleImportReport report;
        try
        {
            if (tenantId == Guid.Empty)
            {
                throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
            }

            var vehicles = LegacyVehicleRow.ReadFile(Path.Combine(exportDirectory, VehicleFileName));
            var licenses = LegacyVehicleLicenseRow.ReadFile(Path.Combine(exportDirectory, LicenseFileName));
            var leaves = LegacyVehicleLeaveRow.ReadFile(Path.Combine(exportDirectory, LeaveFileName));

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();

            // Die Firma wird nur gebraucht, wenn der Export mehrere enthält.
            int? legacyCompanyId = null;
            if (vehicles.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
            {
                legacyCompanyId = await ResourceFunctionImport.FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            }

            var departments = await LegacyDepartments.LoadAsync(systemAdmin, tenantId, cancellationToken);
            var context = services.GetRequiredService<EmployeeDbContext>();
            report = await ImportAsync(
                context, vehicles, licenses, leaves, departments, tenantId, legacyCompanyId, dryRun, cancellationToken);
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
    /// <param name="departments">Bereiche des Mandanten: Schlüssel des Altsystems (<c>intCompDepID</c>) zu neuer Id.</param>
    /// <param name="legacyCompanyId">
    /// Nur Fahrzeuge dieser Firma des Altsystems übernehmen; <c>null</c> übernimmt alle (der Export
    /// enthält dann nur eine Firma).
    /// </param>
    public static async Task<VehicleImportReport> ImportAsync(
        EmployeeDbContext context,
        IReadOnlyList<LegacyVehicleRow> vehicleRows,
        IReadOnlyList<LegacyVehicleLicenseRow> licenseRows,
        IReadOnlyList<LegacyVehicleLeaveRow> leaveRows,
        IReadOnlyDictionary<int, Guid> departments,
        Guid tenantId,
        int? legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(vehicleRows);
        ArgumentNullException.ThrowIfNull(licenseRows);
        ArgumentNullException.ThrowIfNull(leaveRows);
        ArgumentNullException.ThrowIfNull(departments);

        if (legacyCompanyId is null && vehicleRows.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
        {
            throw new InvalidDataException(
                "Der Export enthält Fahrzeuge mehrerer Firmen des Altsystems; die zu übernehmende Firma ist nicht angegeben.");
        }

        EnsureUnique(vehicleRows.Select(row => row.Id), "intVehicleID");
        EnsureUnique(licenseRows.Select(row => row.Id), "intVehicleDID");
        EnsureUnique(leaveRows.Select(row => row.Id), "intVehicleLeaveID");

        var report = new VehicleImportReport
        {
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            VehicleRows = vehicleRows.Count,
            LicenseRows = licenseRows.Count,
            LeaveRows = leaveRows.Count,
        };

        var vehicleSet = context.Set<Vehicle>();
        var leaveSet = context.Set<VehicleLeave>();

        // Funktionen des Mandanten (auch gelöschte): alter Schlüssel -> neue Id und Art.
        var functions = (await context.Set<ResourceFunction>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(function => function.TenantId == tenantId && function.LegacyId != null)
                .Select(function => new { LegacyId = function.LegacyId!.Value, function.Id, function.Kind })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => (entry.Id, entry.Kind));

        // Bereits übernommene Fahrzeuge (auch gelöschte) samt Führerscheinen: alter Schlüssel -> Fahrzeug.
        var known = (await vehicleSet
                .IgnoreQueryFilters()
                .Where(vehicle => vehicle.TenantId == tenantId && vehicle.LegacyId != null)
                .ToListAsync(cancellationToken))
            .ToDictionary(vehicle => vehicle.LegacyId!.Value);

        // ---- Fahrzeuge ----------------------------------------------------------------------

        var created = new List<(LegacyVehicleRow Row, Vehicle Vehicle)>();
        var notVehicleType = new List<int>();
        var withoutDescription = new List<int>();
        var swapBody = new List<int>();

        foreach (var row in vehicleRows.OrderBy(source => source.Id))
        {
            if (legacyCompanyId is not null && (row.CompanyId ?? 0) != legacyCompanyId)
            {
                report.VehiclesOtherCompany++;
                continue;
            }

            if (known.ContainsKey(row.Id))
            {
                report.VehiclesSkipped++;
                continue;
            }

            Guid? functionId = null;
            if (row.FunctionId is { } legacyFunction)
            {
                if (functions.TryGetValue(legacyFunction, out var function))
                {
                    functionId = function.Id.Value;
                    if (!ResourceFunctionKinds.IsForVehicles(function.Kind))
                    {
                        notVehicleType.Add(row.Id);
                    }
                }
                else
                {
                    report.Issues.Add($"Fahrzeug {row.Id}: Den Fahrzeugtyp {legacyFunction} gibt es unter den übernommenen Funktionen nicht; ohne Fahrzeugtyp übernommen.");
                }
            }

            Guid? departmentId = null;
            if (row.DepartmentId is { } legacyDepartment)
            {
                if (departments.TryGetValue(legacyDepartment, out var department))
                {
                    departmentId = department;
                }
                else
                {
                    report.Issues.Add($"Fahrzeug {row.Id}: Den Bereich {legacyDepartment} gibt es unter den übernommenen Bereichen nicht; ohne Bereich übernommen.");
                }
            }

            var remarksSource = row.Text("strRemarks");
            if (LegacyContractText.IsRtf(remarksSource))
            {
                report.RtfRemarksLegacyIds.Add(row.Id);
            }

            string? Fit(string column, int maxLength, bool multiLine = false)
            {
                var source = multiLine ? LegacyContractText.ToPlainText(row.Text(column)) : row.Text(column);
                var text = multiLine ? Vehicle.NormalizeText(source) : Vehicle.NormalizeLine(source);
                if (text.Length <= maxLength)
                {
                    return text;
                }

                report.Issues.Add($"Fahrzeug {row.Id}: {column} ist länger als {maxLength} Zeichen und wurde gekürzt.");
                return text[..maxLength].TrimEnd();
            }

            Vehicle vehicle;
            try
            {
                vehicle = Vehicle.Create(
                    VehicleId.New(),
                    new VehicleData
                    {
                        VehicleNumber = Math.Max(row.VehicleNumber, 0),
                        IdentityNumber = Fit("strIdentityNo", Vehicle.IdentityNumberMaxLength),
                        Description = Fit("strDescription", Vehicle.DescriptionMaxLength),
                        VehicleSetup = Fit("strVehicleSetup", Vehicle.TextMaxLength),
                        IsActive = row.IsActive,
                        DepartmentId = departmentId,
                        FunctionId = functionId,
                        Insurance = Fit("strInsurance", Vehicle.InsuranceMaxLength),
                        LicensePlate = Fit("strMatriculation", Vehicle.LicensePlateMaxLength),
                        Mileage = row.Measure("decTotalKm"),
                        PurchaseDate = ToDate(row.PurchaseDate),
                        InspectionDate = ToDate(row.InspectionDate),
                        Remarks = Fit("strRemarks", Vehicle.RemarksMaxLength, multiLine: true),
                        Seats = Fit("strNoOfSeats", Vehicle.TextMaxLength),
                        HorsePower = row.Measure("decHorsePower"),
                        EmissionStandard = Fit("strEmissionStandard", Vehicle.TextMaxLength),
                        Suspension = Fit("strSuspension", Vehicle.TextMaxLength),
                        TareWeight = row.Measure("decTareWeight"),
                        Payload = Fit("strPayload", Vehicle.TextMaxLength),
                        TotalWeight = row.Measure("decVehicleWeight"),
                        TrailerLoad = Fit("strTrailerLoad", Vehicle.TextMaxLength),
                        TrainWeight = row.Measure("decTareWeightComposition"),
                        ExternalLength = row.Measure("decExternalLength"),
                        ExternalWidth = row.Measure("decExternalBreadth"),
                        ExternalHeight = row.Measure("decExternalHeight"),
                        InternalLength = row.Measure("decInternalLength"),
                        InternalWidth = row.Measure("decInternalBreadth"),
                        InternalHeight = row.Measure("decInternalHeight"),
                        Volume = row.Measure("decVolume"),
                        HatchbackHeight = row.Measure("decHatchbackHeight"),
                        LiftingPlatform = Fit("strLiftingPlatform", Vehicle.TextMaxLength),
                        LiftingPlateLength = row.Measure("decLiftingPlateLength"),
                        TrailerCouplingType = row.TrailerCouplingType,
                        AirCoupling = Fit("strAirCoupling", Vehicle.TextMaxLength),
                        HasTrailerPowerOutlet = row.HasTrailerPowerOutlet,
                        SpecialEquipment = Fit("strSpecialEquipment", Vehicle.TextMaxLength),
                        CompatibleTrailer = Fit("strCompatibleTrailer", Vehicle.TextMaxLength),
                        ChassisHeight = Fit("strChassisHeight", Vehicle.TextMaxLength),
                        HasMotorwaySticker = row.HasMotorwaySticker,
                        PalletCount = row.PalletCount,
                        ContainerCount = row.ContainerCount,
                        TyreFrontWinter = Fit("strTireDimensionFrontWinter", Vehicle.TextMaxLength),
                        TyreFrontSummer = Fit("strTireDimensionFrontSummer", Vehicle.TextMaxLength),
                        TyreRearWinter = Fit("strTireDimensionRearWinter", Vehicle.TextMaxLength),
                        TyreRearSummer = Fit("strTireDimensionRearSummer", Vehicle.TextMaxLength),
                    },
                    legacyId: row.Id);
            }
            catch (DomainException exception)
            {
                report.VehiclesFailed++;
                report.Issues.Add($"Fahrzeug {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            vehicle.LinkLegacyDrivers(row.DriverId, row.DeputyDriverId);
            if (vehicle.DriverEmployeeLegacyId is not null || vehicle.DeputyDriverEmployeeLegacyId is not null)
            {
                report.WithLegacyDrivers++;
            }

            if (vehicle.Description.Length == 0)
            {
                withoutDescription.Add(row.Id);
            }

            if (!string.IsNullOrWhiteSpace(row.Text("strSwapBody")))
            {
                swapBody.Add(row.Id);
            }

            if (row.HasPicture)
            {
                report.PictureLegacyIds.Add(row.Id);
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
                report.VehiclesAsDeleted++;
            }

            if (!row.IsActive)
            {
                report.VehiclesInactive++;
            }

            report.Vehicles++;
            known[row.Id] = vehicle;
            created.Add((row, vehicle));
        }

        // ---- Führerscheine: für neue und für bereits übernommene Fahrzeuge -------------------

        var knownLicenseIds = known.Values
            .SelectMany(vehicle => vehicle.Licenses)
            .Where(license => license.LegacyId is not null)
            .Select(license => license.LegacyId!.Value)
            .ToHashSet();
        var licensesWithoutVehicle = new List<int>();

        foreach (var row in licenseRows.OrderBy(source => source.Id))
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

            if (!known.TryGetValue(row.VehicleId, out var vehicle))
            {
                // Fahrzeug einer anderen Firma, nicht übernommen oder nicht im Export.
                report.LicensesSkipped++;
                licensesWithoutVehicle.Add(row.Id);
                continue;
            }

            try
            {
                if (vehicle.AddLicense(row.LicenseType, row.Id))
                {
                    report.Licenses++;
                }
                else
                {
                    // Dieselbe Kategorie steht beim Fahrzeug bereits (im Altsystem doppelt erfasst).
                    report.LicensesSkipped++;
                }
            }
            catch (DomainException exception)
            {
                report.LicensesFailed++;
                report.Issues.Add($"Führerschein {row.Id}: {exception.Message} Nicht übernommen.");
            }
        }

        // ---- Standard-Anhänger: erst jetzt sind alle Ziele bekannt ---------------------------

        // Verweise der neuen Fahrzeuge, alter Schlüssel -> alter Schlüssel des Anhängers. Ein Ring
        // (A hat B als Anhänger, B hat A) liesse sich nicht in einem Zug speichern.
        var trailerOf = created
            .Where(entry => entry.Row.TrailerId is not null)
            .ToDictionary(entry => entry.Row.Id, entry => entry.Row.TrailerId!.Value);

        foreach (var (row, vehicle) in created)
        {
            if (row.TrailerId is not { } legacyTrailer)
            {
                continue;
            }

            if (legacyTrailer == row.Id)
            {
                report.Issues.Add($"Fahrzeug {row.Id}: verweist als Standard-Anhänger auf sich selbst; ohne Standard-Anhänger übernommen.");
                continue;
            }

            if (!known.TryGetValue(legacyTrailer, out var trailer))
            {
                report.Issues.Add(
                    $"Fahrzeug {row.Id}: Den Standard-Anhänger {legacyTrailer} gibt es im Export nicht (oder er wurde nicht übernommen); ohne Standard-Anhänger übernommen.");
                continue;
            }

            if (LeadsBackTo(row.Id, legacyTrailer, trailerOf))
            {
                trailerOf.Remove(row.Id);
                report.Issues.Add(
                    $"Fahrzeug {row.Id}: Der Standard-Anhänger {legacyTrailer} verweist seinerseits (direkt oder über weitere Fahrzeuge) auf dieses Fahrzeug; ohne Standard-Anhänger übernommen.");
                continue;
            }

            vehicle.ChangeDefaultTrailer(trailer.Id);
            report.Trailers++;
        }

        foreach (var (_, vehicle) in created)
        {
            await vehicleSet.AddAsync(vehicle, cancellationToken);
        }

        // ---- Ausfälle -----------------------------------------------------------------------

        var knownLeaveIds = (await leaveSet
                .IgnoreQueryFilters()
                .Where(leave => leave.TenantId == tenantId && leave.LegacyId != null)
                .Select(leave => leave.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var adjustedTimes = new List<int>();

        foreach (var row in leaveRows.OrderBy(source => source.Id))
        {
            if (knownLeaveIds.Contains(row.Id))
            {
                report.LeavesSkipped++;
                continue;
            }

            if (!known.TryGetValue(row.VehicleId, out var vehicle))
            {
                report.LeavesWithoutVehicle++;
                continue;
            }

            if (ToDate(row.Date) is not { } date)
            {
                report.LeavesFailed++;
                report.Issues.Add($"Ausfall {row.Id}: ohne Tag (dtmLeaveDate leer). Nicht übernommen.");
                continue;
            }

            var (timeFrom, timeTo, adjusted) = ToTimes(row.TimeFrom, row.TimeTo);
            if (adjusted)
            {
                adjustedTimes.Add(row.Id);
            }

            VehicleLeave leave;
            try
            {
                leave = VehicleLeave.Create(VehicleLeaveId.New(), vehicle.Id, row.LeaveType, date, timeFrom, timeTo, row.Id);
            }
            catch (DomainException exception)
            {
                report.LeavesFailed++;
                report.Issues.Add($"Ausfall {row.Id}: {exception.Message} Nicht übernommen.");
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
            await leaveSet.AddAsync(leave, cancellationToken);
        }

        // ---- Sammelmeldungen ----------------------------------------------------------------

        var duplicateNumbers = known.Values
            .Where(vehicle => !vehicle.IsDeleted && vehicle.VehicleNumber > 0)
            .GroupBy(vehicle => vehicle.VehicleNumber)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group.Select(vehicle => vehicle.LegacyId!.Value))
            .Order()
            .ToList();

        AddCollected(
            report, duplicateNumbers, "intVehicleID",
            "Fahrzeuge teilen ihre Fahrzeugnummer mit einem anderen, nicht gelöschten Fahrzeug; unverändert übernommen, " +
            "in der Maske lässt sich ein solches Fahrzeug erst mit einer eigenen Nummer speichern");
        AddCollected(
            report, withoutDescription, "intVehicleID",
            "Fahrzeuge haben keine Bezeichnung; ohne Bezeichnung übernommen, in der Maske ist sie neu Pflicht");
        AddCollected(
            report, notVehicleType, "intVehicleID",
            "Fahrzeuge verweisen als Fahrzeugtyp auf eine Funktion, die kein Fahrzeugtyp ist; unverändert übernommen");
        AddCollected(
            report, swapBody, "intVehicleID",
            "Fahrzeuge tragen einen Wert im ausgeblendeten Feld «Wechselcontainer» (strSwapBody); das Feld wird nicht übernommen");
        AddCollected(
            report, report.PictureLegacyIds, "intVehicleID",
            "Fahrzeuge haben ein Bild; Bilder werden nicht übernommen");
        AddCollected(
            report, report.RtfRemarksLegacyIds, "intVehicleID",
            "Fahrzeuge haben formatierte Bemerkungen (RTF); übernommen als reiner Text, die Formatierung geht verloren");
        AddCollected(
            report, licensesWithoutVehicle, "intVehicleDID",
            "Führerscheine gehören zu einem Fahrzeug, das nicht übernommen wurde (andere Firma oder nicht im Export); nicht übernommen");
        AddCollected(
            report, adjustedTimes, "intVehicleLeaveID",
            "Ausfälle haben Zeiten, die keinen Abschnitt des Tages ergeben (Ende nicht nach dem Beginn); " +
            "ein Ende um Mitternacht wurde zu 23:59, alle übrigen gelten den ganzen Tag");

        if (report.LeavesWithoutVehicle > 0)
        {
            report.Issues.Add(
                $"{report.LeavesWithoutVehicle} Ausfälle gehören zu einem Fahrzeug, das nicht übernommen wurde (andere Firma oder nicht im Export); nicht übernommen.");
        }

        if (report.WithLegacyDrivers > 0)
        {
            report.Issues.Add(
                $"{report.WithLegacyDrivers} Fahrzeuge haben einen Fahrer oder stellvertretenden Fahrer; festgehalten ist der Schlüssel des Altsystems, " +
                "die Zuordnung zum Mitarbeiter folgt mit der Übernahme der Mitarbeiter.");
        }

        if (!dryRun)
        {
            // Ein Speichervorgang: Fahrzeuge, Führerscheine und Ausfälle entstehen gemeinsam oder gar nicht.
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>Folgt den Anhänger-Verweisen ab <paramref name="trailer"/> und meldet, ob sie zu <paramref name="start"/> zurückführen.</summary>
    private static bool LeadsBackTo(int start, int trailer, Dictionary<int, int> trailerOf)
    {
        var current = trailer;
        for (var step = 0; step <= trailerOf.Count; step++)
        {
            if (!trailerOf.TryGetValue(current, out var next))
            {
                return false;
            }

            if (next == start)
            {
                return true;
            }

            current = next;
        }

        // Ein Ring, der dieses Fahrzeug nicht enthält; er wird bei seinen eigenen Fahrzeugen aufgelöst.
        return false;
    }

    private static void EnsureUnique(IEnumerable<int> ids, string column)
    {
        var duplicates = ids.GroupBy(id => id).Where(group => group.Count() > 1).Select(group => group.Key).Take(MaxListedIds).ToList();
        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"Der Export enthält {column} mehrfach: {string.Join(", ", duplicates)}.");
        }
    }

    private static void AddCollected(VehicleImportReport report, IReadOnlyList<int> ids, string column, string text)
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
    /// Beginn und Ende eines Ausfalls aus den Zeitanteilen. Beide leer oder beide 00:00 heisst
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
