using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Domain.Vehicles;

/// <summary>
/// Zugriff auf Fahrzeuge. Implementierungen liefern nur Fahrzeuge des aktuellen Mandanten, die
/// nicht gelöscht sind, jeweils mit ihren Führerscheinen.
/// </summary>
public interface IVehicleRepository : IRepository<Vehicle, VehicleId>
{
    /// <summary>Alle nicht gelöschten Fahrzeuge des Mandanten, auch die nicht aktiven.</summary>
    Task<IReadOnlyList<Vehicle>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Zugriff auf Ausfälle von Fahrzeugen. Implementierungen liefern nur Ausfälle des aktuellen
/// Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IVehicleLeaveRepository : IRepository<VehicleLeave, VehicleLeaveId>
{
    /// <summary>Ausfälle eines Fahrzeugs im Zeitraum (beide Tage eingeschlossen), nach Tag und Beginn.</summary>
    Task<IReadOnlyList<VehicleLeave>> ListForVehicleAsync(
        VehicleId vehicleId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ausfälle aller Fahrzeuge im Zeitraum (beide Tage eingeschlossen). Für Einsatzplanung und
    /// Dashboard.
    /// </summary>
    Task<IReadOnlyList<VehicleLeave>> ListInRangeAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);
}
