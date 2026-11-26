using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Domain.Employees;

/// <summary>
/// Zugriff auf Mitarbeiter. Implementierungen liefern nur Mitarbeiter des aktuellen Mandanten, die
/// nicht gelöscht sind, jeweils mit Führerscheinen, Bewilligungen und Qualifikationen.
/// </summary>
public interface IStaffMemberRepository : IRepository<StaffMember, StaffMemberId>
{
    /// <summary>Alle nicht gelöschten Mitarbeiter des Mandanten, auch die nicht aktiven.</summary>
    Task<IReadOnlyList<StaffMember>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Zugriff auf Absenzen von Mitarbeitern. Implementierungen liefern nur Absenzen des aktuellen
/// Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IStaffLeaveRepository : IRepository<StaffLeave, StaffLeaveId>
{
    /// <summary>Absenzen eines Mitarbeiters im Zeitraum (beide Tage eingeschlossen), nach Tag und Beginn.</summary>
    Task<IReadOnlyList<StaffLeave>> ListForStaffMemberAsync(
        StaffMemberId staffMemberId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Absenzen aller Mitarbeiter im Zeitraum (beide Tage eingeschlossen). Für Einsatzplanung und
    /// Dashboard.
    /// </summary>
    Task<IReadOnlyList<StaffLeave>> ListInRangeAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);
}
