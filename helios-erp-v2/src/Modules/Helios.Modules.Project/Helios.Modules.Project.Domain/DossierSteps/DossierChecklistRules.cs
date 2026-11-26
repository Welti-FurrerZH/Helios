namespace Helios.Modules.Project.Domain.DossierSteps;

/// <summary>Ein Schritt mit den Angaben seines Checklistenpunktes, wie ihn die Regeln brauchen.</summary>
/// <param name="StepId">Id des Schritts.</param>
/// <param name="SortOrder">Sortierung des Punktes.</param>
/// <param name="ChecklistStepId">Id des Punktes.</param>
/// <param name="IsRequired">Punkt «Zwingend».</param>
/// <param name="IsUserInput">Punkt «Benutzereingabe».</param>
/// <param name="IsDone">Schritt «erledigt».</param>
/// <param name="IsNotNeeded">Schritt «nicht benötigt».</param>
public sealed record ChecklistRunStep(
    Guid StepId,
    int SortOrder,
    Guid ChecklistStepId,
    bool IsRequired,
    bool IsUserInput,
    bool IsDone,
    bool IsNotNeeded);

/// <summary>Ausgewerteter Zustand eines Schritts.</summary>
/// <param name="StepId">Id des Schritts.</param>
/// <param name="CanSetDone">«erledigt» darf gesetzt werden (Abhaken freigegeben).</param>
/// <param name="IsActionEnabled">Die Aktion des Schritts ist nach der Kette freigegeben.</param>
/// <param name="IsInChain">
/// Der Schritt gehört zur Kette: zwingend und nicht «nicht benötigt». Die Oberfläche setzt
/// <c>*</c> vor seine Bezeichnung.
/// </param>
public sealed record ChecklistRunStepState(Guid StepId, bool CanSetDone, bool IsActionEnabled, bool IsInChain);

/// <summary>
/// Entscheidungstabelle der Schritte einer Checkliste (Entwurf «Dossier», Abschnitt 4.2; Altsystem
/// <c>xsProjectManager.RefreshChecklistRows</c> und <c>UpdateCheckState</c>,
/// <c>xsProjectManager.cs:790-926</c>, <c>:1027-1101</c>). Reine Funktionen ohne Datenzugriff.
/// </summary>
/// <remarks>
/// <para>
/// Die Schritte werden in ihrer Reihenfolge durchlaufen. Die «Kette» sind die zwingenden Schritte,
/// die nicht als «nicht benötigt» gekennzeichnet sind:
/// </para>
/// <list type="table">
/// <item><term>nicht zwingend, oder «nicht benötigt»</term><description>Abhaken frei; Aktion frei, wenn nicht «Benutzereingabe» oder wenn erledigt.</description></item>
/// <item><term>zwingend, erster der Kette</term><description>Abhaken und Aktion frei.</description></item>
/// <item><term>zwingend, vorheriger Schritt der Kette erledigt</term><description>Abhaken und Aktion frei.</description></item>
/// <item><term>zwingend, vorheriger Schritt der Kette nicht erledigt</term><description>Abhaken und Aktion gesperrt.</description></item>
/// </list>
/// <para>
/// Im Original war die Sperre nur ein graues Bild (F-06); der Server prüft sie mit <see cref="Evaluate"/>.
/// «erledigt» zurücknehmen und «nicht benötigt» setzen oder zurücknehmen sind immer erlaubt.
/// </para>
/// </remarks>
public static class DossierChecklistRules
{
    /// <summary>
    /// Die Reihenfolge der Schritte (R-15): Sortierung des Punktes, bei gleicher Sortierung die Id
    /// des Punktes (A-Dos-06; im Original unbestimmt), zuletzt die Id des Schritts.
    /// </summary>
    public static IReadOnlyList<ChecklistRunStep> InOrder(IEnumerable<ChecklistRunStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        return steps
            .OrderBy(step => step.SortOrder)
            .ThenBy(step => step.ChecklistStepId)
            .ThenBy(step => step.StepId)
            .ToList();
    }

    /// <summary>Wertet die Entscheidungstabelle für jeden Schritt aus.</summary>
    /// <param name="ordered">Die Schritte einer Checkliste in ihrer Reihenfolge (<see cref="InOrder"/>).</param>
    /// <returns>Je Schritt ein Zustand, in derselben Reihenfolge.</returns>
    public static IReadOnlyList<ChecklistRunStepState> Evaluate(IReadOnlyList<ChecklistRunStep> ordered)
    {
        ArgumentNullException.ThrowIfNull(ordered);

        var states = new List<ChecklistRunStepState>(ordered.Count);
        ChecklistRunStep? previousInChain = null;
        foreach (var step in ordered)
        {
            if (!IsInChain(step))
            {
                states.Add(new ChecklistRunStepState(
                    step.StepId,
                    CanSetDone: true,
                    IsActionEnabled: !step.IsUserInput || step.IsDone,
                    IsInChain: false));
                continue;
            }

            var unlocked = previousInChain is null || previousInChain.IsDone;
            states.Add(new ChecklistRunStepState(step.StepId, unlocked, unlocked, IsInChain: true));
            previousInChain = step;
        }

        return states;
    }

    /// <summary>
    /// Die Schritte, die beim Zurücknehmen von «erledigt» zusätzlich auf «nicht erledigt» gehen: Ist
    /// der Schritt zwingend, alle in der Reihenfolge folgenden zwingenden Schritte, die erledigt sind
    /// (auch solche mit «nicht benötigt», wie im Original: <c>xsProjectManager.cs:1080-1101</c>). Für
    /// einen nicht zwingenden Schritt oder eine unbekannte Id: keine.
    /// </summary>
    /// <param name="ordered">Die Schritte einer Checkliste in ihrer Reihenfolge (<see cref="InOrder"/>).</param>
    /// <param name="stepId">Der Schritt, dessen «erledigt» zurückgenommen wird; er selbst ist nicht im Ergebnis.</param>
    public static IReadOnlyList<Guid> StepsToResetWhenUndone(IReadOnlyList<ChecklistRunStep> ordered, Guid stepId)
    {
        ArgumentNullException.ThrowIfNull(ordered);

        var index = -1;
        for (var position = 0; position < ordered.Count; position++)
        {
            if (ordered[position].StepId == stepId)
            {
                index = position;
                break;
            }
        }

        if (index < 0 || !ordered[index].IsRequired)
        {
            return [];
        }

        return ordered
            .Skip(index + 1)
            .Where(step => step.IsRequired && step.IsDone)
            .Select(step => step.StepId)
            .ToList();
    }

    /// <summary>Zwingend und nicht «nicht benötigt».</summary>
    public static bool IsInChain(ChecklistRunStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return step.IsRequired && !step.IsNotNeeded;
    }
}
