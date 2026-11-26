using FluentResults;
using Helios.Modules.Item.Domain.Categories;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Application.Categories;

/// <summary>
/// Alle Artikelkategorien des Mandanten, sortiert nach Bezeichnung
/// (Altsystem: <c>usp_ITEM_GetItemCategory</c>).
/// </summary>
public sealed record ListItemCategories : IQuery<IReadOnlyList<ItemCategoryDto>>;

public sealed class ListItemCategoriesHandler(
    IItemCategoryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListItemCategories, IReadOnlyList<ItemCategoryDto>>
{
    public async Task<Result<IReadOnlyList<ItemCategoryDto>>> Handle(ListItemCategories query, CancellationToken cancellationToken)
    {
        var permission = ItemCategorySupport.EnsurePermission(currentUser, ItemCategoryPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var categories = await repository.ListAsync(cancellationToken);

        IReadOnlyList<ItemCategoryDto> result = categories
            .OrderBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(category => category.Number, StringComparer.Ordinal)
            .Select(category => category.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Artikelkategorie.</summary>
public sealed record GetItemCategory(Guid Id) : IQuery<ItemCategoryDto>;

public sealed class GetItemCategoryHandler(
    IItemCategoryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetItemCategory, ItemCategoryDto>
{
    public async Task<Result<ItemCategoryDto>> Handle(GetItemCategory query, CancellationToken cancellationToken)
    {
        var permission = ItemCategorySupport.EnsurePermission(currentUser, ItemCategoryPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var category = await repository.GetByIdAsync(ItemCategoryId.From(query.Id), cancellationToken);
        return category is null
            ? Result.Fail<ItemCategoryDto>(ItemCategorySupport.CategoryNotFound(query.Id))
            : Result.Ok(category.ToDto());
    }
}
