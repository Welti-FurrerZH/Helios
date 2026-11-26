using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Application.Departments;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt den Bereich danach neu (GetDepartment) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Bereich anlegen (Altsystem: Menü Neu > Abteilung, Speichern)
// ---------------------------------------------------------------------------

/// <summary>Legt einen Bereich samt den mitgegebenen Sparten und Standorten an.</summary>
public sealed record CreateDepartment(DepartmentInput Data) : ICommand<Guid>;

public sealed class CreateDepartmentValidator : AbstractValidator<CreateDepartment>
{
    public CreateDepartmentValidator()
    {
        RuleFor(command => command.Data).NotNull().SetValidator(new DepartmentInputValidator());
    }
}

public sealed class CreateDepartmentHandler(
    IDepartmentRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<CreateDepartment, Guid>
{
    public async Task<Result<Guid>> Handle(CreateDepartment command, CancellationToken cancellationToken)
    {
        var permission = DepartmentSupport.EnsurePermission(currentUser, DepartmentPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        try
        {
            var department = Department.Create(DepartmentId.New(), command.Data.ToSettings(), command.Data.ToTexts());

            // Ein neuer Bereich hat noch keine Zeilen: Eine Id in der Eingabe kann nur falsch sein.
            var childError = DepartmentSupport.CheckChildren(department, command.Data, currentUser);
            if (childError is not null)
            {
                return Result.Fail<Guid>(childError);
            }

            DepartmentSupport.ApplyChildren(department, command.Data, clock.UtcNow, DepartmentSupport.ActorName(currentUser));

            await repository.AddAsync(department, cancellationToken);
            return Result.Ok(department.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Bereich ändern (Altsystem: Speichern; Bereich, Sparten und Standorte in einem Zug)
// ---------------------------------------------------------------------------

/// <summary>
/// Ändert den Bereich, seine Texte, Sparten und Standorte. Sparten und Standorte, die in der
/// Eingabe fehlen, werden gelöscht; dafür ist zusätzlich das Löschrecht nötig.
/// </summary>
public sealed record UpdateDepartment(Guid Id, uint ExpectedVersion, DepartmentInput Data) : ICommand;

public sealed class UpdateDepartmentValidator : AbstractValidator<UpdateDepartment>
{
    public UpdateDepartmentValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new DepartmentInputValidator());
    }
}

public sealed class UpdateDepartmentHandler(
    IDepartmentRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateDepartment>
{
    public async Task<Result> Handle(UpdateDepartment command, CancellationToken cancellationToken)
    {
        var permission = DepartmentSupport.EnsurePermission(currentUser, DepartmentPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var department = await repository.GetByIdAsync(DepartmentId.From(command.Id), cancellationToken);
        if (department is null)
        {
            return Result.Fail(DepartmentSupport.DepartmentNotFound(command.Id));
        }

        if (department.Version != command.ExpectedVersion)
        {
            return Result.Fail(DepartmentSupport.ChangedByAnotherUser());
        }

        // Erst prüfen, dann ändern: Eine abgelehnte Eingabe lässt den geladenen Bereich unberührt.
        var childError = DepartmentSupport.CheckChildren(department, command.Data, currentUser);
        if (childError is not null)
        {
            return Result.Fail(childError);
        }

        try
        {
            department.Change(command.Data.ToSettings(), command.Data.ToTexts());
            DepartmentSupport.ApplyChildren(department, command.Data, clock.UtcNow, DepartmentSupport.ActorName(currentUser));

            repository.Update(department);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Bereich löschen (bleibt mit Sparten und Standorten als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteDepartment(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteDepartmentValidator : AbstractValidator<DeleteDepartment>
{
    public DeleteDepartmentValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteDepartmentHandler(
    IDepartmentRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteDepartment>
{
    public async Task<Result> Handle(DeleteDepartment command, CancellationToken cancellationToken)
    {
        var permission = DepartmentSupport.EnsurePermission(currentUser, DepartmentPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var department = await repository.GetByIdAsync(DepartmentId.From(command.Id), cancellationToken);
        if (department is null)
        {
            return Result.Fail(DepartmentSupport.DepartmentNotFound(command.Id));
        }

        if (department.Version != command.ExpectedVersion)
        {
            return Result.Fail(DepartmentSupport.ChangedByAnotherUser());
        }

        // Ein Bereich, in dem noch Firmenbenutzer arbeiten, wird nicht gelöscht. Dasselbe gilt später
        // für Offerten, Aufträge, Rechnungen und Kunden, die auf den Bereich verweisen.
        var memberCount = await repository.CountMembershipsAsync(department.Id, cancellationToken);
        if (memberCount > 0)
        {
            var members = memberCount == 1 ? "einem Firmenbenutzer" : $"{memberCount} Firmenbenutzern";
            return Result.Fail(new ConflictError(
                $"Der Bereich ist noch {members} zugeordnet und kann nicht gelöscht werden. "
                + "Bitte zuerst in der Maske «Firmenbenutzer» einen anderen Bereich zuweisen."));
        }

        department.RemoveAllChildren(clock.UtcNow, DepartmentSupport.ActorName(currentUser));
        repository.Remove(department);
        return Result.Ok();
    }
}
