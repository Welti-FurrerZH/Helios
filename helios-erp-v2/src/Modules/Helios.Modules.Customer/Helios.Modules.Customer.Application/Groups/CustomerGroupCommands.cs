using FluentResults;
using FluentValidation;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Customer.Application.Groups;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Gruppe danach neu (GetCustomerGroup) und erhält die gültige Marke.
//
// Hinweis zum Bereich: Das Modul Kunden kennt die Bereiche der Systemverwaltung nicht und
// prüft deshalb nicht, ob es den angegebenen Bereich gibt. Die Maske bietet nur vorhandene
// Bereiche an; ein Verweis auf einen inzwischen gelöschten Bereich bleibt wie im Altsystem stehen.

// ---------------------------------------------------------------------------
// Kundengruppe anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

/// <param name="Name">Name der Gruppe.</param>
/// <param name="TypeNumber">Typ als Nummer; 0 = kein Typ.</param>
/// <param name="Grade">Priorität; darf leer sein.</param>
/// <param name="DepartmentId">Id des Bereichs; leer = kein Bereich.</param>
public sealed record CreateCustomerGroup(string Name, int TypeNumber, string? Grade, Guid? DepartmentId) : ICommand<Guid>;

public sealed class CreateCustomerGroupValidator : AbstractValidator<CreateCustomerGroup>
{
    public CreateCustomerGroupValidator()
    {
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(CustomerGroupSupport.NameRequiredMessage)
            .MaximumLength(CustomerGroup.NameMaxLength);
        RuleFor(command => command.TypeNumber)
            .GreaterThanOrEqualTo(0).WithMessage(CustomerGroupSupport.TypeNotNegativeMessage);
        RuleFor(command => command.Grade).MaximumLength(CustomerGroup.GradeMaxLength);
        RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(CustomerGroupSupport.DepartmentInvalidMessage);
    }
}

public sealed class CreateCustomerGroupHandler(
    ICustomerGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateCustomerGroup, Guid>
{
    public async Task<Result<Guid>> Handle(CreateCustomerGroup command, CancellationToken cancellationToken)
    {
        var permission = CustomerGroupSupport.EnsurePermission(currentUser, CustomerGroupPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var duplicate = await CustomerGroupSupport.FindNameConflictAsync(repository, command.Name, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        try
        {
            var group = CustomerGroup.Create(
                CustomerGroupId.New(), command.Name, command.TypeNumber, command.Grade, command.DepartmentId);

            await repository.AddAsync(group, cancellationToken);
            return Result.Ok(group.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Kundengruppe ändern
// ---------------------------------------------------------------------------

public sealed record UpdateCustomerGroup(
    Guid Id,
    uint ExpectedVersion,
    string Name,
    int TypeNumber,
    string? Grade,
    Guid? DepartmentId) : ICommand;

public sealed class UpdateCustomerGroupValidator : AbstractValidator<UpdateCustomerGroup>
{
    public UpdateCustomerGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(CustomerGroupSupport.NameRequiredMessage)
            .MaximumLength(CustomerGroup.NameMaxLength);
        RuleFor(command => command.TypeNumber)
            .GreaterThanOrEqualTo(0).WithMessage(CustomerGroupSupport.TypeNotNegativeMessage);
        RuleFor(command => command.Grade).MaximumLength(CustomerGroup.GradeMaxLength);
        RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(CustomerGroupSupport.DepartmentInvalidMessage);
    }
}

public sealed class UpdateCustomerGroupHandler(
    ICustomerGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateCustomerGroup>
{
    public async Task<Result> Handle(UpdateCustomerGroup command, CancellationToken cancellationToken)
    {
        var permission = CustomerGroupSupport.EnsurePermission(currentUser, CustomerGroupPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(CustomerGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(CustomerGroupSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(CustomerGroupSupport.ChangedByAnotherUser());
        }

        var duplicate = await CustomerGroupSupport.FindNameConflictAsync(repository, command.Name, group.Id, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        try
        {
            group.Change(command.Name, command.TypeNumber, command.Grade, command.DepartmentId);

            repository.Update(group);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Kundengruppe löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteCustomerGroup(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteCustomerGroupValidator : AbstractValidator<DeleteCustomerGroup>
{
    public DeleteCustomerGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteCustomerGroupHandler(
    ICustomerGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteCustomerGroup>
{
    public async Task<Result> Handle(DeleteCustomerGroup command, CancellationToken cancellationToken)
    {
        var permission = CustomerGroupSupport.EnsurePermission(currentUser, CustomerGroupPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(CustomerGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(CustomerGroupSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(CustomerGroupSupport.ChangedByAnotherUser());
        }

        // Ein Eintrag, auf den noch verwiesen wird, wird nicht gelöscht (Abweichung vom Altsystem,
        // das den Verweis der Kunden stehen liess). Mitarbeiter-Teams, die auf die Gruppe verweisen,
        // behalten ihren Verweis, bis es ihre Maske gibt.
        var useCount = await repository.CountCustomersAsync(group.Id, cancellationToken);
        if (useCount > 0)
        {
            var users = useCount == 1 ? "einem Kunden" : $"{useCount} Kunden";
            return Result.Fail(new ConflictError(
                $"Die Kundengruppe ist noch {users} zugeordnet und kann nicht gelöscht werden. "
                + "Bitte zuerst in der Maske «Kunde» eine andere Gruppe zuweisen."));
        }

        repository.Remove(group);
        return Result.Ok();
    }
}
