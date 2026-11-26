using Helios.Modules.SystemAdmin.Domain.Departments;

namespace Helios.Modules.SystemAdmin.Application.Departments;

/// <summary>
/// Datenzugriff auf Bereiche. Alle Methoden arbeiten in der Firma der laufenden Anfrage:
/// Bereiche anderer Firmen gelten als nicht vorhanden, logisch gelöschte ebenso (ausser sie
/// werden ausdrücklich verlangt). Ein Bereich wird immer mit allen seinen Sparten und
/// Standorten geladen, auch den gelöschten.
/// </summary>
public interface IDepartmentRepository
{
    /// <summary>Alle Bereiche der Firma, unsortiert, nur zum Lesen.</summary>
    /// <param name="includeDeleted">Auch logisch gelöschte Bereiche liefern (zum Beschriften alter Datensätze).</param>
    Task<IReadOnlyList<Department>> ListAsync(bool includeDeleted = false, CancellationToken cancellationToken = default);

    /// <summary>Lädt einen Bereich zum Ändern; <c>null</c>, wenn es ihn in der Firma nicht gibt.</summary>
    Task<Department?> GetByIdAsync(DepartmentId id, CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Firmenbenutzer dieser Firma, die in diesem Bereich arbeiten.</summary>
    Task<int> CountMembershipsAsync(DepartmentId id, CancellationToken cancellationToken = default);

    Task AddAsync(Department department, CancellationToken cancellationToken = default);

    /// <summary>Meldet einen geladenen Bereich als geändert.</summary>
    void Update(Department department);

    /// <summary>Löscht den Bereich logisch. Die Zeile, ihre Sparten und Standorte bleiben in der Datenbank.</summary>
    void Remove(Department department);
}
