using Helios.Modules.Employee.Domain.Vehicles;

namespace Helios.Modules.Employee.Application.Vehicles;

/// <summary>Fahrzeug, wie die Maske «Fahrzeug» es zeigt.</summary>
/// <param name="Data">Alle Angaben des Fahrzeugs samt den verlangten Führerschein-Kategorien.</param>
/// <param name="DisplayName">Nummer und Bezeichnung, wie Auswahllisten das Fahrzeug nennen.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record VehicleDto(
    Guid Id,
    VehicleData Data,
    string DisplayName,
    uint Version);

/// <summary>Eintrag der Auswahlliste «Fahrzeug» für andere Masken (Einsatzplanung, Auftrag, Nachkalkulation).</summary>
/// <param name="DisplayName">Nummer und Bezeichnung (Altsystem: <c>strVehicleName</c>).</param>
/// <param name="FunctionId">Fahrzeugtyp: Id einer Funktion der Art «Fahrzeugtyp»; <c>null</c> ohne.</param>
/// <param name="DepartmentId">Bereich des Fahrzeugs; <c>null</c> ohne.</param>
/// <param name="DriverEmployeeId">Stammfahrer; <c>null</c> ohne.</param>
/// <param name="DefaultTrailerId">Standard-Anhänger; <c>null</c> ohne.</param>
/// <param name="LicenseTypes">Verlangte Führerschein-Kategorien (Nummern des Typs 1031).</param>
/// <param name="Volume">Ladevolumen in m³; <c>null</c>, wenn nicht erfasst.</param>
/// <param name="IsActive">Nicht aktive Fahrzeuge erscheinen nur, wenn sie verlangt sind.</param>
public sealed record VehicleOptionDto(
    Guid Id,
    int VehicleNumber,
    string Description,
    string DisplayName,
    string LicensePlate,
    Guid? FunctionId,
    Guid? DepartmentId,
    Guid? DriverEmployeeId,
    Guid? DefaultTrailerId,
    IReadOnlyList<int> LicenseTypes,
    decimal? Volume,
    bool IsActive);

/// <summary>Ausfall eines Fahrzeugs an einem Tag.</summary>
/// <param name="LeaveType">Grund: Nummer eines Werts des Typs 1155.</param>
/// <param name="TimeFrom">Beginn; <c>null</c>, wenn der Ausfall den ganzen Tag gilt.</param>
/// <param name="TimeTo">Ende; <c>null</c>, wenn der Ausfall den ganzen Tag gilt.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record VehicleLeaveDto(
    Guid Id,
    Guid VehicleId,
    int LeaveType,
    DateOnly Date,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    uint Version);

internal static class VehicleMapping
{
    public static VehicleDto ToDto(this Vehicle vehicle) =>
        new(vehicle.Id.Value, vehicle.ToData(), vehicle.DisplayName, vehicle.Version);

    public static VehicleOptionDto ToOption(this Vehicle vehicle) =>
        new(
            vehicle.Id.Value,
            vehicle.VehicleNumber,
            vehicle.Description,
            vehicle.DisplayName,
            vehicle.LicensePlate,
            vehicle.FunctionId?.Value,
            vehicle.DepartmentId,
            vehicle.DriverEmployeeId,
            vehicle.DefaultTrailerId?.Value,
            vehicle.LicenseTypes,
            vehicle.Volume,
            vehicle.IsActive);

    public static VehicleLeaveDto ToDto(this VehicleLeave leave) =>
        new(leave.Id.Value, leave.VehicleId.Value, leave.LeaveType, leave.Date, leave.TimeFrom, leave.TimeTo, leave.Version);

    /// <summary>Reihenfolge wie im Altsystem: nach Fahrzeugnummer; bei Gleichstand nach Bezeichnung.</summary>
    public static IEnumerable<Vehicle> InDisplayOrder(this IEnumerable<Vehicle> vehicles) =>
        vehicles
            .OrderBy(vehicle => vehicle.VehicleNumber)
            .ThenBy(vehicle => vehicle.Description, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(vehicle => vehicle.Id.Value);

    /// <summary>Reihenfolge der Ausfälle: nach Tag, dann nach Beginn (ganztägige zuerst).</summary>
    public static IEnumerable<VehicleLeave> InDisplayOrder(this IEnumerable<VehicleLeave> leaves) =>
        leaves
            .OrderBy(leave => leave.Date)
            .ThenBy(leave => leave.TimeFrom ?? TimeOnly.MinValue)
            .ThenBy(leave => leave.Id.Value);
}
