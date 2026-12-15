using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Items;

/// <summary>Kundenartikel eines Lagerkunden mit Bestand, reserviert und verfügbar (WR-62).</summary>
public sealed class SearchWmsItemsHandler(IWmsItemReadStore store, ICurrentUser currentUser)
    : IQueryHandler<SearchWmsItems, PagedResult<WmsItemRowDto>>
{
    public async Task<Result<PagedResult<WmsItemRowDto>>> Handle(SearchWmsItems query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsView);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<WmsItemRowDto>>(access.Errors);
        }

        var page = Math.Clamp(query.Page, 1, WmsItemLimits.MaxPage);
        var pageSize = Math.Clamp(query.PageSize, 1, WmsItemLimits.MaxPageSize);
        var filter = new WmsItemQuery(
            query.ClientId, null, null, query.Search, query.GroupId, query.CategoryId, null, query.SerialNumber, query.OnlyActive,
            WmsAvailabilityFilter.None, WmsItemSort.Number, Descending: false);
        var found = await store.SearchAsync(filter, (page - 1) * pageSize, pageSize, cancellationToken).ConfigureAwait(false);
        var items = (await store.ListByIdsAsync(found.ItemIds, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id.Value);
        var stock = await store.StockAsync([.. items.Keys], cancellationToken).ConfigureAwait(false);
        var names = await store.MasterDataAsync(
                [.. items.Values.Where(item => item.GroupId is not null).Select(item => item.GroupId!.Value.Value)],
                [.. items.Values.Where(item => item.CategoryId is not null).Select(item => item.CategoryId!.Value.Value)],
                [],
                cancellationToken)
            .ConfigureAwait(false);
        var rows = found.ItemIds
            .Where(items.ContainsKey)
            .Select(id =>
            {
                var item = items[id];
                var figures = stock.GetValueOrDefault(id);
                return new WmsItemRowDto(
                    id,
                    item.Version,
                    item.Number,
                    item.Name,
                    item.GroupId?.Value,
                    item.GroupId is { } group && names.Groups.TryGetValue(group.Value, out var groupRow) ? groupRow.Name : string.Empty,
                    item.CategoryId?.Value,
                    item.CategoryId is { } category && names.Categories.TryGetValue(category.Value, out var categoryRow) ? categoryRow.Name : string.Empty,
                    item.HasSerialNumbers,
                    item.IsActive,
                    figures.InStock,
                    figures.Reserved,
                    figures.Available);
            })
            .ToList();
        return Result.Ok(PagedResult<WmsItemRowDto>.Create(rows, page, pageSize, found.TotalCount));
    }
}

/// <summary>Ein Kundenartikel mit Bestand, Bildern und der Sperre des Kennzeichens «mit Seriennummern» (WR-13).</summary>
public sealed class GetWmsItemHandler(IWmsItemReadStore store, ICurrentUser currentUser) : IQueryHandler<GetWmsItem, WmsItemDto>
{
    public async Task<Result<WmsItemDto>> Handle(GetWmsItem query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsView);
        if (access.IsFailed)
        {
            return Result.Fail<WmsItemDto>(access.Errors);
        }

        var item = (await store.ListByIdsAsync([query.Id], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (item is null)
        {
            return Result.Fail<WmsItemDto>(WmsErrors.ItemNotFound(query.Id));
        }

        var stock = (await store.StockAsync([query.Id], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(query.Id);
        var pictures = await store.PicturesAsync([query.Id], cancellationToken).ConfigureAwait(false);
        var locked = await store.HasSerialsOrStockAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new WmsItemDto(
            item.Id.Value,
            item.Version,
            item.ClientId.Value,
            item.Number,
            item.Number1,
            item.Number2,
            item.Number3,
            item.Number4,
            WmsItemTexts.Read(item.Name, item.TranslationsJson, WmsItemTexts.NameField),
            WmsItemTexts.Read(item.Description, item.TranslationsJson, WmsItemTexts.DescriptionField),
            item.GroupId?.Value,
            item.CategoryId?.Value,
            item.ManufacturerId?.Value,
            item.UnitNumber,
            item.Price,
            item.Volume,
            item.Weight,
            item.Length,
            item.Width,
            item.Height,
            item.MinQuantity,
            item.MaxQuantity,
            item.QuantityInBox,
            item.QuantityOnPallet,
            item.Color,
            item.Material,
            item.Owner,
            item.IsFifo,
            item.IsLot,
            item.HasAssetNumber,
            item.HasSerialNumbers,
            item.IsWarehouseBox,
            item.IsActive,
            item.LegacyId,
            stock.InStock,
            stock.Reserved,
            stock.Available,
            locked,
            WmsItemMapping.Pictures(pictures.TryGetValue(query.Id, out var list) ? list : [])));
    }
}

/// <summary>Anlegen und Ändern eines Kundenartikels (WR-10 bis WR-13).</summary>
public sealed class SaveWmsItemHandler(WmsItemCatalog catalog, IWmsItemReadStore store, ICurrentUser currentUser) : ICommandHandler<SaveWmsItem, Guid>
{
    public async Task<Result<Guid>> Handle(SaveWmsItem command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsEdit);
        if (access.IsFailed)
        {
            return Result.Fail<Guid>(access.Errors);
        }

        // Kern WR-10: der Lagerkunde eines Kundenartikels bleibt (Teil 2 WR-M10 erlaubt dem Administrator den Wechsel
        // ohne Bestand und Seriennummern; Abweichung, siehe Register). In der Maske eine klare Meldung statt «nicht
        // gefunden»; der Katalog (auch Portal, Teil 4 WR-P24) bleibt bei «nicht gefunden».
        if (command.Id is { } itemId)
        {
            var current = (await store.ListByIdsAsync([itemId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
            if (current is not null && current.ClientId.Value != command.ClientId)
            {
                return Result.Fail<Guid>(WmsErrors.Rule(
                    WmsItemRuleNames.ClientChangeNotAllowed,
                    $"Der Kundenartikel «{current.Number}» gehört zu einem anderen Lagerkunden; der Lagerkunde lässt sich nicht ändern. "
                    + "Ohne Bestand und Seriennummern den Artikel löschen und beim richtigen Lagerkunden neu anlegen."));
            }
        }

        return await catalog.SaveAsync(command.ClientId, command.Id, command.ExpectedVersion, command.Input, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Löscht einen Kundenartikel weich (WR-14).</summary>
public sealed class DeleteWmsItemHandler(WmsItemCatalog catalog, ICurrentUser currentUser) : ICommandHandler<DeleteWmsItem>
{
    public async Task<Result> Handle(DeleteWmsItem command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsDelete);
        return access.IsFailed ? access : await catalog.DeleteAsync(command.Id, command.ExpectedVersion, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Gruppen des Lagerkunden (Recht der Gruppen oder der Kundenartikel, die sie zur Auswahl brauchen).</summary>
public sealed class ListWmsItemGroupsHandler(IWmsItemReadStore store, ICurrentUser currentUser)
    : IQueryHandler<ListWmsItemGroups, IReadOnlyList<WmsItemGroupDto>>
{
    public async Task<Result<IReadOnlyList<WmsItemGroupDto>>> Handle(ListWmsItemGroups query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WmsItemAccess.EnsureAny(currentUser, WmsPermissions.ItemGroupsView, WmsPermissions.ItemsView);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<WmsItemGroupDto>>(access.Errors);
        }

        var groups = await store.ListGroupsAsync(query.ClientId, null, WmsItemLimits.MaxMasterDataRows, cancellationToken).ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<WmsItemGroupDto>>([.. groups.Select(group => new WmsItemGroupDto(
            group.Id.Value,
            group.Number,
            WmsItemTexts.Read(group.Name, group.TranslationsJson, WmsItemTexts.NameField),
            group.TypeNumber,
            group.IsAccessories,
            group.IsOrderable,
            group.SortOrder))]);
    }
}

/// <summary>Anlegen und Ändern einer Gruppe (WR-15).</summary>
public sealed class SaveWmsItemGroupHandler(WmsItemCatalog catalog, ICurrentUser currentUser) : ICommandHandler<SaveWmsItemGroup, Guid>
{
    public async Task<Result<Guid>> Handle(SaveWmsItemGroup command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemGroupsEdit);
        return access.IsFailed
            ? Result.Fail<Guid>(access.Errors)
            : await catalog.SaveGroupAsync(command.ClientId, command.Id, command.Input, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Löscht eine Gruppe weich (WR-15).</summary>
public sealed class DeleteWmsItemGroupHandler(WmsItemCatalog catalog, ICurrentUser currentUser) : ICommandHandler<DeleteWmsItemGroup>
{
    public async Task<Result> Handle(DeleteWmsItemGroup command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemGroupsDelete);
        return access.IsFailed ? access : await catalog.DeleteGroupAsync(command.ClientId, command.Id, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Kategorien des Lagerkunden.</summary>
public sealed class ListWmsItemCategoriesHandler(IWmsItemReadStore store, ICurrentUser currentUser)
    : IQueryHandler<ListWmsItemCategories, IReadOnlyList<WmsItemCategoryDto>>
{
    public async Task<Result<IReadOnlyList<WmsItemCategoryDto>>> Handle(ListWmsItemCategories query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WmsItemAccess.EnsureAny(currentUser, WmsPermissions.ItemCategoriesView, WmsPermissions.ItemsView, WmsPermissions.PriceModelsView);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<WmsItemCategoryDto>>(access.Errors);
        }

        var categories = await store.ListCategoriesAsync(query.ClientId, null, WmsItemLimits.MaxMasterDataRows, cancellationToken).ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<WmsItemCategoryDto>>([.. categories.Select(category => new WmsItemCategoryDto(
            category.Id.Value, category.Number, WmsItemTexts.Read(category.Name, category.TranslationsJson, WmsItemTexts.NameField)))]);
    }
}

/// <summary>Anlegen und Ändern einer Kategorie (WR-15).</summary>
public sealed class SaveWmsItemCategoryHandler(WmsItemCatalog catalog, ICurrentUser currentUser) : ICommandHandler<SaveWmsItemCategory, Guid>
{
    public async Task<Result<Guid>> Handle(SaveWmsItemCategory command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemCategoriesEdit);
        return access.IsFailed
            ? Result.Fail<Guid>(access.Errors)
            : await catalog.SaveCategoryAsync(command.ClientId, command.Id, command.Input, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Löscht eine Kategorie weich (WR-15; auch nur ohne Preise).</summary>
public sealed class DeleteWmsItemCategoryHandler(WmsItemCatalog catalog, ICurrentUser currentUser) : ICommandHandler<DeleteWmsItemCategory>
{
    public async Task<Result> Handle(DeleteWmsItemCategory command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemCategoriesDelete);
        return access.IsFailed ? access : await catalog.DeleteCategoryAsync(command.ClientId, command.Id, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Hersteller des Lagerkunden.</summary>
public sealed class ListWmsManufacturersHandler(IWmsItemReadStore store, ICurrentUser currentUser)
    : IQueryHandler<ListWmsManufacturers, IReadOnlyList<WmsManufacturerDto>>
{
    public async Task<Result<IReadOnlyList<WmsManufacturerDto>>> Handle(ListWmsManufacturers query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WmsItemAccess.EnsureAny(currentUser, WmsPermissions.ManufacturersView, WmsPermissions.ItemsView);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<WmsManufacturerDto>>(access.Errors);
        }

        var manufacturers = await store.ListManufacturersAsync(query.ClientId, null, WmsItemLimits.MaxMasterDataRows, cancellationToken).ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<WmsManufacturerDto>>([.. manufacturers.Select(manufacturer => new WmsManufacturerDto(
            manufacturer.Id.Value,
            manufacturer.Company,
            manufacturer.Name,
            manufacturer.Street1,
            manufacturer.Street2,
            manufacturer.PostalCode,
            manufacturer.City,
            manufacturer.CountryId,
            manufacturer.Phone,
            manufacturer.Fax,
            manufacturer.Email,
            manufacturer.Website))]);
    }
}

/// <summary>Anlegen und Ändern eines Herstellers.</summary>
public sealed class SaveWmsManufacturerHandler(WmsItemCatalog catalog, ICurrentUser currentUser) : ICommandHandler<SaveWmsManufacturer, Guid>
{
    public async Task<Result<Guid>> Handle(SaveWmsManufacturer command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ManufacturersEdit);
        return access.IsFailed
            ? Result.Fail<Guid>(access.Errors)
            : await catalog.SaveManufacturerAsync(command.ClientId, command.Id, command.Input, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Löscht einen Hersteller weich (nur ohne Kundenartikel, die auf ihn verweisen).</summary>
public sealed class DeleteWmsManufacturerHandler(WmsItemCatalog catalog, ICurrentUser currentUser) : ICommandHandler<DeleteWmsManufacturer>
{
    public async Task<Result> Handle(DeleteWmsManufacturer command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ManufacturersDelete);
        return access.IsFailed ? access : await catalog.DeleteManufacturerAsync(command.ClientId, command.Id, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Hängt ein Bild an einen Kundenartikel (WR-16).</summary>
public sealed class UploadWmsItemPictureHandler(WmsItemCatalog catalog, IWmsItemReadStore store, ICurrentUser currentUser)
    : ICommandHandler<UploadWmsItemPicture, Guid>
{
    public async Task<Result<Guid>> Handle(UploadWmsItemPicture command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsEdit);
        if (access.IsFailed)
        {
            return Result.Fail<Guid>(access.Errors);
        }

        var item = (await store.ListByIdsAsync([command.ItemId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (item is null)
        {
            return Result.Fail<Guid>(WmsErrors.ItemNotFound(command.ItemId));
        }

        return await catalog.AddPictureAsync(
                item.ClientId.Value,
                item.Id.Value,
                new WmsPictureUpload(command.FileName, command.ContentType, command.Description, command.Content),
                cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Inhalt eines Bildes.</summary>
public sealed class GetWmsItemPictureContentHandler(WmsItemCatalog catalog, ICurrentUser currentUser) : IQueryHandler<GetWmsItemPictureContent, WmsFileDto>
{
    public async Task<Result<WmsFileDto>> Handle(GetWmsItemPictureContent query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsView);
        if (access.IsFailed)
        {
            return Result.Fail<WmsFileDto>(access.Errors);
        }

        var file = await catalog.PictureFileAsync(query.ItemId, query.PictureId, cancellationToken).ConfigureAwait(false);
        return file is null ? Result.Fail<WmsFileDto>(WmsErrors.NotFound("Bild", query.PictureId)) : Result.Ok(file);
    }
}

/// <summary>Entfernt ein Bild des Kundenartikels (weich); ein Bild eines anderen Kundenartikels ist nicht gefunden.</summary>
public sealed class DeleteWmsItemPictureHandler(WmsItemCatalog catalog, IWmsItemReadStore store, ICurrentUser currentUser)
    : ICommandHandler<DeleteWmsItemPicture>
{
    public async Task<Result> Handle(DeleteWmsItemPicture command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsEdit);
        if (access.IsFailed)
        {
            return access;
        }

        var item = (await store.ListByIdsAsync([command.ItemId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (item is null)
        {
            return Result.Fail(WmsErrors.NotFound("Bild", command.PictureId));
        }

        // RemovePictureAsync prüft, dass das Bild zu diesem Kundenartikel gehört.
        return await catalog.RemovePictureAsync(item.ClientId.Value, item.Id.Value, command.PictureId, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Rechte, von denen eines genügt.</summary>
internal static class WmsItemAccess
{
    public static Result EnsureAny(ICurrentUser currentUser, params string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        foreach (var permission in permissions)
        {
            if (currentUser.HasPermission(permission))
            {
                return Result.Ok();
            }
        }

        return WarehousePermissions.EnsurePermission(currentUser, permissions[0]);
    }
}
