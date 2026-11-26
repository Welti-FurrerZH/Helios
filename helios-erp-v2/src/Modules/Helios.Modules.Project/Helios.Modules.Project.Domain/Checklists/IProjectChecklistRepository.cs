using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Domain.Checklists;

/// <summary>
/// Zugriff auf Projektchecklisten. Implementierungen liefern nur Checklisten des aktuellen
/// Mandanten, jeweils mit allen Punkten (auch den gelöschten).
/// </summary>
public interface IProjectChecklistRepository : IRepository<ProjectChecklist, ProjectChecklistId>
{
    /// <summary>Die Checklisten des Mandanten, nicht verfolgt.</summary>
    /// <param name="includeDeleted">
    /// Auch gelöschte Checklisten liefern: Dossiers, Offerten und Aufträge verweisen weiterhin
    /// darauf und müssen sie beschriften können.
    /// </param>
    /// <param name="cancellationToken">Abbruch der Anfrage.</param>
    Task<IReadOnlyList<ProjectChecklist>> ListAsync(bool includeDeleted = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Eine Checkliste des Mandanten, auch wenn sie gelöscht ist; nicht verfolgt und nur zum Lesen.
    /// </summary>
    Task<ProjectChecklist?> FindIncludingDeletedAsync(ProjectChecklistId id, CancellationToken cancellationToken = default);
}
