using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Employees;

/// <summary>
/// Absenz eines Mitarbeiters an einem Tag (Altsystem: eine Zeile in <c>tblEmployeeLeaveDetail</c>,
/// Registerkarte «Verfügbarkeit» der Maske «Mitarbeiter»).
/// </summary>
/// <remarks>
/// <para>
/// Die Einsatzplanung und das Dashboard lesen die Absenzen, um einen Mitarbeiter als nicht
/// verfügbar zu zeigen (<c>usp_ORDE_Scheduling</c>, <c>usp_EMPL_GetEmployeeAvailable</c>,
/// <c>usp_DASH_GetResourceLeave</c>). Ohne Zeiten gilt die Absenz den ganzen Tag.
/// </para>
/// <para>
/// Der Grund der Absenz (Altsystem <c>intEmployeeLeave</c>, Typ 1024: Ferien, Militär, Krankheit,
/// Unfall usw.) enthält Angaben zur Gesundheit. Nur Administratoren sehen und ändern ihn; die
/// Anwendung liefert ihn allen anderen nicht. Für die Planung genügt, dass der Mitarbeiter fehlt.
/// </para>
/// </remarks>
public sealed class StaffLeave : AuditableEntity<StaffLeaveId>
{
    private StaffLeave(StaffLeaveId id)
        : base(id)
    {
    }

    private StaffLeave()
    {
    }

    /// <summary>Der Mitarbeiter, der fehlt.</summary>
    public StaffMemberId StaffMemberId { get; private set; }

    /// <summary>Tag der Absenz.</summary>
    public DateOnly Date { get; private set; }

    /// <summary>Beginn am Tag; <c>null</c>, wenn die Absenz den ganzen Tag gilt.</summary>
    public TimeOnly? TimeFrom { get; private set; }

    /// <summary>Ende am Tag; <c>null</c>, wenn die Absenz den ganzen Tag gilt.</summary>
    public TimeOnly? TimeTo { get; private set; }

    /// <summary>
    /// Grund der Absenz: Nummer eines Werts des Typs <see cref="StaffTypeGroups.LeaveReason"/>;
    /// <c>null</c> ohne. Heikle Angabe, nur für Administratoren.
    /// </summary>
    public int? LeaveReason { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblEmployeeLeaveDetail.intEmpLeaveID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die Absenz gilt den ganzen Tag.</summary>
    public bool IsWholeDay => TimeFrom is null && TimeTo is null;

    public static StaffLeave Create(
        StaffLeaveId id,
        StaffMemberId staffMemberId,
        DateOnly date,
        TimeOnly? timeFrom,
        TimeOnly? timeTo,
        int? legacyId = null,
        int? leaveReason = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Absenz darf nicht leer sein.", nameof(id));
        }

        if (staffMemberId.IsEmpty)
        {
            throw new ArgumentException("Die Absenz braucht einen Mitarbeiter.", nameof(staffMemberId));
        }

        var leave = new StaffLeave(id)
        {
            StaffMemberId = staffMemberId,
            LegacyId = legacyId,
            LeaveReason = NormalizeReason(leaveReason),
        };
        leave.Change(date, timeFrom, timeTo);
        return leave;
    }

    /// <summary>
    /// Prüft den Grund einer Absenz und liefert ihn in der gespeicherten Form: 0 heisst wie im
    /// Altsystem «kein Grund» und wird zu <c>null</c>.
    /// </summary>
    public static int? NormalizeReason(int? leaveReason)
    {
        if (leaveReason is < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_leave.reason_invalid", "Der Grund der Absenz ist ungültig.");
        }

        return leaveReason is 0 ? null : leaveReason;
    }

    /// <summary>Setzt oder entfernt (<c>null</c> oder 0) den Grund der Absenz. Nur für Administratoren.</summary>
    public void ChangeReason(int? leaveReason) => LeaveReason = NormalizeReason(leaveReason);

    /// <summary>Ändert Tag und Zeiten der Absenz.</summary>
    public void Change(DateOnly date, TimeOnly? timeFrom, TimeOnly? timeTo)
    {
        if (date == default)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_leave.date_missing", "Der Tag der Absenz fehlt.");
        }

        if ((timeFrom is null) != (timeTo is null))
        {
            throw new BusinessRuleViolationException(
                "employee.staff_leave.time_incomplete",
                "Beginn und Ende der Absenz gehören zusammen: beide angeben oder beide leer lassen (ganzer Tag).");
        }

        if (timeFrom is { } from && timeTo is { } to && from >= to)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_leave.time_order", "Das Ende der Absenz muss nach dem Beginn liegen.");
        }

        Date = date;
        TimeFrom = timeFrom;
        TimeTo = timeTo;
    }
}
