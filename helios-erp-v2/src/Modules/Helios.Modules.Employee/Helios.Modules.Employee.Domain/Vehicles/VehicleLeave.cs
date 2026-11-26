using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Vehicles;

/// <summary>
/// Ausfall eines Fahrzeugs an einem Tag (Altsystem: eine Zeile in <c>tblVehicleLeaveDetail</c>,
/// Registerkarte «Verfügbarkeit» der Maske «Fahrzeug»), z. B. Service, Unfall, Garage oder
/// Fahrzeugprüfung.
/// </summary>
/// <remarks>
/// Die Einsatzplanung und das Dashboard lesen die Ausfälle, um ein Fahrzeug als nicht verfügbar
/// zu zeigen (<c>usp_ORDE_Scheduling</c>, <c>usp_VEHI_GetVehicleAvailable</c>,
/// <c>usp_DASH_GetResourceLeave</c>). Ohne Zeiten gilt der Ausfall den ganzen Tag.
/// </remarks>
public sealed class VehicleLeave : AuditableEntity<VehicleLeaveId>
{
    private VehicleLeave(VehicleLeaveId id)
        : base(id)
    {
    }

    private VehicleLeave()
    {
    }

    /// <summary>Das Fahrzeug, das ausfällt.</summary>
    public VehicleId VehicleId { get; private set; }

    /// <summary>
    /// Grund des Ausfalls: Nummer eines Werts des Typs <see cref="VehicleTypeGroups.Leave"/>.
    /// 0 (kein Grund) gibt es nur bei migrierten Altdaten.
    /// </summary>
    public int LeaveType { get; private set; }

    /// <summary>Tag des Ausfalls.</summary>
    public DateOnly Date { get; private set; }

    /// <summary>Beginn am Tag; <c>null</c>, wenn der Ausfall den ganzen Tag gilt.</summary>
    public TimeOnly? TimeFrom { get; private set; }

    /// <summary>Ende am Tag; <c>null</c>, wenn der Ausfall den ganzen Tag gilt.</summary>
    public TimeOnly? TimeTo { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblVehicleLeaveDetail.intVehicleLeaveID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Der Ausfall gilt den ganzen Tag.</summary>
    public bool IsWholeDay => TimeFrom is null && TimeTo is null;

    public static VehicleLeave Create(
        VehicleLeaveId id,
        VehicleId vehicleId,
        int leaveType,
        DateOnly date,
        TimeOnly? timeFrom,
        TimeOnly? timeTo,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Ausfalls darf nicht leer sein.", nameof(id));
        }

        if (vehicleId.IsEmpty)
        {
            throw new ArgumentException("Der Ausfall braucht ein Fahrzeug.", nameof(vehicleId));
        }

        var leave = new VehicleLeave(id) { VehicleId = vehicleId, LegacyId = legacyId };
        leave.Change(leaveType, date, timeFrom, timeTo);
        return leave;
    }

    /// <summary>Ändert Grund, Tag und Zeiten des Ausfalls.</summary>
    public void Change(int leaveType, DateOnly date, TimeOnly? timeFrom, TimeOnly? timeTo)
    {
        if (leaveType < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.vehicle_leave.type_invalid", "Der Grund des Ausfalls ist ungültig.");
        }

        if (date == default)
        {
            throw new BusinessRuleViolationException(
                "employee.vehicle_leave.date_missing", "Der Tag des Ausfalls fehlt.");
        }

        if ((timeFrom is null) != (timeTo is null))
        {
            throw new BusinessRuleViolationException(
                "employee.vehicle_leave.time_incomplete",
                "Beginn und Ende des Ausfalls gehören zusammen: beide angeben oder beide leer lassen (ganzer Tag).");
        }

        if (timeFrom is { } from && timeTo is { } to && from >= to)
        {
            throw new BusinessRuleViolationException(
                "employee.vehicle_leave.time_order", "Das Ende des Ausfalls muss nach dem Beginn liegen.");
        }

        LeaveType = leaveType;
        Date = date;
        TimeFrom = timeFrom;
        TimeTo = timeTo;
    }
}
