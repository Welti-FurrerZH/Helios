using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Vehicles;

/// <summary>
/// Fahrzeug (Altsystem: <c>tblVehicle</c>, Maske «Fahrzeug», Context <c>Vehicle</c>) mit den
/// Führerschein-Kategorien, die es verlangt (<c>tblVehicleLicense</c>).
/// </summary>
/// <remarks>
/// <para>
/// Fahrzeuge sind neben den Mitarbeitern die Ressourcen der Einsatzplanung: Aufträge verlangen
/// Fahrzeuge eines Typs (<see cref="FunctionId"/>), die Planung teilt sie ein und prüft Ausfälle
/// (<see cref="VehicleLeave"/>) und Führerscheine.
/// </para>
/// <para>
/// Der Bereich ist ein Verweis in die Systemverwaltung, Fahrer und stellvertretender Fahrer sind
/// Verweise auf Mitarbeiter; beide werden nur als Id geführt. Solange die Mitarbeiter nicht
/// übernommen sind, hält die Datenübernahme deren Schlüssel des Altsystems fest
/// (<see cref="DriverEmployeeLegacyId"/>, <see cref="DeputyDriverEmployeeLegacyId"/>).
/// </para>
/// <para>
/// Die beiden Bilder des Altsystems (<c>picVehicle</c>, <c>picVehicle2</c>) gehören nicht zum
/// Fahrzeug; Dateien führt die Dokumentenablage.
/// </para>
/// </remarks>
public sealed class Vehicle : AuditableEntity<VehicleId>
{
    public const int DescriptionMaxLength = 500;
    public const int IdentityNumberMaxLength = 50;
    public const int LicensePlateMaxLength = 40;
    public const int InsuranceMaxLength = 40;

    /// <summary>Länge der freien Texte der technischen Daten und von «Art und Aufbau».</summary>
    public const int TextMaxLength = 255;

    public const int RemarksMaxLength = 20000;

    /// <summary>Grösster Wert eines Masses (zwei Nachkommastellen, <c>numeric(12,2)</c> lässt mehr zu).</summary>
    public const decimal MeasureMax = 99_999_999.99m;

    /// <summary>Nachkommastellen der Masse.</summary>
    public const int MeasureDecimals = 2;

    public const int CountMax = 99_999;

    private readonly List<VehicleLicense> _licenses = [];

    private Vehicle(VehicleId id)
        : base(id)
    {
    }

    private Vehicle()
    {
    }

    // ---- Fahrzeug ----------------------------------------------------------------

    /// <summary>Fahrzeugnummer. Unter den nicht gelöschten Fahrzeugen eindeutig, ausser 0 (keine Nummer).</summary>
    public int VehicleNumber { get; private set; }

    public string IdentityNumber { get; private set; } = string.Empty;

    /// <summary>Bezeichnung. Nur bei migrierten Altdaten leer.</summary>
    public string Description { get; private set; } = string.Empty;

    public string VehicleSetup { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    /// <summary>Bereich (Id eines Bereichs der Systemverwaltung); <c>null</c> ohne.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Fahrzeugtyp: Funktion der Art «Fahrzeugtyp» (Altsystem <c>intFunctionID</c>).</summary>
    public ResourceFunctionId? FunctionId { get; private set; }

    /// <summary>Stammfahrer (Id eines Mitarbeiters); <c>null</c> ohne.</summary>
    public Guid? DriverEmployeeId { get; private set; }

    /// <summary>Stellvertretender Fahrer (Id eines Mitarbeiters); <c>null</c> ohne.</summary>
    public Guid? DeputyDriverEmployeeId { get; private set; }

    /// <summary>
    /// Stammfahrer als Schlüssel des Altsystems (<c>tblVehicle.intEmployeeID</c>). Die Übernahme
    /// der Mitarbeiter setzt daraus <see cref="DriverEmployeeId"/> (<see cref="AdoptLegacyDrivers"/>).
    /// Ändert oder leert ein Benutzer den Fahrer, entfällt der Schlüssel: Was der Benutzer
    /// entschieden hat, überschreibt eine erneute Übernahme nicht.
    /// </summary>
    public int? DriverEmployeeLegacyId { get; private set; }

    /// <summary>
    /// Stellvertretender Fahrer als Schlüssel des Altsystems (<c>tblVehicle.intAlterEmployeeID</c>);
    /// es gilt dasselbe wie für <see cref="DriverEmployeeLegacyId"/>.
    /// </summary>
    public int? DeputyDriverEmployeeLegacyId { get; private set; }

    /// <summary>Standard-Anhänger: ein anderes Fahrzeug (Altsystem <c>intTrollyVehicleID</c>).</summary>
    public VehicleId? DefaultTrailerId { get; private set; }

    public string Insurance { get; private set; } = string.Empty;

    public string LicensePlate { get; private set; } = string.Empty;

    public decimal? Mileage { get; private set; }

    public DateOnly? PurchaseDate { get; private set; }

    public DateOnly? InspectionDate { get; private set; }

    /// <summary>Bemerkungen als reiner Text (im Altsystem formatierter Text, RTF).</summary>
    public string Remarks { get; private set; } = string.Empty;

    // ---- Technische Daten --------------------------------------------------------

    public string Seats { get; private set; } = string.Empty;

    public decimal? HorsePower { get; private set; }

    public string EmissionStandard { get; private set; } = string.Empty;

    public string Suspension { get; private set; } = string.Empty;

    public decimal? TareWeight { get; private set; }

    public string Payload { get; private set; } = string.Empty;

    public decimal? TotalWeight { get; private set; }

    public string TrailerLoad { get; private set; } = string.Empty;

    public decimal? TrainWeight { get; private set; }

    public decimal? ExternalLength { get; private set; }

    public decimal? ExternalWidth { get; private set; }

    public decimal? ExternalHeight { get; private set; }

    public decimal? InternalLength { get; private set; }

    public decimal? InternalWidth { get; private set; }

    public decimal? InternalHeight { get; private set; }

    public decimal? Volume { get; private set; }

    public decimal? HatchbackHeight { get; private set; }

    public string LiftingPlatform { get; private set; } = string.Empty;

    public decimal? LiftingPlateLength { get; private set; }

    /// <summary>Nummer eines Werts des Typs <see cref="VehicleTypeGroups.TrailerCoupling"/>; <c>null</c> ohne.</summary>
    public int? TrailerCouplingType { get; private set; }

    public string AirCoupling { get; private set; } = string.Empty;

    public bool HasTrailerPowerOutlet { get; private set; }

    public string SpecialEquipment { get; private set; } = string.Empty;

    public string CompatibleTrailer { get; private set; } = string.Empty;

    public string ChassisHeight { get; private set; } = string.Empty;

    public bool HasMotorwaySticker { get; private set; }

    public int? PalletCount { get; private set; }

    public int? ContainerCount { get; private set; }

    public string TyreFrontWinter { get; private set; } = string.Empty;

    public string TyreFrontSummer { get; private set; } = string.Empty;

    public string TyreRearWinter { get; private set; } = string.Empty;

    public string TyreRearSummer { get; private set; } = string.Empty;

    /// <summary>
    /// Zähler der Änderungen am Fahrzeug und an seinen verlangten Führerscheinen. Er sorgt dafür,
    /// dass auch eine Änderung nur an den Führerscheinen die Zeile des Fahrzeugs und damit dessen
    /// Versionsmarke ändert. Eine Anfrage, die nichts ändert, erhöht ihn nicht.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblVehicle.intVehicleID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Führerschein-Kategorien, die das Fahrzeug verlangt.</summary>
    public IReadOnlyCollection<VehicleLicense> Licenses => _licenses.AsReadOnly();

    /// <summary>Nummern der verlangten Führerschein-Kategorien, aufsteigend.</summary>
    public IReadOnlyList<int> LicenseTypes => _licenses.Select(license => license.LicenseType).Order().ToList();

    /// <summary>
    /// Anzeige in Auswahllisten: Nummer und Bezeichnung, wie <c>strVehicleName</c> in
    /// <c>usp_VEHI_GetVehicleList</c>.
    /// </summary>
    public string DisplayName => $"{VehicleNumber} {Description}".TrimEnd();

    public static Vehicle Create(VehicleId id, VehicleData data, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Fahrzeugs darf nicht leer sein.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(data);

        var vehicle = new Vehicle(id) { LegacyId = legacyId };
        vehicle.Apply(Normalize(data, id));
        return vehicle;
    }

    /// <summary>
    /// Ändert alle Angaben des Fahrzeugs samt den verlangten Führerscheinen. Ändert sich dabei
    /// etwas, auch nur ein Führerschein, steigt <see cref="Revision"/> um eins.
    /// </summary>
    /// <remarks>
    /// Wer den Fahrer oder den stellvertretenden Fahrer ändert oder leert, hat entschieden: Der
    /// zugehörige Schlüssel des Altsystems entfällt, damit die Datenübernahme den Mitarbeiter
    /// nicht wieder einträgt.
    /// </remarks>
    public void Change(VehicleData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt das Fahrzeug unverändert.
        var clean = Normalize(data, Id);
        if (IsSameAs(clean))
        {
            return;
        }

        if (clean.DriverEmployeeId != DriverEmployeeId)
        {
            DriverEmployeeLegacyId = null;
        }

        if (clean.DeputyDriverEmployeeId != DeputyDriverEmployeeId)
        {
            DeputyDriverEmployeeLegacyId = null;
        }

        Apply(clean);
        Revision++;
    }

    /// <summary>Die geprüften Angaben entsprechen genau dem, was das Fahrzeug schon führt.</summary>
    private bool IsSameAs(VehicleData clean)
    {
        var current = ToData();
        IReadOnlyList<int> none = [];

        // Die Listen vergleicht ein Record nur als Verweis; sie werden deshalb für sich verglichen.
        return clean.LicenseTypes.SequenceEqual(current.LicenseTypes)
            && (clean with { LicenseTypes = none }) == (current with { LicenseTypes = none });
    }

    /// <summary>Weist geprüfte Angaben zu.</summary>
    private void Apply(VehicleData clean)
    {
        VehicleNumber = clean.VehicleNumber;
        IdentityNumber = clean.IdentityNumber!;
        Description = clean.Description!;
        VehicleSetup = clean.VehicleSetup!;
        IsActive = clean.IsActive;
        DepartmentId = clean.DepartmentId;
        FunctionId = clean.FunctionId is { } function ? ResourceFunctionId.From(function) : null;
        DriverEmployeeId = clean.DriverEmployeeId;
        DeputyDriverEmployeeId = clean.DeputyDriverEmployeeId;
        DefaultTrailerId = clean.DefaultTrailerId is { } trailer ? VehicleId.From(trailer) : null;
        Insurance = clean.Insurance!;
        LicensePlate = clean.LicensePlate!;
        Mileage = clean.Mileage;
        PurchaseDate = clean.PurchaseDate;
        InspectionDate = clean.InspectionDate;
        Remarks = clean.Remarks!;

        Seats = clean.Seats!;
        HorsePower = clean.HorsePower;
        EmissionStandard = clean.EmissionStandard!;
        Suspension = clean.Suspension!;
        TareWeight = clean.TareWeight;
        Payload = clean.Payload!;
        TotalWeight = clean.TotalWeight;
        TrailerLoad = clean.TrailerLoad!;
        TrainWeight = clean.TrainWeight;
        ExternalLength = clean.ExternalLength;
        ExternalWidth = clean.ExternalWidth;
        ExternalHeight = clean.ExternalHeight;
        InternalLength = clean.InternalLength;
        InternalWidth = clean.InternalWidth;
        InternalHeight = clean.InternalHeight;
        Volume = clean.Volume;
        HatchbackHeight = clean.HatchbackHeight;
        LiftingPlatform = clean.LiftingPlatform!;
        LiftingPlateLength = clean.LiftingPlateLength;
        TrailerCouplingType = clean.TrailerCouplingType;
        AirCoupling = clean.AirCoupling!;
        HasTrailerPowerOutlet = clean.HasTrailerPowerOutlet;
        SpecialEquipment = clean.SpecialEquipment!;
        CompatibleTrailer = clean.CompatibleTrailer!;
        ChassisHeight = clean.ChassisHeight!;
        HasMotorwaySticker = clean.HasMotorwaySticker;
        PalletCount = clean.PalletCount;
        ContainerCount = clean.ContainerCount;
        TyreFrontWinter = clean.TyreFrontWinter!;
        TyreFrontSummer = clean.TyreFrontSummer!;
        TyreRearWinter = clean.TyreRearWinter!;
        TyreRearSummer = clean.TyreRearSummer!;

        // Führerscheine: Bestehende Zeilen bleiben, nur der Unterschied wird entfernt und ergänzt.
        _licenses.RemoveAll(license => !clean.LicenseTypes.Contains(license.LicenseType));
        foreach (var licenseType in clean.LicenseTypes)
        {
            if (_licenses.All(license => license.LicenseType != licenseType))
            {
                _licenses.Add(new VehicleLicense(VehicleLicenseId.New(), licenseType, legacyId: null));
            }
        }
    }

    /// <summary>
    /// Ergänzt eine verlangte Führerschein-Kategorie. Gibt <c>false</c> zurück, wenn das Fahrzeug
    /// sie schon verlangt. Die Datenübernahme gibt den Schlüssel des Altsystems mit.
    /// </summary>
    public bool AddLicense(int licenseType, int? legacyId = null)
    {
        if (licenseType <= 0)
        {
            throw new BusinessRuleViolationException(
                "employee.vehicle.license_type_invalid", "Die Führerschein-Kategorie ist ungültig.");
        }

        if (_licenses.Any(license => license.LicenseType == licenseType))
        {
            return false;
        }

        _licenses.Add(new VehicleLicense(VehicleLicenseId.New(), licenseType, legacyId));
        Revision++;
        return true;
    }

    /// <summary>
    /// Setzt den Standard-Anhänger allein. Die Datenübernahme braucht das, weil der Anhänger erst
    /// bekannt ist, wenn alle Fahrzeuge angelegt sind.
    /// </summary>
    public void ChangeDefaultTrailer(VehicleId? trailerId)
    {
        VehicleId? trailer = trailerId is { IsEmpty: false } given ? given : null;
        EnsureNotOwnTrailer(trailer?.Value, Id);
        if (trailer == DefaultTrailerId)
        {
            return;
        }

        DefaultTrailerId = trailer;
        Revision++;
    }

    /// <summary>
    /// Nur für die Datenübernahme: hält Fahrer und stellvertretenden Fahrer als Schlüssel des
    /// Altsystems fest, bis die Mitarbeiter übernommen sind.
    /// </summary>
    public void LinkLegacyDrivers(int? driverEmployeeLegacyId, int? deputyDriverEmployeeLegacyId)
    {
        var driver = driverEmployeeLegacyId is > 0 ? driverEmployeeLegacyId : null;
        var deputy = deputyDriverEmployeeLegacyId is > 0 ? deputyDriverEmployeeLegacyId : null;
        if (driver == DriverEmployeeLegacyId && deputy == DeputyDriverEmployeeLegacyId)
        {
            return;
        }

        DriverEmployeeLegacyId = driver;
        DeputyDriverEmployeeLegacyId = deputy;
        Revision++;
    }

    /// <summary>
    /// Nur für die Datenübernahme: trägt Fahrer und stellvertretenden Fahrer ein, sobald die
    /// Mitarbeiter übernommen sind. Geändert werden nur diese beiden Angaben.
    /// </summary>
    /// <remarks>
    /// Eingetragen wird je Angabe nur, wenn das Fahrzeug den Schlüssel des Altsystems noch führt
    /// (<see cref="DriverEmployeeLegacyId"/>, <see cref="DeputyDriverEmployeeLegacyId"/>) und noch
    /// kein Mitarbeiter eingetragen ist. Hat ein Benutzer den Fahrer geändert oder geleert, fehlt
    /// der Schlüssel (siehe <see cref="Change"/>), und die Übernahme lässt die Angabe in Ruhe.
    /// Der Schlüssel bleibt nach dem Eintragen bestehen; er zeigt, woher der Fahrer stammt.
    /// </remarks>
    /// <param name="driverEmployeeId">Mitarbeiter zu <see cref="DriverEmployeeLegacyId"/>; <c>null</c> lässt den Fahrer unverändert.</param>
    /// <param name="deputyDriverEmployeeId">Mitarbeiter zu <see cref="DeputyDriverEmployeeLegacyId"/>; <c>null</c> lässt den Stellvertreter unverändert.</param>
    /// <returns>Welche der beiden Angaben eingetragen wurden.</returns>
    public (bool Driver, bool Deputy) AdoptLegacyDrivers(Guid? driverEmployeeId, Guid? deputyDriverEmployeeId)
    {
        var driver = DriverEmployeeLegacyId is not null && DriverEmployeeId is null ? NoEmpty(driverEmployeeId) : null;
        var deputy = DeputyDriverEmployeeLegacyId is not null && DeputyDriverEmployeeId is null ? NoEmpty(deputyDriverEmployeeId) : null;

        if (driver is not null)
        {
            DriverEmployeeId = driver;
        }

        if (deputy is not null)
        {
            DeputyDriverEmployeeId = deputy;
        }

        if (driver is not null || deputy is not null)
        {
            Revision++;
        }

        return (driver is not null, deputy is not null);
    }

    /// <summary>Die Angaben des Fahrzeugs in der Form, in der sie angelegt und geändert werden.</summary>
    public VehicleData ToData() => new()
    {
        VehicleNumber = VehicleNumber,
        IdentityNumber = IdentityNumber,
        Description = Description,
        VehicleSetup = VehicleSetup,
        IsActive = IsActive,
        DepartmentId = DepartmentId,
        FunctionId = FunctionId?.Value,
        DriverEmployeeId = DriverEmployeeId,
        DeputyDriverEmployeeId = DeputyDriverEmployeeId,
        DefaultTrailerId = DefaultTrailerId?.Value,
        Insurance = Insurance,
        LicensePlate = LicensePlate,
        Mileage = Mileage,
        PurchaseDate = PurchaseDate,
        InspectionDate = InspectionDate,
        Remarks = Remarks,
        LicenseTypes = LicenseTypes,
        Seats = Seats,
        HorsePower = HorsePower,
        EmissionStandard = EmissionStandard,
        Suspension = Suspension,
        TareWeight = TareWeight,
        Payload = Payload,
        TotalWeight = TotalWeight,
        TrailerLoad = TrailerLoad,
        TrainWeight = TrainWeight,
        ExternalLength = ExternalLength,
        ExternalWidth = ExternalWidth,
        ExternalHeight = ExternalHeight,
        InternalLength = InternalLength,
        InternalWidth = InternalWidth,
        InternalHeight = InternalHeight,
        Volume = Volume,
        HatchbackHeight = HatchbackHeight,
        LiftingPlatform = LiftingPlatform,
        LiftingPlateLength = LiftingPlateLength,
        TrailerCouplingType = TrailerCouplingType,
        AirCoupling = AirCoupling,
        HasTrailerPowerOutlet = HasTrailerPowerOutlet,
        SpecialEquipment = SpecialEquipment,
        CompatibleTrailer = CompatibleTrailer,
        ChassisHeight = ChassisHeight,
        HasMotorwaySticker = HasMotorwaySticker,
        PalletCount = PalletCount,
        ContainerCount = ContainerCount,
        TyreFrontWinter = TyreFrontWinter,
        TyreFrontSummer = TyreFrontSummer,
        TyreRearWinter = TyreRearWinter,
        TyreRearSummer = TyreRearSummer,
    };

    /// <summary>
    /// Bringt einen einzeiligen Text in die gespeicherte Form: ohne Leerraum am Rand,
    /// Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeLine(string? text) =>
        string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Bringt einen mehrzeiligen Text in die gespeicherte Form: Zeilenumbrüche sind <c>\n</c>,
    /// Leerraum am Zeilenende sowie am Anfang und Ende des Textes entfällt.
    /// </summary>
    public static string NormalizeText(string? text)
    {
        var lines = (text ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Select(line => line.TrimEnd());
        return string.Join('\n', lines).Trim();
    }

    /// <summary>Prüft alle Angaben und liefert sie in der gespeicherten Form.</summary>
    private static VehicleData Normalize(VehicleData data, VehicleId self)
    {
        if (data.VehicleNumber < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.vehicle.number_negative", "Die Fahrzeugnummer darf nicht negativ sein.");
        }

        if (data.TrailerCouplingType is < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.vehicle.trailer_coupling_invalid", "Die Anhängerkupplung ist ungültig.");
        }

        EnsureNotOwnTrailer(data.DefaultTrailerId, self);

        // Eine Anfrage kann die Liste auch ausdrücklich leer («null») mitgeben.
        IReadOnlyList<int> given = data.LicenseTypes ?? Array.Empty<int>();
        var licenseTypes = given.Distinct().Order().ToList();
        if (licenseTypes.Any(licenseType => licenseType <= 0))
        {
            throw new BusinessRuleViolationException(
                "employee.vehicle.license_type_invalid", "Die Führerschein-Kategorie ist ungültig.");
        }

        return data with
        {
            IdentityNumber = Line(data.IdentityNumber, IdentityNumberMaxLength, "identity_number", "Die Stamm-Nr."),
            Description = Line(data.Description, DescriptionMaxLength, "description", "Die Bezeichnung"),
            VehicleSetup = Line(data.VehicleSetup, TextMaxLength, "vehicle_setup", "«Art und Aufbau»"),
            DepartmentId = NoEmpty(data.DepartmentId),
            FunctionId = NoEmpty(data.FunctionId),
            DriverEmployeeId = NoEmpty(data.DriverEmployeeId),
            DeputyDriverEmployeeId = NoEmpty(data.DeputyDriverEmployeeId),
            DefaultTrailerId = NoEmpty(data.DefaultTrailerId),
            Insurance = Line(data.Insurance, InsuranceMaxLength, "insurance", "Die Versicherung"),
            LicensePlate = Line(data.LicensePlate, LicensePlateMaxLength, "license_plate", "Das Nummernschild"),
            Mileage = Measure(data.Mileage, "mileage", "Der Kilometerstand"),
            Remarks = Limit(NormalizeText(data.Remarks), RemarksMaxLength, "remarks", "Die Bemerkungen"),
            LicenseTypes = licenseTypes,

            Seats = Line(data.Seats, TextMaxLength, "seats", "«Sitzplätze / Liegen»"),
            HorsePower = Measure(data.HorsePower, "horse_power", "Die Motorisierung"),
            EmissionStandard = Line(data.EmissionStandard, TextMaxLength, "emission_standard", "Die Abgasnorm"),
            Suspension = Line(data.Suspension, TextMaxLength, "suspension", "Die Federung"),
            TareWeight = Measure(data.TareWeight, "tare_weight", "Das Leergewicht"),
            Payload = Line(data.Payload, TextMaxLength, "payload", "Die Nutz- / Sattellast"),
            TotalWeight = Measure(data.TotalWeight, "total_weight", "Das Gesamtgewicht"),
            TrailerLoad = Line(data.TrailerLoad, TextMaxLength, "trailer_load", "Die Anhängerlast"),
            TrainWeight = Measure(data.TrainWeight, "train_weight", "Das Gewicht des Zuges"),
            ExternalLength = Measure(data.ExternalLength, "external_length", "Die Länge aussen"),
            ExternalWidth = Measure(data.ExternalWidth, "external_width", "Die Breite aussen"),
            ExternalHeight = Measure(data.ExternalHeight, "external_height", "Die Höhe aussen"),
            InternalLength = Measure(data.InternalLength, "internal_length", "Die Länge innen"),
            InternalWidth = Measure(data.InternalWidth, "internal_width", "Die Breite innen"),
            InternalHeight = Measure(data.InternalHeight, "internal_height", "Die Höhe innen"),
            Volume = Measure(data.Volume, "volume", "Das Volumen"),
            HatchbackHeight = Measure(data.HatchbackHeight, "hatchback_height", "Die Heckklappenhöhe"),
            LiftingPlatform = Line(data.LiftingPlatform, TextMaxLength, "lifting_platform", "Die Traglast der Hebebühne"),
            LiftingPlateLength = Measure(data.LiftingPlateLength, "lifting_plate_length", "Das Hebebühnenblatt"),

            // 0 heisst im Altsystem «keine Anhängerkupplung».
            TrailerCouplingType = data.TrailerCouplingType is 0 ? null : data.TrailerCouplingType,
            AirCoupling = Line(data.AirCoupling, TextMaxLength, "air_coupling", "Die Luftkupplung"),
            SpecialEquipment = Line(data.SpecialEquipment, TextMaxLength, "special_equipment", "Die Spezialausrüstung"),
            CompatibleTrailer = Line(data.CompatibleTrailer, TextMaxLength, "compatible_trailer", "Der dazugehörige Anhänger"),
            ChassisHeight = Line(data.ChassisHeight, TextMaxLength, "chassis_height", "Die Chassishöhe"),
            PalletCount = Count(data.PalletCount, "pallet_count", "Die Anzahl Paletten"),
            ContainerCount = Count(data.ContainerCount, "container_count", "Die Anzahl Container"),
            TyreFrontWinter = Line(data.TyreFrontWinter, TextMaxLength, "tyre_front_winter", "Die Reifendimension vorne (Winter)"),
            TyreFrontSummer = Line(data.TyreFrontSummer, TextMaxLength, "tyre_front_summer", "Die Reifendimension vorne (Sommer)"),
            TyreRearWinter = Line(data.TyreRearWinter, TextMaxLength, "tyre_rear_winter", "Die Reifendimension hinten (Winter)"),
            TyreRearSummer = Line(data.TyreRearSummer, TextMaxLength, "tyre_rear_summer", "Die Reifendimension hinten (Sommer)"),
        };
    }

    private static void EnsureNotOwnTrailer(Guid? trailerId, VehicleId self)
    {
        if (trailerId is { } trailer && trailer != Guid.Empty && trailer == self.Value)
        {
            throw new BusinessRuleViolationException(
                "employee.vehicle.trailer_is_self", "Ein Fahrzeug kann nicht sein eigener Standard-Anhänger sein.");
        }
    }

    private static Guid? NoEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    private static string Line(string? value, int maxLength, string field, string fieldName) =>
        Limit(NormalizeLine(value), maxLength, field, fieldName);

    private static string Limit(string value, int maxLength, string field, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                $"employee.vehicle.{field}_too_long",
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return value;
    }

    /// <summary>Rundet kaufmännisch auf zwei Nachkommastellen und prüft den Wertebereich.</summary>
    private static decimal? Measure(decimal? value, string field, string fieldName)
    {
        if (value is not { } given)
        {
            return null;
        }

        var rounded = Math.Round(given, MeasureDecimals, MidpointRounding.AwayFromZero);
        if (rounded < 0 || rounded > MeasureMax)
        {
            throw new BusinessRuleViolationException(
                $"employee.vehicle.{field}_out_of_range",
                $"{fieldName} muss zwischen 0 und {MeasureMax} liegen.");
        }

        return rounded;
    }

    private static int? Count(int? value, string field, string fieldName)
    {
        if (value is < 0 or > CountMax)
        {
            throw new BusinessRuleViolationException(
                $"employee.vehicle.{field}_out_of_range",
                $"{fieldName} muss zwischen 0 und {CountMax} liegen.");
        }

        return value;
    }
}
