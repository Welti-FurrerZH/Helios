using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Application.DossierSteps;

// Hinweis zu den Rückgabewerten: Die Versionsmarken ändern sich erst beim Speichern nach dem
// Handler. Die Befehle geben deshalb nichts zurück; die Oberfläche lädt danach das Dossier bzw.
// die Ebene neu (ListDossierSteps) und erhält die gültigen Marken.

// ---------------------------------------------------------------------------
// Dossier-Checkliste zuweisen oder wechseln (Altsystem: «…» neben «Checkliste», PM:2021-2088)
// ---------------------------------------------------------------------------

/// <param name="DossierId">Das Dossier.</param>
/// <param name="ExpectedVersion">Versionsmarke des Dossiers, auf dem die Auswahl beruht.</param>
/// <param name="ChecklistId">Die neue Dossier-Checkliste; <c>null</c> = keine Checkliste (entfernt die Schritte).</param>
public sealed record AssignDossierChecklist(Guid DossierId, uint ExpectedVersion, Guid? ChecklistId) : ICommand;

public sealed class AssignDossierChecklistValidator : AbstractValidator<AssignDossierChecklist>
{
    public AssignDossierChecklistValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.ChecklistId)
            .Must(id => id != Guid.Empty).WithMessage(DossierStepSupport.ChecklistInvalidMessage);
    }
}

/// <summary>
/// Weist dem Dossier eine Checkliste zu (R-10 bis R-13): zur Auswahl stehen nicht gelöschte
/// Checklisten mit «Projekt» und der Sparte des Dossiers. Die Schritte der bisherigen Checkliste
/// werden gelöscht, je nicht gelöschtem Punkt der neuen entsteht einer; dieselbe Checkliste erneut
/// ändert nichts. Die Schritte der Aufträge bleiben unberührt (F-04, A-Dos-05).
/// </summary>
public sealed class AssignDossierChecklistHandler(
    IDossierRepository dossiers,
    IProjectChecklistRepository checklists,
    IDossierStepService stepService,
    ICurrentUser currentUser)
    : ICommandHandler<AssignDossierChecklist>
{
    public async Task<Result> Handle(AssignDossierChecklist command, CancellationToken cancellationToken)
    {
        var permission = DossierStepSupport.EnsurePermission(currentUser, DossierPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var dossier = await dossiers.GetByIdAsync(DossierId.From(command.DossierId), cancellationToken);
        if (dossier is null)
        {
            return Result.Fail(DossierStepSupport.DossierNotFound(command.DossierId));
        }

        if (dossier.Version != command.ExpectedVersion)
        {
            return Result.Fail(DossierStepSupport.DossierChangedByAnotherUser());
        }

        if (!dossier.IsActive)
        {
            return Result.Fail(DossierStepSupport.DossierInactive());
        }

        // R-13: Dieselbe Checkliste erneut wählen ändert nichts (PM:2046-2049).
        if (dossier.ChecklistId == command.ChecklistId)
        {
            return Result.Ok();
        }

        if (command.ChecklistId is { } checklistId)
        {
            var rejected = await CheckChecklistAsync(dossier, checklistId, cancellationToken);
            if (rejected is not null)
            {
                return Result.Fail(rejected);
            }
        }

        try
        {
            dossier.AssignChecklist(command.ChecklistId);
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        dossiers.Update(dossier);
        return await stepService.ResetAsync(dossier.Id, null, command.ChecklistId, cancellationToken);
    }

    /// <summary>R-11: nicht gelöscht, «Projekt», Sparte des Dossiers (PM:2025).</summary>
    private async Task<IError?> CheckChecklistAsync(Dossier dossier, Guid checklistId, CancellationToken cancellationToken)
    {
        var checklist = await checklists.FindIncludingDeletedAsync(ProjectChecklistId.From(checklistId), cancellationToken);
        if (checklist is null)
        {
            return DossierStepSupport.ChecklistNotFound(checklistId);
        }

        if (checklist.IsDeleted)
        {
            return DossierStepSupport.ChecklistDeleted();
        }

        if (!checklist.IsProject)
        {
            return DossierStepSupport.Rule(
                DossierStepSupport.ChecklistNotForDossierRule,
                "Als Dossier-Checkliste lässt sich nur eine Checkliste mit «Projekt» wählen.");
        }

        if (checklist.BranchId != dossier.BranchId)
        {
            return DossierStepSupport.Rule(
                DossierStepSupport.ChecklistBranchMismatchRule,
                "Die Checkliste gehört nicht zur Sparte des Dossiers.");
        }

        return null;
    }
}

// ---------------------------------------------------------------------------
// Schritt «erledigt» setzen oder zurücknehmen (Altsystem: Spalte «erledigt», PM:1027-1132)
// ---------------------------------------------------------------------------

/// <param name="DossierId">Das Dossier, zu dem der Schritt gehören muss.</param>
/// <param name="StepId">Der angeklickte Schritt.</param>
/// <param name="ExpectedVersion">Versionsmarke des angeklickten Schritts.</param>
/// <param name="Value"><c>true</c> = erledigt, <c>false</c> = zurücknehmen.</param>
public sealed record SetDossierStepDone(Guid DossierId, Guid StepId, uint ExpectedVersion, bool Value) : ICommand;

public sealed class SetDossierStepDoneValidator : AbstractValidator<SetDossierStepDone>
{
    public SetDossierStepDoneValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.StepId).NotEmpty();
    }
}

/// <summary>
/// «erledigt» setzen nur, wenn der Schritt nach der Entscheidungstabelle freigegeben ist (F-06,
/// A-Dos-03). Zurücknehmen eines zwingenden Schritts setzt die folgenden zwingenden Schritte mit
/// zurück. Jede Änderung hält Benutzer und Zeit am Schritt fest. Ein inaktives Dossier ist nur
/// lesbar; ein abgeschlossenes bleibt bearbeitbar (R-25).
/// </summary>
public sealed class SetDossierStepDoneHandler(
    IDossierRepository dossiers,
    IDossierStepRepository steps,
    IDossierChecklistPointReader points,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<SetDossierStepDone>
{
    public async Task<Result> Handle(SetDossierStepDone command, CancellationToken cancellationToken)
    {
        var loaded = await StepCommandSupport.LoadAsync(
            dossiers, steps, currentUser, command.DossierId, command.StepId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var (dossier, step) = loaded.Value;
        if (step.IsDone == command.Value)
        {
            return Result.Ok();
        }

        var level = await steps.ListAsync(dossier.Id, step.DossierOrderId, cancellationToken);
        var target = level.FirstOrDefault(entry => entry.Id == step.Id) ?? step;
        var evaluated = DossierStepSupport.Evaluate(
            level,
            await points.FindAsync(level.Select(entry => entry.ChecklistStepId).Distinct().ToList(), cancellationToken));
        var current = evaluated.FirstOrDefault(entry => entry.Step.Id == target.Id);

        var now = clock.UtcNow;
        var actor = DossierStepSupport.Actor(currentUser);
        try
        {
            if (command.Value)
            {
                if (current is { State.CanSetDone: false })
                {
                    return Result.Fail(DossierStepSupport.StepLocked());
                }

                target.SetDone(true, now, actor);
                steps.Update(target);
                return Result.Ok();
            }

            IReadOnlySet<Guid> reset = current is null
                ? new HashSet<Guid>()
                : DossierChecklistRules.StepsToResetWhenUndone(evaluated.Select(entry => entry.Run).ToList(), target.Id.Value).ToHashSet();

            target.SetDone(false, now, actor);
            steps.Update(target);
            foreach (var following in level.Where(entry => reset.Contains(entry.Id.Value)))
            {
                following.SetDone(false, now, actor);
                steps.Update(following);
            }

            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Schritt «nicht benötigt» setzen oder zurücknehmen (Altsystem: Spalte «n.b.», PM:978-1025)
// ---------------------------------------------------------------------------

/// <param name="DossierId">Das Dossier, zu dem der Schritt gehören muss.</param>
/// <param name="StepId">Der angeklickte Schritt.</param>
/// <param name="ExpectedVersion">Versionsmarke des angeklickten Schritts.</param>
/// <param name="Value"><c>true</c> = nicht benötigt, <c>false</c> = zurücknehmen.</param>
public sealed record SetDossierStepNotNeeded(Guid DossierId, Guid StepId, uint ExpectedVersion, bool Value) : ICommand;

public sealed class SetDossierStepNotNeededValidator : AbstractValidator<SetDossierStepNotNeeded>
{
    public SetDossierStepNotNeededValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.StepId).NotEmpty();
    }
}

/// <summary>
/// Setzt nur dieses Kennzeichen; ein zwingender Schritt verlässt damit die Kette bzw. kehrt zurück
/// (4.2). Immer erlaubt, solange das Dossier aktiv ist und der Benutzer ändern darf.
/// </summary>
public sealed class SetDossierStepNotNeededHandler(
    IDossierRepository dossiers,
    IDossierStepRepository steps,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<SetDossierStepNotNeeded>
{
    public async Task<Result> Handle(SetDossierStepNotNeeded command, CancellationToken cancellationToken)
    {
        var loaded = await StepCommandSupport.LoadAsync(
            dossiers, steps, currentUser, command.DossierId, command.StepId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var (_, step) = loaded.Value;
        try
        {
            step.SetNotNeeded(command.Value, clock.UtcNow, DossierStepSupport.Actor(currentUser));
            steps.Update(step);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Was beide Befehle an einem Schritt zuerst prüfen.</summary>
internal static class StepCommandSupport
{
    /// <summary>Recht, Dossier (vorhanden, aktiv), Schritt (gehört zum Dossier) und Versionsmarke des Schritts.</summary>
    public static async Task<Result<(Dossier Dossier, DossierStep Step)>> LoadAsync(
        IDossierRepository dossiers,
        IDossierStepRepository steps,
        ICurrentUser currentUser,
        Guid dossierId,
        Guid stepId,
        uint expectedVersion,
        CancellationToken cancellationToken)
    {
        var permission = DossierStepSupport.EnsurePermission(currentUser, DossierPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var dossier = await dossiers.GetByIdAsync(DossierId.From(dossierId), cancellationToken);
        if (dossier is null)
        {
            return Result.Fail(DossierStepSupport.DossierNotFound(dossierId));
        }

        var step = await steps.GetByIdAsync(DossierStepId.From(stepId), cancellationToken);
        if (step is null || step.DossierId != dossier.Id)
        {
            return Result.Fail(DossierStepSupport.StepNotFound(stepId));
        }

        if (!dossier.IsActive)
        {
            return Result.Fail(DossierStepSupport.DossierInactive());
        }

        if (step.Version != expectedVersion)
        {
            return Result.Fail(DossierStepSupport.StepChangedByAnotherUser());
        }

        return Result.Ok((dossier, step));
    }
}
