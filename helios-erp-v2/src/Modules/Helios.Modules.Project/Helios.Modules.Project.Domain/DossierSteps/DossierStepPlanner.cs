using Helios.Modules.Project.Domain.Checklists;

namespace Helios.Modules.Project.Domain.DossierSteps;

/// <summary>Ein bestehender, nicht gelöschter Schritt einer Ebene (Dossier oder ein Auftrag).</summary>
/// <param name="StepId">Id des Schritts.</param>
/// <param name="ChecklistStepId">Punkt, auf den der Schritt verweist.</param>
/// <param name="IsMarked">Der Schritt ist «erledigt» oder «nicht benötigt».</param>
public sealed record PlannedExistingStep(DossierStepId StepId, ProjectChecklistStepId ChecklistStepId, bool IsMarked);

/// <summary>Ein Punkt der Checkliste, die der Ebene zugewiesen wird.</summary>
/// <param name="ChecklistStepId">Id des Punktes.</param>
/// <param name="IsDeleted">Der Punkt ist aus der Checkliste entfernt.</param>
public sealed record PlannedChecklistPoint(ProjectChecklistStepId ChecklistStepId, bool IsDeleted);

/// <summary>Was sich an den Schritten einer Ebene ändert.</summary>
/// <param name="StepsToRemove">Schritte, die gelöscht werden (Soft Delete).</param>
/// <param name="PointsToAdd">Punkte, für die ein neuer Schritt entsteht, in der Reihenfolge der Checkliste.</param>
public sealed record DossierStepPlan(IReadOnlyList<DossierStepId> StepsToRemove, IReadOnlyList<ProjectChecklistStepId> PointsToAdd)
{
    /// <summary><c>true</c>, wenn sich nichts ändert.</summary>
    public bool IsEmpty => StepsToRemove.Count == 0 && PointsToAdd.Count == 0;
}

/// <summary>
/// Schritte einer Ebene beim Zuweisen einer Checkliste (Regeln R-12 bis R-14 des Entwurfs «Dossier»;
/// Altsystem <c>usp_PROJ_InitNewProjectDetailStep.sql:198-263</c>). Reine Funktion ohne Datenzugriff.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Je nicht gelöschtem Punkt der Checkliste gibt es danach genau einen Schritt; Punkte, zu denen
/// es auf dieser Ebene schon einen Schritt gibt, werden ausgelassen (R-12, keine Doppel).
/// </item>
/// <item>
/// Schritte, deren Punkt nicht zu dieser Checkliste gehört, werden gelöscht. Beim Wechsel auf eine
/// andere Checkliste sind das alle bisherigen (R-13); ohne Checkliste werden alle gelöscht.
/// </item>
/// <item>
/// Wird dieselbe Checkliste erneut angewendet, bleiben die bestehenden Schritte mit ihren
/// Kennzeichen erhalten, auch der eines inzwischen gelöschten Punktes (R-14); hinzu kommen nur
/// Schritte für Punkte, die seither neu sind. Derselbe Aufruf ein zweites Mal ändert nichts.
/// Das Original löschte in diesem Fall alle Schritte der Ebene und legte sie unmarkiert neu an.
/// </item>
/// <item>
/// Verweisen mehrere Schritte auf denselben Punkt (nur aus Altdaten denkbar), bleibt einer: der
/// erste gekennzeichnete, sonst der erste; die übrigen werden gelöscht.
/// </item>
/// </list>
/// </remarks>
public static class DossierStepPlanner
{
    /// <param name="existing">Die nicht gelöschten Schritte der Ebene.</param>
    /// <param name="points">
    /// Alle Punkte der zugewiesenen Checkliste, auch die gelöschten, in ihrer Reihenfolge; leer, wenn
    /// der Ebene keine Checkliste mehr zugewiesen ist.
    /// </param>
    public static DossierStepPlan Plan(IEnumerable<PlannedExistingStep> existing, IEnumerable<PlannedChecklistPoint> points)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(points);

        var pointList = points.ToList();
        var pointsOfChecklist = pointList.Select(point => point.ChecklistStepId).ToHashSet();

        // Je Punkt bleibt höchstens ein Schritt: der erste gekennzeichnete, sonst der erste.
        var kept = new Dictionary<ProjectChecklistStepId, PlannedExistingStep>();
        var remove = new List<DossierStepId>();
        foreach (var step in existing)
        {
            if (!pointsOfChecklist.Contains(step.ChecklistStepId))
            {
                remove.Add(step.StepId);
                continue;
            }

            if (!kept.TryGetValue(step.ChecklistStepId, out var other))
            {
                kept.Add(step.ChecklistStepId, step);
                continue;
            }

            if (step.IsMarked && !other.IsMarked)
            {
                kept[step.ChecklistStepId] = step;
                remove.Add(other.StepId);
            }
            else
            {
                remove.Add(step.StepId);
            }
        }

        var add = pointList
            .Where(point => !point.IsDeleted && !kept.ContainsKey(point.ChecklistStepId))
            .Select(point => point.ChecklistStepId)
            .Distinct()
            .ToList();

        return new DossierStepPlan(remove, add);
    }
}
