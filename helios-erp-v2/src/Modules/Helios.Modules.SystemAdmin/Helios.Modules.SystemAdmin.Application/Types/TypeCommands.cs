using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Application.Types;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt den Typ danach neu (GetTypeGroup) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Typ anlegen (Altsystem: Menü Neu > Typ, Speichern)
// ---------------------------------------------------------------------------

/// <summary>Legt einen Typ ohne Werte an. Seinen festen Schlüssel vergibt das System.</summary>
public sealed record CreateTypeGroup(string Name) : ICommand<Guid>;

public sealed class CreateTypeGroupValidator : AbstractValidator<CreateTypeGroup>
{
    public CreateTypeGroupValidator()
    {
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(TypeRules.NameRequiredMessage)
            .MaximumLength(TypeGroup.NameMaxLength);
    }
}

public sealed class CreateTypeGroupHandler(
    ITypeGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateTypeGroup, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTypeGroup command, CancellationToken cancellationToken)
    {
        var permission = TypeSupport.EnsurePermission(currentUser, TypePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var duplicate = await TypeSupport.FindNameConflictAsync(repository, command.Name, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        try
        {
            var key = await repository.NextKeyAsync(cancellationToken);
            var group = TypeGroup.Create(TypeGroupId.New(), key, command.Name);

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
// Typ ändern (nur die Beschreibung; der Schlüssel bleibt)
// ---------------------------------------------------------------------------

public sealed record UpdateTypeGroup(Guid Id, uint ExpectedVersion, string Name) : ICommand;

public sealed class UpdateTypeGroupValidator : AbstractValidator<UpdateTypeGroup>
{
    public UpdateTypeGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(TypeRules.NameRequiredMessage)
            .MaximumLength(TypeGroup.NameMaxLength);
    }
}

public sealed class UpdateTypeGroupHandler(
    ITypeGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateTypeGroup>
{
    public async Task<Result> Handle(UpdateTypeGroup command, CancellationToken cancellationToken)
    {
        var permission = TypeSupport.EnsurePermission(currentUser, TypePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TypeGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TypeSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(TypeSupport.ChangedByAnotherUser("Der Typ"));
        }

        var duplicate = await TypeSupport.FindNameConflictAsync(repository, command.Name, group.Id, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        try
        {
            group.Rename(command.Name);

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
// Typ löschen (bleibt mit seinen Werten als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteTypeGroup(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteTypeGroupValidator : AbstractValidator<DeleteTypeGroup>
{
    public DeleteTypeGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteTypeGroupHandler(
    ITypeGroupRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteTypeGroup>
{
    public async Task<Result> Handle(DeleteTypeGroup command, CancellationToken cancellationToken)
    {
        var permission = TypeSupport.EnsurePermission(currentUser, TypePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TypeGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TypeSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(TypeSupport.ChangedByAnotherUser("Der Typ"));
        }

        group.RemoveAllValues(clock.UtcNow, TypeSupport.ActorName(currentUser));
        repository.Remove(group);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Wert hinzufügen (Altsystem: Menü Neu > Wert)
// ---------------------------------------------------------------------------

/// <param name="Number">
/// Nummer des Werts im Typ; ohne Angabe die nächste freie (Altsystem: höchste Nummer plus 1).
/// </param>
public sealed record AddTypeValue(
    Guid GroupId,
    int? Number,
    string Name,
    string? Abbreviation) : ICommand<Guid>;

public sealed class AddTypeValueValidator : AbstractValidator<AddTypeValue>
{
    public AddTypeValueValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.Number)
            .GreaterThanOrEqualTo(0).WithMessage(TypeRules.NumberNotNegativeMessage);
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(TypeRules.NameRequiredMessage)
            .MaximumLength(TypeValue.NameMaxLength);
        RuleFor(command => command.Abbreviation).MaximumLength(TypeValue.AbbreviationMaxLength);
    }
}

public sealed class AddTypeValueHandler(
    ITypeGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<AddTypeValue, Guid>
{
    public async Task<Result<Guid>> Handle(AddTypeValue command, CancellationToken cancellationToken)
    {
        var permission = TypeSupport.EnsurePermission(currentUser, TypePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TypeGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail<Guid>(TypeSupport.GroupNotFound(command.GroupId));
        }

        try
        {
            var value = group.AddValue(
                TypeValueId.New(),
                command.Number ?? group.NextNumber(),
                command.Name,
                command.Abbreviation);

            repository.Update(group);
            return Result.Ok(value.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Wert ändern (Beschreibung und Abkürzung; die Nummer bleibt)
// ---------------------------------------------------------------------------

public sealed record UpdateTypeValue(
    Guid GroupId,
    Guid ValueId,
    uint ExpectedVersion,
    string Name,
    string? Abbreviation) : ICommand;

public sealed class UpdateTypeValueValidator : AbstractValidator<UpdateTypeValue>
{
    public UpdateTypeValueValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.ValueId).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(TypeRules.NameRequiredMessage)
            .MaximumLength(TypeValue.NameMaxLength);
        RuleFor(command => command.Abbreviation).MaximumLength(TypeValue.AbbreviationMaxLength);
    }
}

public sealed class UpdateTypeValueHandler(
    ITypeGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateTypeValue>
{
    public async Task<Result> Handle(UpdateTypeValue command, CancellationToken cancellationToken)
    {
        var permission = TypeSupport.EnsurePermission(currentUser, TypePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TypeGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TypeSupport.GroupNotFound(command.GroupId));
        }

        var valueId = TypeValueId.From(command.ValueId);
        var existing = group.ActiveValues.FirstOrDefault(value => value.Id == valueId);
        if (existing is null)
        {
            return Result.Fail(TypeSupport.ValueNotFound(command.ValueId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(TypeSupport.ChangedByAnotherUser("Der Wert"));
        }

        try
        {
            group.ChangeValue(valueId, command.Name, command.Abbreviation);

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
// Wert löschen (bleibt als Historie erhalten, seine Nummer bleibt belegt)
// ---------------------------------------------------------------------------

public sealed record DeleteTypeValue(Guid GroupId, Guid ValueId, uint ExpectedVersion) : ICommand;

public sealed class DeleteTypeValueValidator : AbstractValidator<DeleteTypeValue>
{
    public DeleteTypeValueValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.ValueId).NotEmpty();
    }
}

public sealed class DeleteTypeValueHandler(
    ITypeGroupRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteTypeValue>
{
    public async Task<Result> Handle(DeleteTypeValue command, CancellationToken cancellationToken)
    {
        var permission = TypeSupport.EnsurePermission(currentUser, TypePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TypeGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TypeSupport.GroupNotFound(command.GroupId));
        }

        var valueId = TypeValueId.From(command.ValueId);
        var existing = group.ActiveValues.FirstOrDefault(value => value.Id == valueId);
        if (existing is null)
        {
            return Result.Fail(TypeSupport.ValueNotFound(command.ValueId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(TypeSupport.ChangedByAnotherUser("Der Wert"));
        }

        group.RemoveValue(valueId, clock.UtcNow, TypeSupport.ActorName(currentUser));
        repository.Update(group);
        return Result.Ok();
    }
}
