using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Application.Checklists;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Checkliste danach neu (GetProjectChecklist) und erhält die gültige Marke.
//
// Hinweis zu Bereich und Sparte: Das Modul Dossiers kennt die Bereiche der Systemverwaltung
// nicht und prüft deshalb nicht, ob es Bereich und Sparte gibt. Die Maske bietet nur vorhandene
// an; ein Verweis auf einen inzwischen gelöschten Bereich bleibt wie im Altsystem stehen.

// ---------------------------------------------------------------------------
// Checkliste anlegen (Altsystem: Menü Neu, Neu in der Liste «Details», Speichern)
// ---------------------------------------------------------------------------

/// <param name="Steps">Die Punkte der Checkliste.</param>
public sealed record CreateProjectChecklist(
    string Name,
    Guid? DepartmentId,
    Guid? BranchId,
    bool IsProject,
    bool IsSerialInvoice,
    bool IsPreliminaryPayment,
    IReadOnlyList<ProjectChecklistStepInput> Steps) : ICommand<Guid>, IProjectChecklistInput;

public sealed class CreateProjectChecklistValidator : AbstractValidator<CreateProjectChecklist>
{
    public CreateProjectChecklistValidator()
    {
        ProjectChecklistSupport.AddRules(this);
    }
}

public sealed class CreateProjectChecklistHandler(
    IProjectChecklistRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateProjectChecklist, Guid>
{
    public async Task<Result<Guid>> Handle(CreateProjectChecklist command, CancellationToken cancellationToken)
    {
        var permission = ProjectChecklistSupport.EnsurePermission(currentUser, ProjectChecklistPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var conflict = await ProjectChecklistSupport.FindConflictAsync(repository, command, null, cancellationToken);
        if (conflict is not null)
        {
            return Result.Fail<Guid>(conflict);
        }

        try
        {
            var checklist = ProjectChecklist.Create(
                ProjectChecklistId.New(),
                ProjectChecklistSupport.ToSettings(command),
                ProjectChecklistSupport.ToSteps(command));

            await repository.AddAsync(checklist, cancellationToken);
            return Result.Ok(checklist.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Checkliste ändern, samt ihren Punkten
// ---------------------------------------------------------------------------

/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Eingaben beruhen.</param>
/// <param name="Steps">
/// Alle Punkte, die die Checkliste danach hat: mit Id = ändern, ohne Id = neu; ein nicht
/// genannter Punkt wird gelöscht.
/// </param>
public sealed record UpdateProjectChecklist(
    Guid Id,
    uint ExpectedVersion,
    string Name,
    Guid? DepartmentId,
    Guid? BranchId,
    bool IsProject,
    bool IsSerialInvoice,
    bool IsPreliminaryPayment,
    IReadOnlyList<ProjectChecklistStepInput> Steps) : ICommand, IProjectChecklistInput;

public sealed class UpdateProjectChecklistValidator : AbstractValidator<UpdateProjectChecklist>
{
    public UpdateProjectChecklistValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        ProjectChecklistSupport.AddRules(this);
    }
}

public sealed class UpdateProjectChecklistHandler(
    IProjectChecklistRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateProjectChecklist>
{
    public async Task<Result> Handle(UpdateProjectChecklist command, CancellationToken cancellationToken)
    {
        var permission = ProjectChecklistSupport.EnsurePermission(currentUser, ProjectChecklistPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var checklist = await repository.GetByIdAsync(ProjectChecklistId.From(command.Id), cancellationToken);
        if (checklist is null)
        {
            return Result.Fail(ProjectChecklistSupport.ChecklistNotFound(command.Id));
        }

        if (checklist.Version != command.ExpectedVersion)
        {
            return Result.Fail(ProjectChecklistSupport.ChangedByAnotherUser());
        }

        var conflict = await ProjectChecklistSupport.FindConflictAsync(repository, command, checklist.Id, cancellationToken);
        if (conflict is not null)
        {
            return Result.Fail(conflict);
        }

        try
        {
            // Ein nicht mehr genannter Punkt wird nur als gelöscht markiert: Schritte bestehender
            // Dossiers verweisen auf ihn und bleiben damit beschriftet (wie im Altsystem).
            checklist.Change(
                ProjectChecklistSupport.ToSettings(command),
                ProjectChecklistSupport.ToSteps(command),
                clock.UtcNow,
                ProjectChecklistSupport.Actor(currentUser));

            repository.Update(checklist);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Checkliste löschen (die Zeile bleibt mit ihren Punkten als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteProjectChecklist(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteProjectChecklistValidator : AbstractValidator<DeleteProjectChecklist>
{
    public DeleteProjectChecklistValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteProjectChecklistHandler(
    IProjectChecklistRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteProjectChecklist>
{
    public async Task<Result> Handle(DeleteProjectChecklist command, CancellationToken cancellationToken)
    {
        var permission = ProjectChecklistSupport.EnsurePermission(currentUser, ProjectChecklistPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var checklist = await repository.GetByIdAsync(ProjectChecklistId.From(command.Id), cancellationToken);
        if (checklist is null)
        {
            return Result.Fail(ProjectChecklistSupport.ChecklistNotFound(command.Id));
        }

        if (checklist.Version != command.ExpectedVersion)
        {
            return Result.Fail(ProjectChecklistSupport.ChangedByAnotherUser());
        }

        // Hinweis: Dossiers, Offerten und Aufträge, die auf die Checkliste verweisen, behalten ihren
        // Verweis und ihre Schritte (wie im Altsystem); die gelöschte Checkliste steht nur nicht
        // mehr zur Auswahl. Sobald die Maske «Dossier» gebaut ist, kann hier eine Warnung bei
        // verwendenden Dossiers dazukommen.
        repository.Remove(checklist);
        return Result.Ok();
    }
}
