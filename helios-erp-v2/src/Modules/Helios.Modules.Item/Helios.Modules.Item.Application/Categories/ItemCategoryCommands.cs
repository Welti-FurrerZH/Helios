using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Domain.Categories;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Application.Categories;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Kategorie danach neu (GetItemCategory) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Artikelkategorie anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateItemCategory(string? Number, string Name) : ICommand<Guid>;

public sealed class CreateItemCategoryValidator : AbstractValidator<CreateItemCategory>
{
    public CreateItemCategoryValidator()
    {
        RuleFor(command => command.Number).MaximumLength(ItemCategory.NumberMaxLength);
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(ItemCategorySupport.NameRequiredMessage)
            .MaximumLength(ItemCategory.NameMaxLength);
    }
}

public sealed class CreateItemCategoryHandler(
    IItemCategoryRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateItemCategory, Guid>
{
    public async Task<Result<Guid>> Handle(CreateItemCategory command, CancellationToken cancellationToken)
    {
        var permission = ItemCategorySupport.EnsurePermission(currentUser, ItemCategoryPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var duplicate = await ItemCategorySupport.FindNameConflictAsync(repository, command.Name, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        try
        {
            var category = ItemCategory.Create(ItemCategoryId.New(), command.Number, command.Name);

            await repository.AddAsync(category, cancellationToken);
            return Result.Ok(category.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Artikelkategorie ändern
// ---------------------------------------------------------------------------

public sealed record UpdateItemCategory(Guid Id, uint ExpectedVersion, string? Number, string Name) : ICommand;

public sealed class UpdateItemCategoryValidator : AbstractValidator<UpdateItemCategory>
{
    public UpdateItemCategoryValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Number).MaximumLength(ItemCategory.NumberMaxLength);
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(ItemCategorySupport.NameRequiredMessage)
            .MaximumLength(ItemCategory.NameMaxLength);
    }
}

public sealed class UpdateItemCategoryHandler(
    IItemCategoryRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateItemCategory>
{
    public async Task<Result> Handle(UpdateItemCategory command, CancellationToken cancellationToken)
    {
        var permission = ItemCategorySupport.EnsurePermission(currentUser, ItemCategoryPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var category = await repository.GetByIdAsync(ItemCategoryId.From(command.Id), cancellationToken);
        if (category is null)
        {
            return Result.Fail(ItemCategorySupport.CategoryNotFound(command.Id));
        }

        if (category.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemCategorySupport.ChangedByAnotherUser());
        }

        var duplicate = await ItemCategorySupport.FindNameConflictAsync(repository, command.Name, category.Id, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        try
        {
            category.Change(command.Number, command.Name);

            repository.Update(category);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Artikelkategorie löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteItemCategory(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteItemCategoryValidator : AbstractValidator<DeleteItemCategory>
{
    public DeleteItemCategoryValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteItemCategoryHandler(
    IItemCategoryRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteItemCategory>
{
    public async Task<Result> Handle(DeleteItemCategory command, CancellationToken cancellationToken)
    {
        var permission = ItemCategorySupport.EnsurePermission(currentUser, ItemCategoryPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var category = await repository.GetByIdAsync(ItemCategoryId.From(command.Id), cancellationToken);
        if (category is null)
        {
            return Result.Fail(ItemCategorySupport.CategoryNotFound(command.Id));
        }

        if (category.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemCategorySupport.ChangedByAnotherUser());
        }

        // Ein Eintrag, auf den noch verwiesen wird, wird nicht gelöscht.
        var useCount = await repository.CountItemsAsync(category.Id, cancellationToken);
        if (useCount > 0)
        {
            var users = useCount == 1 ? "einem Artikel" : $"{useCount} Artikeln";
            return Result.Fail(new ConflictError(
                $"Die Artikelkategorie ist noch {users} zugeordnet und kann nicht gelöscht werden. "
                + "Bitte zuerst in der Maske «Artikel» eine andere Kategorie zuweisen."));
        }

        repository.Remove(category);
        return Result.Ok();
    }
}
