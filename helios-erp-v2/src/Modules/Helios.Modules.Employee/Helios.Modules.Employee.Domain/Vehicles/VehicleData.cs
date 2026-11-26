namespace Helios.Modules.Employee.Domain.Vehicles;

/// <summary>
/// Typen der Typenverwaltung, aus denen die Maske «Fahrzeug» wählt. Gespeichert wird die Nummer
/// des Werts; das Modul kennt die Typenverwaltung nicht.
/// </summary>
public static class VehicleTypeGroups
{
    /// <summary>Führerschein-Kategorien (Altsystem: <c>usp_COMM_GetTypeMaster</c> mit <c>@intParentID = 1031</c>).</summary>
    public const int DriverLicense = 1031;

    /// <summary>Art der Anhängerkupplung (<c>@intParentID = 1132</c>).</summary>
    public const int TrailerCoupling = 1132;

    /// <summary>Grund eines Ausfalls, z. B. Service, Unfall, Garage, Fahrzeugprüfung (<c>@intParentID = 1155</c>).</summary>
    public const int Leave = 1155;
}

/// <summary>
/// Alle Angaben eines Fahrzeugs, wie die Maske «Fahrzeug» sie führt (Altsystem: <c>tblVehicle</c>
/// und <c>tblVehicleLicense</c>). Dient zum Anlegen und Ändern und als Abbild für die Anzeige.
/// </summary>
/// <remarks>
/// Masse sind Dezimalzahlen mit zwei Nachkommastellen, nie negativ; <c>null</c> heisst «nicht
/// erfasst». Einige technische Angaben sind wie im Altsystem freier Text, weil dort Werte wie
/// «2 + 1» (Sitzplätze / Liegen) oder «3500 / 2000» stehen.
/// </remarks>
public sealed record VehicleData
{
    // ---- Fahrzeug (Gruppe «Fahrzeug») ----------------------------------------

    /// <summary>Fahrzeugnummer (Feld «Fahrzeugnr.»), 0 oder grösser.</summary>
    public int VehicleNumber { get; init; }

    /// <summary>Stammnummer (Feld «Stamm-Nr.»).</summary>
    public string? IdentityNumber { get; init; }

    /// <summary>Bezeichnung des Fahrzeugs (Feld «Bezeichnung»).</summary>
    public string? Description { get; init; }

    /// <summary>Art und Aufbau.</summary>
    public string? VehicleSetup { get; init; }

    /// <summary>Nur aktive Fahrzeuge werden für neue Einsätze angeboten.</summary>
    public bool IsActive { get; init; } = true;

    /// <summary>Bereich, dem das Fahrzeug gehört (Id eines Bereichs der Systemverwaltung).</summary>
    public Guid? DepartmentId { get; init; }

    /// <summary>Fahrzeugtyp: Id einer Funktion der Art «Fahrzeugtyp».</summary>
    public Guid? FunctionId { get; init; }

    /// <summary>Stammfahrer (Feld «Fahrer»): Id eines Mitarbeiters.</summary>
    public Guid? DriverEmployeeId { get; init; }

    /// <summary>Stellvertretender Fahrer (Feld «Stlv. Fahrer»): Id eines Mitarbeiters.</summary>
    public Guid? DeputyDriverEmployeeId { get; init; }

    /// <summary>Standard-Anhänger: Id eines anderen Fahrzeugs.</summary>
    public Guid? DefaultTrailerId { get; init; }

    /// <summary>Versicherung.</summary>
    public string? Insurance { get; init; }

    /// <summary>Kontrollschild (Feld «Nummernschild»).</summary>
    public string? LicensePlate { get; init; }

    /// <summary>Kilometerstand.</summary>
    public decimal? Mileage { get; init; }

    /// <summary>Datum der ersten Inverkehrsetzung (Feld «Datum (Jahrgang)»).</summary>
    public DateOnly? PurchaseDate { get; init; }

    /// <summary>Datum der technischen Überprüfung.</summary>
    public DateOnly? InspectionDate { get; init; }

    /// <summary>Bemerkungen, mehrzeilig, reiner Text.</summary>
    public string? Remarks { get; init; }

    /// <summary>
    /// Führerschein-Kategorien, die das Fahrzeug verlangt: Nummern von Werten des Typs
    /// <see cref="VehicleTypeGroups.DriverLicense"/>.
    /// </summary>
    public IReadOnlyList<int> LicenseTypes { get; init; } = [];

    // ---- Technische Daten ------------------------------------------------------

    /// <summary>Sitzplätze / Liegen (freier Text).</summary>
    public string? Seats { get; init; }

    /// <summary>Motorisierung PS / kW.</summary>
    public decimal? HorsePower { get; init; }

    /// <summary>Abgasnorm.</summary>
    public string? EmissionStandard { get; init; }

    /// <summary>Federung.</summary>
    public string? Suspension { get; init; }

    /// <summary>Leergewicht in kg.</summary>
    public decimal? TareWeight { get; init; }

    /// <summary>Nutz- / Sattellast in kg (freier Text).</summary>
    public string? Payload { get; init; }

    /// <summary>Gesamtgewicht in kg.</summary>
    public decimal? TotalWeight { get; init; }

    /// <summary>Anhängerlast in kg (freier Text).</summary>
    public string? TrailerLoad { get; init; }

    /// <summary>Gewicht des Zuges in kg.</summary>
    public decimal? TrainWeight { get; init; }

    /// <summary>Länge aussen in m.</summary>
    public decimal? ExternalLength { get; init; }

    /// <summary>Breite aussen in m.</summary>
    public decimal? ExternalWidth { get; init; }

    /// <summary>Höhe aussen in m.</summary>
    public decimal? ExternalHeight { get; init; }

    /// <summary>Länge innen in m.</summary>
    public decimal? InternalLength { get; init; }

    /// <summary>Breite innen in m.</summary>
    public decimal? InternalWidth { get; init; }

    /// <summary>Höhe innen in m.</summary>
    public decimal? InternalHeight { get; init; }

    /// <summary>Ladevolumen in m³.</summary>
    public decimal? Volume { get; init; }

    /// <summary>Heckklappenhöhe in m.</summary>
    public decimal? HatchbackHeight { get; init; }

    /// <summary>Traglast der Hebebühne in kg (freier Text).</summary>
    public string? LiftingPlatform { get; init; }

    /// <summary>Länge des Hebebühnenblatts in m.</summary>
    public decimal? LiftingPlateLength { get; init; }

    /// <summary>
    /// Anhängerkupplung: Nummer eines Werts des Typs <see cref="VehicleTypeGroups.TrailerCoupling"/>;
    /// <c>null</c> ohne.
    /// </summary>
    public int? TrailerCouplingType { get; init; }

    /// <summary>Luftkupplung.</summary>
    public string? AirCoupling { get; init; }

    /// <summary>Ladedose für den Anhänger vorhanden.</summary>
    public bool HasTrailerPowerOutlet { get; init; }

    /// <summary>Spezialausrüstung.</summary>
    public string? SpecialEquipment { get; init; }

    /// <summary>Dazugehöriger Anhänger (freier Text).</summary>
    public string? CompatibleTrailer { get; init; }

    /// <summary>Chassishöhe in m (freier Text).</summary>
    public string? ChassisHeight { get; init; }

    /// <summary>Autobahnvignette vorhanden.</summary>
    public bool HasMotorwaySticker { get; init; }

    /// <summary>Anzahl Paletten, die das Fahrzeug fasst.</summary>
    public int? PalletCount { get; init; }

    /// <summary>Anzahl Container, die das Fahrzeug fasst.</summary>
    public int? ContainerCount { get; init; }

    /// <summary>Reifendimension Vorderräder Winter.</summary>
    public string? TyreFrontWinter { get; init; }

    /// <summary>Reifendimension Vorderräder Sommer.</summary>
    public string? TyreFrontSummer { get; init; }

    /// <summary>Reifendimension Hinterräder Winter.</summary>
    public string? TyreRearWinter { get; init; }

    /// <summary>Reifendimension Hinterräder Sommer.</summary>
    public string? TyreRearSummer { get; init; }
}
