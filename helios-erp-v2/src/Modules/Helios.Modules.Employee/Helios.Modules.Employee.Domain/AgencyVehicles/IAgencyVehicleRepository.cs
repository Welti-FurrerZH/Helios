using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Domain.AgencyVehicles;

/// <summary>
/// Zugriff auf Agenturfahrzeuge. Implementierungen liefern nur Fahrzeuge des aktuellen Mandanten,
/// die nicht gelöscht sind.
/// </summary>
public interface IAgencyVehicleRepository : IRepository<AgencyVehicle, AgencyVehicleId>
{
    /// <summary>Alle nicht gelöschten Agenturfahrzeuge des Mandanten, auch die nicht aktiven und die aller Bereiche.</summary>
    Task<IReadOnlyList<AgencyVehicle>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Zugriff auf die Zeiträume der Agenturfahrzeuge. Implementierungen liefern nur Zeiträume des
/// aktuellen Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IAgencyVehiclePeriodRepository : IRepository<AgencyVehiclePeriod, AgencyVehiclePeriodId>
{
    /// <summary>Alle Zeiträume eines Agenturfahrzeugs, der jüngste Beginn zuerst.</summary>
    Task<IReadOnlyList<AgencyVehiclePeriod>> ListForVehicleAsync(
        AgencyVehicleId agencyVehicleId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Zeiträume aller Agenturfahrzeuge, die mindestens einen Tag mit dem angegebenen Zeitraum
    /// gemeinsam haben (beide Tage eingeschlossen). Für die Einsatzplanung.
    /// </summary>
    Task<IReadOnlyList<AgencyVehiclePeriod>> ListOverlappingAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);
}
