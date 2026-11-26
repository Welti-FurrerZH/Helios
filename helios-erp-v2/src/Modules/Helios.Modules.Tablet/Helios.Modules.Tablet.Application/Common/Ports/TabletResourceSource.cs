using FluentResults;

namespace Helios.Modules.Tablet.Application.Common.Ports;

// Port Tablet -> Mitarbeiter (Entwurf 6.1, 6.2): Mitarbeiter- und Fahrzeugliste, Ressourcen zu Nummern
// und alten Schlüsseln. Der Adapter ruft ListTabletEmployees, ListTabletVehicles, FindTabletResources
// (Paket X2) und löst die Bereichsnummer auf. Personalnummern und Namen sind heikel: nie protokollieren.

/// <summary>Mitarbeiter bzw. Agenturmitarbeiter für die Mitarbeiterliste.</summary>
/// <param name="Id">Die Ressource.</param>
/// <param name="ResourceKind">1 Mitarbeiter, 3 Agenturmitarbeiter.</param>
/// <param name="Number">Personalnummer bzw. Nummer des Agenturmitarbeiters; 0 ohne (XF-07: nicht gesendet).</param>
/// <param name="FirstName">Vorname; Agentur: Name der Agentur.</param>
/// <param name="LastName">Nachname bzw. Name des Agenturmitarbeiters.</param>
/// <param name="DepartmentNumber">Nummer des Bereichs (<c>USERGROUP_ID</c>); leer ohne.</param>
/// <param name="EmployeeTypeText">Art des Mitarbeiters als Text (Typ 1012, Deutsch); leer bei Agentur.</param>
/// <param name="IsInternalAgency">Agenturmitarbeiter einer internen Agentur.</param>
/// <param name="IsActive">Aktiv (<c>ENABLED</c>).</param>
public sealed record TabletEmployeeSource(
    Guid Id,
    int ResourceKind,
    int Number,
    string FirstName,
    string LastName,
    int? DepartmentNumber,
    string EmployeeTypeText,
    bool IsInternalAgency,
    bool IsActive);

/// <summary>Fahrzeug bzw. Agenturfahrzeug für die Fahrzeugliste (ohne Filter auf «aktiv», 2.5).</summary>
/// <param name="Id">Die Ressource.</param>
/// <param name="ResourceKind">2 Fahrzeug, 4 Agenturfahrzeug.</param>
/// <param name="LegacyId">Alter Schlüssel (<c>intVehicleID</c> bzw. <c>intTempResourceID</c>); leer bei neuen.</param>
/// <param name="Number">Fahrzeugnummer bzw. Nummer des Agenturfahrzeugs.</param>
/// <param name="Description">Bezeichnung; Agentur: Name.</param>
/// <param name="Plate">Kontrollschild; leer ohne.</param>
/// <param name="DepartmentNumber">Nummer des Bereichs; leer ohne.</param>
/// <param name="FunctionName">Name der Funktion des Fahrzeugs (Deutsch; <c>VEHICLETYPE_ID</c>); leer ohne.</param>
/// <param name="IsInternalAgency">Agenturfahrzeug einer internen Agentur.</param>
/// <param name="IsActive">Aktiv.</param>
public sealed record TabletVehicleSource(
    Guid Id,
    int ResourceKind,
    int? LegacyId,
    int Number,
    string Description,
    string Plate,
    int? DepartmentNumber,
    string FunctionName,
    bool IsInternalAgency,
    bool IsActive);

/// <summary>Gesuchte Nummern und Schlüssel (Zulieferung <c>FindTabletResources</c>).</summary>
/// <param name="PersonnelNumbers">Personalnummern.</param>
/// <param name="AgencyEmployeeNumbers">Nummern von Agenturmitarbeitern.</param>
/// <param name="VehicleLegacyIds">Alte Schlüssel von Fahrzeugen.</param>
/// <param name="AgencyVehicleLegacyIds">Alte Schlüssel von Agenturfahrzeugen.</param>
public sealed record TabletResourceLookup(
    IReadOnlyList<int> PersonnelNumbers,
    IReadOnlyList<int> AgencyEmployeeNumbers,
    IReadOnlyList<int> VehicleLegacyIds,
    IReadOnlyList<int> AgencyVehicleLegacyIds);

/// <summary>Ein Treffer: Art, gesuchte Nummer bzw. alter Schlüssel und die Ressource.</summary>
public sealed record TabletResourceMatch(int ResourceKind, int Key, Guid Id);

/// <summary>Treffer einer Suche; nicht gefundene Nummern fehlen.</summary>
public sealed record TabletResourceMatches(IReadOnlyList<TabletResourceMatch> Matches)
{
    /// <summary>Keine Treffer.</summary>
    public static TabletResourceMatches None { get; } = new([]);
}

/// <summary>Liest Mitarbeiter, Agenturressourcen und Fahrzeuge für die Schnittstelle.</summary>
public interface ITabletResourceSource
{
    /// <summary><c>true</c>, wenn ein Adapter angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Alle Mitarbeiter und Agenturmitarbeiter (die Liste ist immer vollständig, XR-42).</summary>
    Task<Result<IReadOnlyList<TabletEmployeeSource>>> ListEmployeesAsync(CancellationToken cancellationToken);

    /// <summary>Alle Fahrzeuge und Agenturfahrzeuge.</summary>
    Task<Result<IReadOnlyList<TabletVehicleSource>>> ListVehiclesAsync(CancellationToken cancellationToken);

    /// <summary>Ressourcen zu Personalnummern, Agentur-Nummern und alten Fahrzeugschlüsseln (XR-17, XR-23).</summary>
    Task<Result<TabletResourceMatches>> FindAsync(TabletResourceLookup lookup, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: leere Listen und keine Treffer.</summary>
public sealed class UnavailableTabletResourceSource : ITabletResourceSource
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "tablet_resource_source";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<TabletEmployeeSource>>> ListEmployeesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletEmployeeSource>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<TabletVehicleSource>>> ListVehiclesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletVehicleSource>>([]));

    /// <inheritdoc />
    public Task<Result<TabletResourceMatches>> FindAsync(TabletResourceLookup lookup, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(TabletResourceMatches.None));
}
