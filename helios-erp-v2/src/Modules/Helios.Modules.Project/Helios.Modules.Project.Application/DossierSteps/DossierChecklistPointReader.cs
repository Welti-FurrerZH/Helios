using Helios.Modules.Project.Domain.Checklists;

namespace Helios.Modules.Project.Application.DossierSteps;

/// <summary>Ein Punkt einer Projektcheckliste, wie die Schritte ihn brauchen.</summary>
/// <param name="Id">Id des Punktes.</param>
/// <param name="ChecklistId">Checkliste, zu der der Punkt gehört.</param>
/// <param name="IsDeleted">Der Punkt ist aus der Checkliste entfernt.</param>
public sealed record DossierChecklistPoint(
    ProjectChecklistStepId Id,
    ProjectChecklistId ChecklistId,
    int SortOrder,
    string Name,
    bool IsRequired,
    bool IsUserInput,
    int ContextType,
    int ReferenceContextType,
    Guid? TextDocumentId,
    bool IsDeleted);

/// <summary>
/// Liest die Punkte, auf die Schritte verweisen, auch gelöschte Punkte und Punkte gelöschter
/// Checklisten (R-14: Bezeichnung und Verhalten eines Schritts kommen bei jeder Anzeige vom Punkt).
/// </summary>
public interface IDossierChecklistPointReader
{
    /// <summary>
    /// Die Punkte mit diesen Ids aus Checklisten des aktuellen Mandanten, in einer Abfrage.
    /// Unbekannte Ids fehlen im Ergebnis.
    /// </summary>
    Task<IReadOnlyList<DossierChecklistPoint>> FindAsync(
        IReadOnlyCollection<ProjectChecklistStepId> ids,
        CancellationToken cancellationToken = default);
}
