using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.Functions;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Funktion danach neu (GetResourceFunction) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Funktion anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateResourceFunction(
    string Name,
    string? Description,
    int Kind,
    int? Specification,
    int SortOrder,
    bool IsActive,
    Guid? SubstituteFunctionId) : ICommand<Guid>;

public sealed class CreateResourceFunctionValidator : AbstractValidator<CreateResourceFunction>
{
    public CreateResourceFunctionValidator()
    {
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(ResourceFunctionSupport.NameRequiredMessage)
            .MaximumLength(ResourceFunction.NameMaxLength);
        RuleFor(command => command.Description).MaximumLength(ResourceFunction.DescriptionMaxLength);
        RuleFor(command => command.Kind)
            .GreaterThan(0).WithMessage(ResourceFunctionSupport.KindRequiredMessage);
        RuleFor(command => command.Specification)
            .GreaterThan(0).WithMessage(ResourceFunctionSupport.SpecificationInvalidMessage);
        RuleFor(command => command.SortOrder)
            .InclusiveBetween(0, ResourceFunctionSupport.SortOrderMax)
            .WithMessage(ResourceFunctionSupport.SortOrderRangeMessage);
    }
}

public sealed class CreateResourceFunctionHandler(
    IResourceFunctionRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateResourceFunction, Guid>
{
    public async Task<Result<Guid>> Handle(CreateResourceFunction command, CancellationToken cancellationToken)
    {
        var permission = ResourceFunctionSupport.EnsurePermission(currentUser, ResourceFunctionPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var functions = await repository.ListAsync(cancellationToken);

        var duplicate = ResourceFunctionSupport.FindNameConflict(functions, command.Name, command.Kind, null);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        var substitute = ResourceFunctionSupport.CheckSubstitute(functions, command.SubstituteFunctionId);
        if (substitute is not null)
        {
            return Result.Fail<Guid>(substitute);
        }

        try
        {
            var function = ResourceFunction.Create(
                ResourceFunctionId.New(),
                command.Name,
                command.Description,
                command.Kind,
                command.Specification,
                command.SortOrder,

                // «Aktiv» schaltet nur der Administrator; für alle anderen gilt der Vorgabewert.
                AdministratorPermission.ActiveOnCreate(currentUser, command.IsActive),
                ResourceFunctionSupport.ToId(command.SubstituteFunctionId));

            await repository.AddAsync(function, cancellationToken);
            return Result.Ok(function.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Funktion ändern
// ---------------------------------------------------------------------------

public sealed record UpdateResourceFunction(
    Guid Id,
    uint ExpectedVersion,
    string Name,
    string? Description,
    int Kind,
    int? Specification,
    int SortOrder,
    bool IsActive,
    Guid? SubstituteFunctionId) : ICommand;

public sealed class UpdateResourceFunctionValidator : AbstractValidator<UpdateResourceFunction>
{
    public UpdateResourceFunctionValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(ResourceFunctionSupport.NameRequiredMessage)
            .MaximumLength(ResourceFunction.NameMaxLength);
        RuleFor(command => command.Description).MaximumLength(ResourceFunction.DescriptionMaxLength);
        RuleFor(command => command.Kind)
            .GreaterThan(0).WithMessage(ResourceFunctionSupport.KindRequiredMessage);
        RuleFor(command => command.Specification)
            .GreaterThan(0).WithMessage(ResourceFunctionSupport.SpecificationInvalidMessage);
        RuleFor(command => command.SortOrder)
            .InclusiveBetween(0, ResourceFunctionSupport.SortOrderMax)
            .WithMessage(ResourceFunctionSupport.SortOrderRangeMessage);
    }
}

public sealed class UpdateResourceFunctionHandler(
    IResourceFunctionRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateResourceFunction>
{
    public async Task<Result> Handle(UpdateResourceFunction command, CancellationToken cancellationToken)
    {
        var permission = ResourceFunctionSupport.EnsurePermission(currentUser, ResourceFunctionPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var function = await repository.GetByIdAsync(ResourceFunctionId.From(command.Id), cancellationToken);
        if (function is null)
        {
            return Result.Fail(ResourceFunctionSupport.FunctionNotFound(command.Id));
        }

        if (function.Version != command.ExpectedVersion)
        {
            return Result.Fail(ResourceFunctionSupport.ChangedByAnotherUser());
        }

        // «Aktiv» schaltet nur der Administrator.
        var activeDenied = AdministratorPermission.CheckActiveChange(currentUser, function.IsActive, command.IsActive);
        if (activeDenied is not null)
        {
            return Result.Fail(activeDenied);
        }

        var functions = await repository.ListAsync(cancellationToken);

        var duplicate = ResourceFunctionSupport.FindNameConflict(functions, command.Name, command.Kind, function.Id);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        var substitute = ResourceFunctionSupport.CheckSubstitute(functions, command.SubstituteFunctionId);
        if (substitute is not null)
        {
            return Result.Fail(substitute);
        }

        // Wer anderen Funktionen als Ersatzfunktion dient, muss eine Funktion (Art 1) bleiben.
        if (command.Kind != ResourceFunctionKinds.Function
            && function.Kind == ResourceFunctionKinds.Function
            && ResourceFunctionSupport.CountUsesAsSubstitute(functions, function.Id) > 0)
        {
            return Result.Fail(ResourceFunctionSupport.Rule(
                ResourceFunctionSupport.UsedAsSubstituteRule,
                "Die Funktion ist bei anderen Funktionen als Ersatzfunktion eingetragen; ihre Auswahl (Art) kann deshalb nicht geändert werden."));
        }

        try
        {
            function.Change(
                command.Name,
                command.Description,
                command.Kind,
                command.Specification,
                command.SortOrder,
                command.IsActive,
                ResourceFunctionSupport.ToId(command.SubstituteFunctionId));

            repository.Update(function);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Funktion löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteResourceFunction(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteResourceFunctionValidator : AbstractValidator<DeleteResourceFunction>
{
    public DeleteResourceFunctionValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteResourceFunctionHandler(
    IResourceFunctionRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteResourceFunction>
{
    public async Task<Result> Handle(DeleteResourceFunction command, CancellationToken cancellationToken)
    {
        var permission = ResourceFunctionSupport.EnsurePermission(currentUser, ResourceFunctionPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var function = await repository.GetByIdAsync(ResourceFunctionId.From(command.Id), cancellationToken);
        if (function is null)
        {
            return Result.Fail(ResourceFunctionSupport.FunctionNotFound(command.Id));
        }

        if (function.Version != command.ExpectedVersion)
        {
            return Result.Fail(ResourceFunctionSupport.ChangedByAnotherUser());
        }

        // Das Altsystem löschte ohne Prüfung; die Abrechnung fand die Ersatzfunktion dann nicht mehr.
        var functions = await repository.ListAsync(cancellationToken);
        if (ResourceFunctionSupport.CountUsesAsSubstitute(functions, function.Id) > 0)
        {
            return Result.Fail(ResourceFunctionSupport.Rule(
                ResourceFunctionSupport.UsedAsSubstituteRule,
                "Die Funktion ist bei anderen Funktionen als Ersatzfunktion eingetragen und kann deshalb nicht gelöscht werden."));
        }

        // Ein Eintrag, auf den noch verwiesen wird, wird nicht gelöscht.
        // Verweisen können Fahrzeuge und Agenturfahrzeuge (Fahrzeugtyp), Agenturmitarbeiter
        // (Fähigkeit) und Mitarbeiter (Qualifikation).
        var users = ResourceFunctionSupport.DescribeUses(
            await repository.CountVehiclesAsync(function.Id, cancellationToken),
            await repository.CountAgencyVehiclesAsync(function.Id, cancellationToken),
            await repository.CountAgencyEmployeesAsync(function.Id, cancellationToken),
            await repository.CountStaffMembersAsync(function.Id, cancellationToken));
        if (users is not null)
        {
            return Result.Fail(new ConflictError(
                $"Die Funktion ist noch {users.Users} zugeordnet und kann nicht gelöscht werden. "
                + $"Bitte zuerst {users.Remedy}."));
        }

        repository.Remove(function);
        return Result.Ok();
    }
}
