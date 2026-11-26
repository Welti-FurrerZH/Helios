using Helios.Modules.Employee.Domain.Agencies;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Domain.AgencyEmployees;

/// <summary>
/// Zugriff auf Agenturmitarbeiter. Implementierungen liefern nur Agenturmitarbeiter des aktuellen
/// Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IAgencyEmployeeRepository : IRepository<AgencyEmployee, AgencyEmployeeId>
{
    /// <summary>
    /// Alle nicht gelöschten Agenturmitarbeiter des Mandanten, auch die nicht aktiven, nur zum
    /// Lesen (für Listen). Wer ändert, lädt den Mitarbeiter über <c>GetByIdAsync</c>.
    /// </summary>
    Task<IReadOnlyList<AgencyEmployee>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Agenturmitarbeiter, die am Tag zur Verfügung stehen (der Tag liegt in einem ihrer nicht
    /// gelöschten Zeiträume), nur zum Lesen. Für die Einsatzplanung.
    /// </summary>
    Task<IReadOnlyList<AgencyEmployee>> ListAvailableOnAsync(DateOnly day, CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Agenturmitarbeiter, die auf diese Agentur verweisen.</summary>
    Task<int> CountForAgencyAsync(AgencyId agencyId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Zugriff auf die Zeiträume der Agenturmitarbeiter. Implementierungen liefern nur Zeiträume des
/// aktuellen Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IAgencyEmployeePeriodRepository : IRepository<AgencyEmployeePeriod, AgencyEmployeePeriodId>
{
    /// <summary>Alle Zeiträume eines Agenturmitarbeiters, der jüngste Beginn zuerst.</summary>
    Task<IReadOnlyList<AgencyEmployeePeriod>> ListForEmployeeAsync(
        AgencyEmployeeId agencyEmployeeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Zeiträume aller Agenturmitarbeiter, die mindestens einen Tag mit dem angegebenen Zeitraum
    /// gemeinsam haben (beide Tage eingeschlossen). Für die Einsatzplanung.
    /// </summary>
    Task<IReadOnlyList<AgencyEmployeePeriod>> ListOverlappingAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);
}
