using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Application.Groups;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Gruppe danach neu (GetItemGroup) und erhält die gültige Marke.
//
// Hinweis zum Typ: Gespeichert wird die Nummer eines Werts des zentralen Typs
// «Artikelgruppentyp» (Gruppenschlüssel 1078, Modul Systemverwaltung). Das Modul Artikel kennt
// die Systemverwaltung nicht; geprüft wird hier nur, dass die Nummer nicht negativ ist. Ob es
// den Wert gibt, kann erst ein modulübergreifender Vertrag prüfen.

// ---------------------------------------------------------------------------
// Artikelgruppe anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateItemGroup(
    int TypeNumber,
    string? Number,
    string Name,
    int SortOrder,
    bool IsOrderable,
    bool IsAccessories,
    bool IsWarehouseRent) : ICommand<Guid>;

public sealed class CreateItemGroupValidator : AbstractValidator<CreateItemGroup>
{
    public CreateItemGroupValidator()
    {
        RuleFor(command => command.TypeNumber)
            .GreaterThanOrEqualTo(0).WithMessage(ItemGroupSupport.TypeNotNegativeMessage);
        RuleFor(command => command.Number).MaximumLength(ItemGroup.NumberMaxLength);
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(ItemGroupSupport.NameRequiredMessage)
            .MaximumLength(ItemGroup.NameMaxLength);
    }
}

public sealed class CreateItemGroupHandler(
    IItemGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateItemGroup, Guid>
{
    public async Task<Result<Guid>> Handle(CreateItemGroup command, CancellationToken cancellationToken)
    {
        var permission = ItemGroupSupport.EnsurePermission(currentUser, ItemGroupPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var duplicate = await ItemGroupSupport.FindNameConflictAsync(
            repository, command.TypeNumber, command.Name, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        try
        {
            var group = ItemGroup.Create(
                ItemGroupId.New(),
                command.TypeNumber,
                command.Number,
                command.Name,
                command.SortOrder,
                command.IsOrderable,
                command.IsAccessories,
                command.IsWarehouseRent);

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
// Artikelgruppe ändern
// ---------------------------------------------------------------------------

public sealed record UpdateItemGroup(
    Guid Id,
    uint ExpectedVersion,
    int TypeNumber,
    string? Number,
    string Name,
    int SortOrder,
    bool IsOrderable,
    bool IsAccessories,
    bool IsWarehouseRent) : ICommand;

public sealed class UpdateItemGroupValidator : AbstractValidator<UpdateItemGroup>
{
    public UpdateItemGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.TypeNumber)
            .GreaterThanOrEqualTo(0).WithMessage(ItemGroupSupport.TypeNotNegativeMessage);
        RuleFor(command => command.Number).MaximumLength(ItemGroup.NumberMaxLength);
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(ItemGroupSupport.NameRequiredMessage)
            .MaximumLength(ItemGroup.NameMaxLength);
    }
}

public sealed class UpdateItemGroupHandler(
    IItemGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateItemGroup>
{
    public async Task<Result> Handle(UpdateItemGroup command, CancellationToken cancellationToken)
    {
        var permission = ItemGroupSupport.EnsurePermission(currentUser, ItemGroupPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(ItemGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(ItemGroupSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemGroupSupport.ChangedByAnotherUser());
        }

        var duplicate = await ItemGroupSupport.FindNameConflictAsync(
            repository, command.TypeNumber, command.Name, group.Id, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        try
        {
            group.Change(
                command.TypeNumber,
                command.Number,
                command.Name,
                command.SortOrder,
                command.IsOrderable,
                command.IsAccessories,
                command.IsWarehouseRent);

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
// Artikelgruppe löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteItemGroup(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteItemGroupValidator : AbstractValidator<DeleteItemGroup>
{
    public DeleteItemGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteItemGroupHandler(
    IItemGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteItemGroup>
{
    public async Task<Result> Handle(DeleteItemGroup command, CancellationToken cancellationToken)
    {
        var permission = ItemGroupSupport.EnsurePermission(currentUser, ItemGroupPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(ItemGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(ItemGroupSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemGroupSupport.ChangedByAnotherUser());
        }

        // Ein Eintrag, auf den noch verwiesen wird, wird nicht gelöscht.
        var useCount = await repository.CountItemsAsync(group.Id, cancellationToken);
        if (useCount > 0)
        {
            var users = useCount == 1 ? "einem Artikel" : $"{useCount} Artikeln";
            return Result.Fail(new ConflictError(
                $"Die Artikelgruppe ist noch {users} zugeordnet und kann nicht gelöscht werden. "
                + "Bitte zuerst in der Maske «Artikel» eine andere Gruppe zuweisen."));
        }

        repository.Remove(group);
        return Result.Ok();
    }
}
