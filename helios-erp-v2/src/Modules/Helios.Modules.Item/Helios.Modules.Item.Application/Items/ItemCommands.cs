using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Application.Items;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt den Artikel danach neu (GetItem) und erhält die gültige Marke.
//
// Hinweis zu den Verweisen: Gruppe und Kategorie gehören zu diesem Modul und werden geprüft.
// Buchungskonto, MwSt.-Code, Funktion, Fahrzeugtyp und Bereich gehören zu anderen Modulen,
// die das Modul Artikel nicht kennt; gespeichert wird ihre Id ungeprüft. Ob es sie gibt, kann
// erst ein modulübergreifender Vertrag prüfen. Dasselbe gilt für die Nummer der Mengeneinheit
// (Typ 1072 der Systemverwaltung).

// ---------------------------------------------------------------------------
// Artikel anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateItem(ItemData Data) : ICommand<Guid>;

public sealed class CreateItemValidator : AbstractValidator<CreateItem>
{
    public CreateItemValidator()
    {
        RuleFor(command => command.Data).NotNull().SetValidator(new ItemDataValidator());
    }
}

public sealed class CreateItemHandler(
    IItemRepository repository,
    IItemGroupRepository groups,
    IItemCategoryRepository categories,
    ICurrentUser currentUser)
    : ICommandHandler<CreateItem, Guid>
{
    public async Task<Result<Guid>> Handle(CreateItem command, CancellationToken cancellationToken)
    {
        var permission = ItemSupport.EnsurePermission(currentUser, ItemPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var values = command.Data.ToValues();

        var missing = await ItemSupport.FindMissingReferenceAsync(groups, categories, values, null, cancellationToken);
        if (missing is not null)
        {
            return Result.Fail<Guid>(missing);
        }

        try
        {
            var item = ItemDefinition.Create(ItemId.New(), values);

            await repository.AddAsync(item, cancellationToken);
            return Result.Ok(item.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Artikel ändern
// ---------------------------------------------------------------------------

public sealed record UpdateItem(Guid Id, uint ExpectedVersion, ItemData Data) : ICommand;

public sealed class UpdateItemValidator : AbstractValidator<UpdateItem>
{
    public UpdateItemValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new ItemDataValidator());
    }
}

public sealed class UpdateItemHandler(
    IItemRepository repository,
    IItemGroupRepository groups,
    IItemCategoryRepository categories,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateItem>
{
    public async Task<Result> Handle(UpdateItem command, CancellationToken cancellationToken)
    {
        var permission = ItemSupport.EnsurePermission(currentUser, ItemPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var item = await repository.GetByIdAsync(ItemId.From(command.Id), cancellationToken);
        if (item is null)
        {
            return Result.Fail(ItemSupport.ItemNotFound(command.Id));
        }

        if (item.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemSupport.ChangedByAnotherUser());
        }

        var values = command.Data.ToValues();

        var missing = await ItemSupport.FindMissingReferenceAsync(groups, categories, values, item, cancellationToken);
        if (missing is not null)
        {
            return Result.Fail(missing);
        }

        try
        {
            item.Change(values);

            repository.Update(item);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Artikel löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteItem(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteItemValidator : AbstractValidator<DeleteItem>
{
    public DeleteItemValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteItemHandler(
    IItemRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteItem>
{
    public async Task<Result> Handle(DeleteItem command, CancellationToken cancellationToken)
    {
        var permission = ItemSupport.EnsurePermission(currentUser, ItemPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var item = await repository.GetByIdAsync(ItemId.From(command.Id), cancellationToken);
        if (item is null)
        {
            return Result.Fail(ItemSupport.ItemNotFound(command.Id));
        }

        if (item.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemSupport.ChangedByAnotherUser());
        }

        // Ein Artikel, der noch Preise in Preislisten hat, wird nicht gelöscht: Die Preise blieben
        // sonst ohne Artikel in der Tabelle zurück.
        var priceCount = await repository.CountPricesAsync(item.Id, cancellationToken);
        if (priceCount > 0)
        {
            return Result.Fail(ItemSupport.HasPrices(priceCount));
        }

        // Hinweis: Belege und Lagerbestände, die auf den Artikel verweisen, behalten ihren Verweis
        // (wie im Altsystem). Sobald diese Masken gebaut sind, gehört hier auch ihre Prüfung auf
        // Verwendung hin; bis dahin ist «Aktiv» abschalten der sichere Weg, einen Artikel stillzulegen.
        repository.Remove(item);
        return Result.Ok();
    }
}
