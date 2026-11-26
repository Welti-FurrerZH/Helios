using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Domain.Functions;

/// <summary>
/// Zugriff auf Ressourcen-Funktionen. Implementierungen liefern nur Funktionen des aktuellen
/// Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IResourceFunctionRepository : IRepository<ResourceFunction, ResourceFunctionId>
{
    /// <summary>Alle nicht gelöschten Funktionen des Mandanten, auch die nicht aktiven.</summary>
    Task<IReadOnlyList<ResourceFunction>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Einträge der Maske «Fahrzeug», die auf diesen Eintrag verweisen.</summary>
    Task<int> CountVehiclesAsync(ResourceFunctionId id, CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Einträge der Maske «Agenturfahrzeug», die auf diesen Eintrag als Fahrzeugtyp verweisen.</summary>
    Task<int> CountAgencyVehiclesAsync(ResourceFunctionId id, CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Einträge der Maske «Agenturmitarbeiter», die auf diesen Eintrag als Fähigkeit verweisen.</summary>
    Task<int> CountAgencyEmployeesAsync(ResourceFunctionId id, CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Einträge der Maske «Mitarbeiter», die diesen Eintrag als Qualifikation führen.</summary>
    Task<int> CountStaffMembersAsync(ResourceFunctionId id, CancellationToken cancellationToken = default);
}
