using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Items;

/// <summary>
/// Kundenartikel, Bilder, Gruppen, Kategorien und Hersteller je Lagerkunde (Paket WS; WR-10 bis WR-16, WR-62). Ändert
/// verfolgte Entitäten über <see cref="IWmsItemRepository"/> und speichert nicht; Rechte prüft der Aufrufer. Alles, was
/// eine Id trägt, muss zum übergebenen Lagerkunden gehören (Teil 4 WR-P24); sonst «nicht gefunden».
/// </summary>
public sealed class WmsItemCatalog(
    IWmsItemRepository repository,
    IWmsItemReadStore store,
    IWmsClientReadStore clients,
    IWmsFileStore files,
    WmsSettings settings) : IWmsItemCatalog
{
    /// <summary>Bildart der Bilder aus Helios (Altdaten tragen ihre eigene).</summary>
    public const int DefaultPictureType = 1;

    public async Task<WmsItemPage> SearchAsync(
        Guid clientId,
        WmsItemFilter filter,
        int page,
        int pageSize,
        WmsItemSort sort,
        bool descending,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var size = Math.Clamp(pageSize, 1, WmsItemLimits.MaxPageSize);
        var number = Math.Clamp(page, 1, WmsItemLimits.MaxPage);
        var availability = filter.OnlyAvailable
            ? WmsAvailabilityFilter.Available
            : filter.OnlyReserved ? WmsAvailabilityFilter.Reserved : WmsAvailabilityFilter.None;
        var query = new WmsItemQuery(
            clientId, filter.ItemId, filter.Number, filter.Search, filter.GroupId, null, filter.ManufacturerId, null,
            OnlyActive: false, availability, sort, descending);
        var found = await store.SearchAsync(query, (number - 1) * size, size, cancellationToken).ConfigureAwait(false);
        var views = await ViewsAsync(found.ItemIds, cancellationToken).ConfigureAwait(false);
        return new WmsItemPage(views, found.TotalCount);
    }

    public async Task<WmsItemView?> GetAsync(Guid clientId, Guid itemId, CancellationToken cancellationToken)
    {
        var views = await ViewsAsync([itemId], cancellationToken).ConfigureAwait(false);
        var item = (await store.ListByIdsAsync([itemId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        return item is not null && item.ClientId.Value == clientId ? views.FirstOrDefault() : null;
    }

    public async Task<Result<Guid>> SaveAsync(Guid clientId, Guid? itemId, uint? expectedVersion, WmsItemInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!await ClientExistsAsync(clientId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(WmsClientSupport.NotFound(clientId));
        }

        WmsItem? item = null;
        if (itemId is { } id)
        {
            item = await repository.GetAsync(WmsItemId.From(id), cancellationToken).ConfigureAwait(false);
            if (item is null || item.ClientId.Value != clientId)
            {
                return Result.Fail<Guid>(WmsErrors.ItemNotFound(id));
            }

            if (expectedVersion is not { } version || item.Version != version)
            {
                return Result.Fail<Guid>(WmsErrors.ConcurrentChange());
            }
        }

        var client = WmsClientId.From(clientId);
        var references = await CheckReferencesAsync(client, input.GroupId, input.CategoryId, input.ManufacturerId, cancellationToken).ConfigureAwait(false);
        if (references.IsFailed)
        {
            return Result.Fail<Guid>(references.Errors);
        }

        var number = (input.Number ?? string.Empty).Trim();
        if (number.Length > 0
            && (item is null || !string.Equals(item.Number, number, StringComparison.OrdinalIgnoreCase))
            && await repository.NumberExistsAsync(client, number, item?.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(WmsErrors.Rule(WmsRuleNames.ItemNumberExists, $"Die Artikelnummer «{number}» hat dieser Lagerkunde schon."));
        }

        try
        {
            var data = WmsItemMapping.Data(client, input, item);
            if (item is null)
            {
                item = WmsItem.Create(WmsItemId.New(), data);
                repository.Add(item);
                return Result.Ok(item.Id.Value);
            }

            var locked = data.HasSerialNumbers != item.HasSerialNumbers
                && await store.HasSerialsOrStockAsync(item.Id.Value, cancellationToken).ConfigureAwait(false);
            item.Update(data, locked);
            repository.Update(item);
            return Result.Ok(item.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WmsErrors.FromException(exception));
        }
    }

    /// <summary>Löscht einen Kundenartikel weich (WR-14): ohne Bestand und ohne Seriennummern im Zustand 1, 2, 7.</summary>
    public async Task<Result> DeleteAsync(Guid itemId, uint expectedVersion, CancellationToken cancellationToken)
    {
        var item = await repository.GetAsync(WmsItemId.From(itemId), cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return Result.Fail(WmsErrors.ItemNotFound(itemId));
        }

        if (item.Version != expectedVersion)
        {
            return Result.Fail(WmsErrors.ConcurrentChange());
        }

        if (await store.HasStockAsync(itemId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WmsErrors.Rule(WmsRuleNames.ItemNotDeletable, $"Der Kundenartikel «{item.Number}» hat Bestand und lässt sich nicht löschen."));
        }

        if (await store.HasStoredSerialsAsync(itemId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WmsErrors.Rule(
                WmsRuleNames.ItemNotDeletable,
                $"Der Kundenartikel «{item.Number}» hat Seriennummern an Lager oder unterwegs und lässt sich nicht löschen."));
        }

        repository.Remove(item);
        return Result.Ok();
    }

    public async Task<Result<Guid>> AddPictureAsync(Guid clientId, Guid itemId, WmsPictureUpload picture, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var item = (await store.ListByIdsAsync([itemId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (item is null || item.ClientId.Value != clientId)
        {
            return Result.Fail<Guid>(WmsErrors.ItemNotFound(itemId));
        }

        var existing = await repository.ListPicturesAsync(item.Id, cancellationToken).ConfigureAwait(false);
        if (existing.Count >= WmsItemLimits.MaxPictures)
        {
            return Result.Fail<Guid>(WmsErrors.Rule(
                WmsItemRuleNames.TooManyPictures, $"Ein Kundenartikel hat höchstens {WmsItemLimits.MaxPictures} Bilder."));
        }

        var content = picture.Content ?? [];
        try
        {
            // WR-16: die Art kommt aus dem Inhalt (Signatur), nicht aus der Angabe des Aufrufers.
            var detected = WmsPictureFormat.Detect(content);
            if (content.Length > 0 && detected is null)
            {
                throw new BusinessRuleViolationException(WmsRuleNames.PictureTypeNotAllowed, "Erlaubt sind Bilder im Format JPEG, PNG, GIF oder BMP.");
            }

            WmsItemPicture.EnsureAllowed(detected, content.LongLength, settings.MaxPictureBytes);
            var fileId = await files.PutAsync(content, detected!, cancellationToken).ConfigureAwait(false);
            var sortOrder = existing.Count == 0 ? 1 : existing.Max(row => row.SortOrder) + 1;
            var created = WmsItemPicture.Create(
                WmsItemPictureId.New(),
                item.Id,
                fileId,
                FileName(picture.FileName, detected!),
                detected!,
                picture.Description ?? string.Empty,
                DefaultPictureType,
                sortOrder);
            repository.AddPicture(created);
            return Result.Ok(created.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WmsErrors.FromException(exception));
        }
    }

    public async Task<Result> RemovePictureAsync(Guid clientId, Guid itemId, Guid pictureId, CancellationToken cancellationToken)
    {
        var picture = await repository.GetPictureAsync(WmsItemPictureId.From(pictureId), cancellationToken).ConfigureAwait(false);
        if (picture is null || picture.ItemId.Value != itemId || !await ItemOfClientAsync(clientId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WmsErrors.NotFound("Bild", pictureId));
        }

        repository.RemovePicture(picture);
        return Result.Ok();
    }

    public async Task<WmsPictureContent?> OpenPictureAsync(Guid clientId, Guid itemId, Guid pictureId, WmsPictureSize size, CancellationToken cancellationToken)
    {
        var picture = await store.FindPictureAsync(pictureId, cancellationToken).ConfigureAwait(false);
        if (picture is null || picture.ItemId.Value != itemId || !await ItemOfClientAsync(clientId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var file = await files.GetAsync(picture.FileId, cancellationToken).ConfigureAwait(false);
        return file is { } content ? new WmsPictureContent(picture.FileName, content.ContentType, new MemoryStream(content.Content, writable: false)) : null;
    }

    /// <summary>
    /// Inhalt eines Bildes des Kundenartikels ohne Prüfung des Lagerkunden (Maske «Kundenartikel»; das Recht prüft der
    /// Aufrufer). Gehört das Bild einem anderen Kundenartikel, gilt es als nicht gefunden.
    /// </summary>
    public async Task<WmsFileDto?> PictureFileAsync(Guid itemId, Guid pictureId, CancellationToken cancellationToken)
    {
        var picture = await store.FindPictureAsync(pictureId, cancellationToken).ConfigureAwait(false);
        if (picture is null || picture.ItemId.Value != itemId)
        {
            return null;
        }

        var file = await files.GetAsync(picture.FileId, cancellationToken).ConfigureAwait(false);
        return file is { } content ? new WmsFileDto(picture.FileName, content.ContentType, content.Content) : null;
    }

    public async Task<IReadOnlyList<WmsNamedEntry>> ListGroupsAsync(Guid clientId, string? search, CancellationToken cancellationToken)
    {
        var groups = await store.ListGroupsAsync(clientId, search, WmsItemLimits.MaxMasterDataRows, cancellationToken).ConfigureAwait(false);
        return [.. groups.Select(group => new WmsNamedEntry(group.Id.Value, group.Number, group.SortOrder,
            WmsItemTexts.Read(group.Name, group.TranslationsJson, WmsItemTexts.NameField)))];
    }

    public async Task<Result<Guid>> SaveGroupAsync(Guid clientId, Guid? groupId, WmsNamedEntryInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!await ClientExistsAsync(clientId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(WmsClientSupport.NotFound(clientId));
        }

        WmsItemGroup? group = null;
        if (groupId is { } id)
        {
            group = await repository.GetGroupAsync(WmsItemGroupId.From(id), cancellationToken).ConfigureAwait(false);
            if (group is null || group.ClientId.Value != clientId)
            {
                return Result.Fail<Guid>(WmsErrors.NotFound("Gruppe", id));
            }
        }

        var typeNumber = input.TypeNumber ?? group?.TypeNumber ?? WmsItemGroup.DefaultTypeNumber;
        var name = (input.Name?.De ?? string.Empty).Trim();
        if (name.Length > 0
            && (group is null || group.TypeNumber != typeNumber || !string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase))
            && await store.GroupNameInUseAsync(clientId, typeNumber, name, groupId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(WmsErrors.Rule(WmsRuleNames.GroupNameExists, $"Die Gruppe «{name}» gibt es bei diesem Lagerkunden schon."));
        }

        try
        {
            var data = new WmsItemGroupData(
                input.Number ?? string.Empty,
                name,
                WmsItemTexts.Write(group?.TranslationsJson, WmsItemTexts.NameField, input.Name ?? new WmsTexts(string.Empty, string.Empty, string.Empty)),
                typeNumber,
                input.IsAccessories ?? group?.IsAccessories ?? false,
                input.IsOrderable ?? group?.IsOrderable ?? true,
                input.SortOrder);
            if (group is null)
            {
                group = WmsItemGroup.Create(WmsItemGroupId.New(), WmsClientId.From(clientId), data);
                repository.AddGroup(group);
            }
            else
            {
                group.Update(data);
            }

            return Result.Ok(group.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WmsErrors.FromException(exception));
        }
    }

    /// <summary>Löscht eine Gruppe weich (WR-15: nur ohne Kundenartikel).</summary>
    public async Task<Result> DeleteGroupAsync(Guid clientId, Guid groupId, CancellationToken cancellationToken)
    {
        var group = await repository.GetGroupAsync(WmsItemGroupId.From(groupId), cancellationToken).ConfigureAwait(false);
        if (group is null || group.ClientId.Value != clientId)
        {
            return Result.Fail(WmsErrors.NotFound("Gruppe", groupId));
        }

        if (await repository.AnyInGroupAsync(group.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WmsErrors.Rule(WmsRuleNames.GroupNotDeletable, $"Die Gruppe «{group.Name}» hat Kundenartikel und lässt sich nicht löschen."));
        }

        repository.RemoveGroup(group);
        return Result.Ok();
    }

    public async Task<IReadOnlyList<WmsNamedEntry>> ListCategoriesAsync(Guid clientId, string? search, CancellationToken cancellationToken)
    {
        var categories = await store.ListCategoriesAsync(clientId, search, WmsItemLimits.MaxMasterDataRows, cancellationToken).ConfigureAwait(false);
        return [.. categories.Select(category => new WmsNamedEntry(category.Id.Value, category.Number, 0,
            WmsItemTexts.Read(category.Name, category.TranslationsJson, WmsItemTexts.NameField)))];
    }

    public async Task<Result<Guid>> SaveCategoryAsync(Guid clientId, Guid? categoryId, WmsNamedEntryInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!await ClientExistsAsync(clientId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(WmsClientSupport.NotFound(clientId));
        }

        WmsItemCategory? category = null;
        if (categoryId is { } id)
        {
            category = await repository.GetCategoryAsync(WmsItemCategoryId.From(id), cancellationToken).ConfigureAwait(false);
            if (category is null || category.ClientId.Value != clientId)
            {
                return Result.Fail<Guid>(WmsErrors.NotFound("Kategorie", id));
            }
        }

        var name = (input.Name?.De ?? string.Empty).Trim();
        if (name.Length > 0
            && (category is null || !string.Equals(category.Name, name, StringComparison.OrdinalIgnoreCase))
            && await store.CategoryNameInUseAsync(clientId, name, categoryId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(WmsErrors.Rule(WmsRuleNames.CategoryNameExists, $"Die Kategorie «{name}» gibt es bei diesem Lagerkunden schon."));
        }

        try
        {
            var data = new WmsItemCategoryData(
                input.Number ?? string.Empty,
                name,
                WmsItemTexts.Write(category?.TranslationsJson, WmsItemTexts.NameField, input.Name ?? new WmsTexts(string.Empty, string.Empty, string.Empty)));
            if (category is null)
            {
                category = WmsItemCategory.Create(WmsItemCategoryId.New(), WmsClientId.From(clientId), data);
                repository.AddCategory(category);
            }
            else
            {
                category.Update(data);
            }

            return Result.Ok(category.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WmsErrors.FromException(exception));
        }
    }

    /// <summary>Löscht eine Kategorie weich (WR-15: nur ohne Kundenartikel; Berichtigung: auch nur ohne Preise).</summary>
    public async Task<Result> DeleteCategoryAsync(Guid clientId, Guid categoryId, CancellationToken cancellationToken)
    {
        var category = await repository.GetCategoryAsync(WmsItemCategoryId.From(categoryId), cancellationToken).ConfigureAwait(false);
        if (category is null || category.ClientId.Value != clientId)
        {
            return Result.Fail(WmsErrors.NotFound("Kategorie", categoryId));
        }

        if (await repository.AnyInCategoryAsync(category.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WmsErrors.Rule(
                WmsRuleNames.CategoryNotDeletable, $"Die Kategorie «{category.Name}» hat Kundenartikel und lässt sich nicht löschen."));
        }

        if (await store.CategoryHasPricesAsync(clientId, categoryId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WmsErrors.Rule(
                WmsRuleNames.CategoryNotDeletable, $"Die Kategorie «{category.Name}» hat Preise im Preismodell und lässt sich nicht löschen."));
        }

        repository.RemoveCategory(category);
        return Result.Ok();
    }

    public async Task<IReadOnlyList<WmsManufacturerView>> ListManufacturersAsync(Guid clientId, string? company, CancellationToken cancellationToken)
    {
        var manufacturers = await store.ListManufacturersAsync(clientId, company, WmsItemLimits.MaxMasterDataRows, cancellationToken).ConfigureAwait(false);
        return [.. manufacturers.Select(manufacturer => new WmsManufacturerView(
            manufacturer.Id.Value,
            manufacturer.Company,
            manufacturer.Name,
            manufacturer.Street1,
            manufacturer.Street2,
            manufacturer.PostalCode,
            manufacturer.City,
            string.Empty,
            manufacturer.CountryId,
            manufacturer.Phone,
            manufacturer.Email,
            manufacturer.Website))];
    }

    public async Task<Result<Guid>> SaveManufacturerAsync(Guid clientId, Guid? manufacturerId, WmsManufacturerInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!await ClientExistsAsync(clientId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(WmsClientSupport.NotFound(clientId));
        }

        WmsManufacturer? manufacturer = null;
        if (manufacturerId is { } id)
        {
            manufacturer = await repository.GetManufacturerAsync(WmsManufacturerId.From(id), cancellationToken).ConfigureAwait(false);
            if (manufacturer is null || manufacturer.ClientId.Value != clientId)
            {
                return Result.Fail<Guid>(WmsErrors.NotFound("Hersteller", id));
            }
        }

        try
        {
            var data = new WmsManufacturerData(
                input.Company ?? string.Empty,
                input.Name ?? string.Empty,
                input.Street ?? string.Empty,
                input.Street2 ?? string.Empty,
                input.City ?? string.Empty,
                input.Zip ?? string.Empty,
                input.CountryId,
                input.Phone ?? string.Empty,
                input.Fax ?? manufacturer?.Fax ?? string.Empty,
                input.Email ?? string.Empty,
                input.Web ?? string.Empty);
            if (manufacturer is null)
            {
                manufacturer = WmsManufacturer.Create(WmsManufacturerId.New(), WmsClientId.From(clientId), data);
                repository.AddManufacturer(manufacturer);
            }
            else
            {
                manufacturer.Update(data);
            }

            return Result.Ok(manufacturer.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WmsErrors.FromException(exception));
        }
    }

    /// <summary>Löscht einen Hersteller weich (Berichtigung: nur ohne Kundenartikel, die auf ihn verweisen).</summary>
    public async Task<Result> DeleteManufacturerAsync(Guid clientId, Guid manufacturerId, CancellationToken cancellationToken)
    {
        var manufacturer = await repository.GetManufacturerAsync(WmsManufacturerId.From(manufacturerId), cancellationToken).ConfigureAwait(false);
        if (manufacturer is null || manufacturer.ClientId.Value != clientId)
        {
            return Result.Fail(WmsErrors.NotFound("Hersteller", manufacturerId));
        }

        if (await store.IsReferencedAsync(clientId, WmsMasterDataKind.Manufacturer, manufacturerId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WmsErrors.Rule(
                WmsItemRuleNames.ManufacturerInUse,
                $"Der Hersteller «{WmsItemMapping.ManufacturerName(manufacturer)}» ist an Kundenartikeln eingetragen und lässt sich nicht löschen."));
        }

        repository.RemoveManufacturer(manufacturer);
        return Result.Ok();
    }

    public async Task<IReadOnlyList<WmsGroupOption>> ListGroupOptionsAsync(Guid clientId, string language, CancellationToken cancellationToken)
    {
        var groups = await store.ListGroupsAsync(clientId, null, WmsItemLimits.MaxDeviceOptions, cancellationToken).ConfigureAwait(false);
        return [.. groups.Select(group => new WmsGroupOption(
            group.Id.Value, WmsItemTexts.Pick(group.Name, group.TranslationsJson, WmsItemTexts.NameField, language)))];
    }

    public async Task<IReadOnlyList<WmsItemOption>> ListItemsAsync(Guid groupId, string? search, string language, CancellationToken cancellationToken)
    {
        var known = await store.MasterDataAsync([groupId], [], [], cancellationToken).ConfigureAwait(false);
        if (!known.Groups.TryGetValue(groupId, out var group))
        {
            return [];
        }

        var query = new WmsItemQuery(
            group.ClientId.Value, null, null, search, groupId, null, null, null, OnlyActive: true,
            WmsAvailabilityFilter.None, WmsItemSort.Number, Descending: false);
        return await OptionsAsync(query, language, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WmsItemOption>> FindByItemNumberAsync(Guid clientId, string number, string language, CancellationToken cancellationToken)
    {
        var term = (number ?? string.Empty).Trim();
        if (term.Length == 0)
        {
            return [];
        }

        var query = new WmsItemQuery(
            clientId, null, term, null, null, null, null, null, OnlyActive: true, WmsAvailabilityFilter.None, WmsItemSort.Number, Descending: false);
        var options = await OptionsAsync(query, language, cancellationToken).ConfigureAwait(false);
        return [.. options.Where(option => string.Equals(option.Number, term, StringComparison.OrdinalIgnoreCase))];
    }

    public async Task<WmsItemCard?> GetItemCardAsync(Guid itemId, string language, CancellationToken cancellationToken)
    {
        var item = (await store.ListByIdsAsync([itemId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (item is null)
        {
            return null;
        }

        var clientName = await store.ClientNameAsync(item.ClientId.Value, cancellationToken).ConfigureAwait(false) ?? string.Empty;
        var pictures = await store.PicturesAsync([itemId], cancellationToken).ConfigureAwait(false);
        return new WmsItemCard(
            item.Id.Value,
            item.Number,
            WmsItemTexts.Pick(item.Name, item.TranslationsJson, WmsItemTexts.NameField, language),
            clientName,
            item.Width == 0m ? null : item.Width,
            item.Length == 0m ? null : item.Length,
            item.Height == 0m ? null : item.Height,
            item.Color,
            item.Material,
            pictures.ContainsKey(itemId));
    }

    public async Task<WmsPicture?> OpenFirstPictureAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var pictures = await store.PicturesAsync([itemId], cancellationToken).ConfigureAwait(false);
        if (!pictures.TryGetValue(itemId, out var list) || list.Count == 0)
        {
            return null;
        }

        var file = await files.GetAsync(list[0].FileId, cancellationToken).ConfigureAwait(false);
        return file is { } content ? new WmsPicture(new MemoryStream(content.Content, writable: false), content.ContentType) : null;
    }

    /// <summary>Ansichten der Kundenartikel in der Reihenfolge der Ids, mit Bestand, Reservierung und Bildern.</summary>
    internal async Task<IReadOnlyList<WmsItemView>> ViewsAsync(IReadOnlyList<Guid> itemIds, CancellationToken ct)
    {
        if (itemIds.Count == 0)
        {
            return [];
        }

        var found = (await store.ListByIdsAsync(itemIds, ct).ConfigureAwait(false)).ToDictionary(item => item.Id.Value);
        var stock = await store.StockAsync([.. found.Keys], ct).ConfigureAwait(false);
        var pictures = await store.PicturesAsync([.. found.Keys], ct).ConfigureAwait(false);
        return [.. itemIds.Where(found.ContainsKey).Select(id => WmsItemMapping.View(
            found[id], stock.GetValueOrDefault(id), pictures.TryGetValue(id, out var list) ? list : []))];
    }

    /// <summary>WR-10: Gruppe, Kategorie und Hersteller gehören dem Lagerkunden.</summary>
    internal async Task<Result> CheckReferencesAsync(WmsClientId clientId, Guid? groupId, Guid? categoryId, Guid? manufacturerId, CancellationToken ct)
    {
        var groupIds = groupId is { } group && group != Guid.Empty ? new[] { group } : [];
        var categoryIds = categoryId is { } category && category != Guid.Empty ? new[] { category } : [];
        var manufacturerIds = manufacturerId is { } manufacturer && manufacturer != Guid.Empty ? new[] { manufacturer } : [];
        if (groupIds.Length + categoryIds.Length + manufacturerIds.Length == 0)
        {
            return Result.Ok();
        }

        var known = await store.MasterDataAsync(groupIds, categoryIds, manufacturerIds, ct).ConfigureAwait(false);
        if (groupIds.Any(id => !known.Groups.TryGetValue(id, out var row) || row.ClientId != clientId))
        {
            return Result.Fail(WmsErrors.Rule(WmsRuleNames.ItemWrongClient, "Die Gruppe gehört nicht zu diesem Lagerkunden."));
        }

        if (categoryIds.Any(id => !known.Categories.TryGetValue(id, out var row) || row.ClientId != clientId))
        {
            return Result.Fail(WmsErrors.Rule(WmsRuleNames.ItemWrongClient, "Die Kategorie gehört nicht zu diesem Lagerkunden."));
        }

        if (manufacturerIds.Any(id => !known.Manufacturers.TryGetValue(id, out var row) || row.ClientId != clientId))
        {
            return Result.Fail(WmsErrors.Rule(WmsRuleNames.ItemWrongClient, "Der Hersteller gehört nicht zu diesem Lagerkunden."));
        }

        return Result.Ok();
    }

    private async Task<IReadOnlyList<WmsItemOption>> OptionsAsync(WmsItemQuery query, string language, CancellationToken ct)
    {
        var page = await store.SearchAsync(query, 0, WmsItemLimits.MaxDeviceOptions, ct).ConfigureAwait(false);
        var found = (await store.ListByIdsAsync(page.ItemIds, ct).ConfigureAwait(false)).ToDictionary(item => item.Id.Value);
        return [.. page.ItemIds.Where(found.ContainsKey).Select(id =>
        {
            var item = found[id];
            return new WmsItemOption(
                item.Id.Value,
                item.GroupId?.Value ?? Guid.Empty,
                item.Number,
                WmsItemTexts.Pick(item.Name, item.TranslationsJson, WmsItemTexts.NameField, language),
                item.HasSerialNumbers);
        })];
    }

    private async Task<bool> ClientExistsAsync(Guid clientId, CancellationToken ct)
    {
        var client = await clients.FindAsync(clientId, ct).ConfigureAwait(false);
        return client is not null && !client.IsDeleted;
    }

    private async Task<bool> ItemOfClientAsync(Guid clientId, Guid itemId, CancellationToken ct)
    {
        var item = (await store.ListByIdsAsync([itemId], ct).ConfigureAwait(false)).FirstOrDefault();
        return item is not null && item.ClientId.Value == clientId;
    }

    private static string FileName(string? fileName, string contentType)
    {
        // Nur der Name, ohne Pfad (beide Trennzeichen, unabhängig vom Betriebssystem des Servers).
        var trimmed = (fileName ?? string.Empty).Trim();
        var name = trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
        if (name.Length == 0)
        {
            name = "bild" + contentType switch
            {
                "image/png" => ".png",
                "image/gif" => ".gif",
                "image/bmp" => ".bmp",
                _ => ".jpg",
            };
        }

        return name.Length > WmsValues.NameMaxLength ? name[..WmsValues.NameMaxLength] : name;
    }
}

/// <summary>Regelnamen der Kundenartikel, die der Kern nicht führt.</summary>
public static class WmsItemRuleNames
{
    /// <summary>Der Hersteller ist an Kundenartikeln eingetragen.</summary>
    public const string ManufacturerInUse = "wms.item.manufacturer_in_use";

    /// <summary>Der Kundenartikel hat schon die höchste Zahl Bilder.</summary>
    public const string TooManyPictures = "wms.item.too_many_pictures";

    /// <summary>Zu viele Treffer für Filter oder Sortierung nach Verfügbarkeit (bitte Filter einschränken).</summary>
    public const string TooManyCandidates = "wms.item.too_many_candidates";

    /// <summary>Der Lagerkunde eines bestehenden Kundenartikels lässt sich nicht ändern (Kern WR-10).</summary>
    public const string ClientChangeNotAllowed = "wms.item.client_change_not_allowed";
}

/// <summary>Abbildung zwischen Kundenartikel, Eingabe und Ansicht.</summary>
internal static class WmsItemMapping
{
    /// <summary>
    /// Felder eines Kundenartikels aus der Eingabe; Felder mit <c>null</c> bleiben wie bisher (neu: Vorgabe). Die Texte
    /// der Sprachen werden in die bestehenden Übersetzungen geschrieben (andere Felder und Sprachen bleiben).
    /// </summary>
    public static WmsItemData Data(WmsClientId clientId, WmsItemInput input, WmsItem? current)
    {
        var name = input.Name ?? new WmsTexts(string.Empty, string.Empty, string.Empty);
        var description = input.Description ?? new WmsTexts(string.Empty, string.Empty, string.Empty);
        var translations = WmsItemTexts.Write(current?.TranslationsJson, WmsItemTexts.NameField, name);
        translations = WmsItemTexts.Write(translations, WmsItemTexts.DescriptionField, description);
        return new WmsItemData(
            clientId,
            input.Number ?? string.Empty,
            input.Number1 ?? string.Empty,
            input.Number2 ?? current?.Number2 ?? string.Empty,
            input.Number3 ?? current?.Number3 ?? string.Empty,
            input.Number4 ?? current?.Number4 ?? string.Empty,
            name.De ?? string.Empty,
            description.De ?? string.Empty,
            translations,
            input.GroupId is { } group && group != Guid.Empty ? WmsItemGroupId.From(group) : null,
            input.CategoryId is { } category && category != Guid.Empty ? WmsItemCategoryId.From(category) : null,
            input.ManufacturerId is { } manufacturer && manufacturer != Guid.Empty ? WmsManufacturerId.From(manufacturer) : null,
            input.UnitNumber,
            input.Price ?? current?.Price ?? 0m,
            input.Volume,
            input.Weight,
            input.Length,
            input.Width,
            input.Height,
            input.MinQuantity,
            input.MaxQuantity,
            input.QuantityPerBox,
            input.QuantityOnPallet ?? current?.QuantityOnPallet ?? 0m,
            input.Color ?? string.Empty,
            input.Material ?? string.Empty,
            input.Owner ?? string.Empty,
            input.IsFifo,
            input.IsLot,
            input.HasAssetNumber ?? current?.HasAssetNumber ?? false,
            input.HasSerialNumbers,
            input.IsWarehouseBox ?? current?.IsWarehouseBox ?? false,
            input.IsActive ?? current?.IsActive ?? true);
    }

    /// <summary>Ansicht für das Portal (Teil 4 B-2).</summary>
    public static WmsItemView View(WmsItem item, WmsItemStock stock, IReadOnlyList<WmsItemPicture> pictures) =>
        new(
            item.Id.Value,
            item.Version,
            item.Number,
            item.Number1,
            WmsItemTexts.Read(item.Name, item.TranslationsJson, WmsItemTexts.NameField),
            WmsItemTexts.Read(item.Description, item.TranslationsJson, WmsItemTexts.DescriptionField),
            item.GroupId?.Value,
            item.CategoryId?.Value,
            item.ManufacturerId?.Value,
            item.Volume,
            item.Width,
            item.Length,
            item.Height,
            item.Weight,
            item.Color,
            item.Material,
            item.Owner,
            item.UnitNumber,
            item.IsFifo,
            item.IsLot,
            item.HasSerialNumbers,
            item.QuantityInBox,
            item.MinQuantity,
            item.MaxQuantity,
            stock.InStock,
            stock.Reserved,
            stock.Available,
            Pictures(pictures));

    /// <summary>Bilder ohne Inhalt; keine gespeicherte Vorschau (B-8).</summary>
    public static IReadOnlyList<WmsPictureInfo> Pictures(IReadOnlyList<WmsItemPicture> pictures) =>
        [.. pictures.Select(picture => new WmsPictureInfo(picture.Id.Value, picture.FileName, picture.Description, picture.ContentType, HasPreview: false))];

    /// <summary>Name eines Herstellers für Meldungen.</summary>
    public static string ManufacturerName(WmsManufacturer manufacturer) =>
        manufacturer.Company.Length > 0 ? manufacturer.Company : manufacturer.Name;
}
