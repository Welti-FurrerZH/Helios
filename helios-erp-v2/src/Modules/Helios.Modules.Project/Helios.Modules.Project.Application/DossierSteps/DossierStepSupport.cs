using FluentResults;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Application.DossierSteps;

/// <summary>Ein Schritt mit seinem Punkt und seinem ausgewerteten Zustand.</summary>
internal sealed record EvaluatedStep(
    DossierStep Step,
    DossierChecklistPoint Point,
    ChecklistRunStep Run,
    ChecklistRunStepState State);

internal static class DossierStepSupport
{
    public const string DossierInactiveRule = "project.dossier_step.dossier_inactive";
    public const string StepLockedRule = "project.dossier_step.locked";
    public const string ChecklistDeletedRule = "project.dossier_step.checklist_deleted";
    public const string ChecklistNotForDossierRule = "project.dossier_step.checklist_not_for_dossier";
    public const string ChecklistBranchMismatchRule = "project.dossier_step.checklist_branch_mismatch";
    public const string ChecklistInvalidMessage = "Die Checkliste ist ungültig.";

    /// <summary>Name für Änderungen ohne angemeldeten Benutzer (wie beim Speichern durch die Infrastruktur).</summary>
    private const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static string Actor(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    public static NotFoundError DossierNotFound(Guid id) => new("Dossier", id);

    public static NotFoundError StepNotFound(Guid id) => new("Schritt", id);

    public static NotFoundError OrderLinkNotFound(Guid id) => new("Auftrag im Dossier", id);

    public static NotFoundError ChecklistNotFound(Guid id) => new("Projektcheckliste", id);

    public static ConflictError DossierChangedByAnotherUser() =>
        new("Das Dossier wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static ConflictError StepChangedByAnotherUser() =>
        new("Der Schritt wurde inzwischen von jemand anderem geändert. Bitte den aktuellen Stand laden und die Änderung wiederholen.");

    /// <summary>Ein inaktives Dossier ist nur lesbar (Entwurf 8.4); ein abgeschlossenes bleibt bearbeitbar (R-25).</summary>
    public static BusinessRuleError DossierInactive() =>
        Rule(DossierInactiveRule, "Das Dossier ist inaktiv; seine Checklisten lassen sich nur lesen.");

    /// <summary>F-06: Der Server lehnt «erledigt» an einem gesperrten zwingenden Schritt ab.</summary>
    public static BusinessRuleError StepLocked() =>
        Rule(StepLockedRule, "Der Schritt ist gesperrt: Zuerst muss der vorherige zwingende Schritt erledigt sein.");

    public static BusinessRuleError ChecklistDeleted() =>
        Rule(ChecklistDeletedRule, "Die gewählte Checkliste ist gelöscht und lässt sich nicht mehr zuweisen.");

    /// <summary>
    /// Verbindet die Schritte einer Ebene mit ihren Punkten und wertet die Entscheidungstabelle aus.
    /// Ein Schritt, dessen Punkt fehlt, wird ausgelassen (wie im Original,
    /// <c>xsProjectManager.cs:801-810</c>).
    /// </summary>
    /// <returns>Die Schritte in ihrer Reihenfolge (R-15).</returns>
    public static IReadOnlyList<EvaluatedStep> Evaluate(
        IReadOnlyList<DossierStep> steps,
        IReadOnlyList<DossierChecklistPoint> points)
    {
        var pointsById = points
            .GroupBy(point => point.Id)
            .ToDictionary(group => group.Key, group => group.First());

        var pairs = steps
            .Where(step => pointsById.ContainsKey(step.ChecklistStepId))
            .Select(step => (Step: step, Point: pointsById[step.ChecklistStepId]))
            .ToDictionary(pair => pair.Step.Id.Value);

        var ordered = DossierChecklistRules.InOrder(pairs.Values.Select(pair => new ChecklistRunStep(
            pair.Step.Id.Value,
            pair.Point.SortOrder,
            pair.Point.Id.Value,
            pair.Point.IsRequired,
            pair.Point.IsUserInput,
            pair.Step.IsDone,
            pair.Step.IsNotNeeded)));
        var states = DossierChecklistRules.Evaluate(ordered);

        return ordered
            .Select((run, index) => new EvaluatedStep(pairs[run.StepId].Step, pairs[run.StepId].Point, run, states[index]))
            .ToList();
    }
}
