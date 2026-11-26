using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Domain.Agencies;

/// <summary>
/// Zugriff auf Agenturen. Implementierungen liefern nur Agenturen des aktuellen Mandanten, die
/// nicht gelöscht sind.
/// </summary>
public interface IAgencyRepository : IRepository<Agency, AgencyId>
{
    /// <summary>Alle nicht gelöschten Agenturen des Mandanten, auch die nicht aktiven und die aller Bereiche.</summary>
    Task<IReadOnlyList<Agency>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Einträge der Maske «Agenturmitarbeiter», die auf diese Agentur verweisen.</summary>
    Task<int> CountAgencyEmployeesAsync(AgencyId id, CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Einträge der Maske «Agenturfahrzeug», die auf diese Agentur verweisen.</summary>
    Task<int> CountAgencyVehiclesAsync(AgencyId id, CancellationToken cancellationToken = default);
}
