using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;

/// <summary>
/// Artikelliste (WR-P30, WR-P31; Original <c>GetItem</c>, <c>IT:75-420</c>): Kundenartikel des Lagerkunden des Kontos, nur aktive
/// (<c>usp_WEBAPI_ITEM_GetItem.sql:160</c>), über die Lesesicht von Teil 1 (Index <c>wms_items (tenant_id, client_id, number)</c>).
/// </summary>
public sealed class SearchPortalItemsHandler(
    IPortalAccessGuard guard,
    IWmsItemReadStore store,
    IWmsPriceCalculator prices,
    IPortalClientSettingsRepository clientSettings) : IQueryHandler<PortalItemQuery, PagedResult<PortalItemDto>>
{
    public async Task<Result<PagedResult<PortalItemDto>>> Handle(PortalItemQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemsRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<PagedResult<PortalItemDto>>();
        }

        if (!PortalItemSorts.TryParse(request.SortBy, out var sort))
        {
            return Result.Fail<PagedResult<PortalItemDto>>(PortalCatalogErrors.UnknownSort(request.SortBy));
        }

        var clientId = principal.Value.WmsClientId;
        var size = Math.Clamp(request.PageSize, 1, PortalCatalogLimits.MaxPageSize);
        var page = Math.Clamp(request.Page, 1, PortalCatalogLimits.MaxPage);
        var query = new WmsItemQuery(
            clientId,
            PortalItemViews.Id(request.ItemId),
            PortalItemViews.Text(request.Number),
            PortalItemViews.Text(request.Search),
            PortalItemViews.Id(request.GroupId),
            CategoryId: null,
            PortalItemViews.Id(request.ManufacturerId),
            SerialNumber: null,
            OnlyActive: true,
            PortalItemViews.Availability(request.OnlyAvailable, request.OnlyReserved),
            sort,
            request.Descending);
        var found = await store.SearchAsync(query, (page - 1) * size, size, cancellationToken).ConfigureAwait(false);
        var views = await PortalItemViews.LoadAsync(store, clientId, found.ItemIds, cancellationToken).ConfigureAwait(false);
        var rows = await PortalItemViews.WithPricesAsync(views, clientId, prices, clientSettings, cancellationToken).ConfigureAwait(false);
        return Result.Ok(PagedResult<PortalItemDto>.Create(rows, page, size, found.TotalCount));
    }
}

/// <summary>Ein Artikel (Original <c>GetItem</c> mit <c>intItemID</c>); fremd, unbekannt oder inaktiv: 404 (WR-P23).</summary>
public sealed class GetPortalItemHandler(
    IPortalAccessGuard guard,
    IWmsItemReadStore store,
    IWmsPriceCalculator prices,
    IPortalClientSettingsRepository clientSettings) : IQueryHandler<GetPortalItem, PortalItemDto>
{
    public async Task<Result<PortalItemDto>> Handle(GetPortalItem request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemsRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<PortalItemDto>();
        }

        var clientId = principal.Value.WmsClientId;
        var views = await PortalItemViews.LoadAsync(store, clientId, [request.Id], cancellationToken).ConfigureAwait(false);
        if (views.Count == 0)
        {
            return Result.Fail<PortalItemDto>(PortalErrors.NotFound("Kundenartikel", request.Id));
        }

        var rows = await PortalItemViews.WithPricesAsync(views, clientId, prices, clientSettings, cancellationToken).ConfigureAwait(false);
        return Result.Ok(rows[0]);
    }
}

/// <summary>
/// Artikel anlegen oder ändern (WR-P33, Original <c>EditItem</c>, <c>IT:29-73</c>): nur mit <c>items.edit</c>, nur im Lagerkunden
/// des Kontos (WR-P23; Original ohne Prüfung, <c>usp_WEBAPI_ITEM_SaveItem.sql:343</c>, S9). «Mit Seriennummer» nach Eingabe
/// (Original legt jeden neuen Artikel mit Seriennummer an, <c>:242</c>); die Bilder bleiben unberührt (WF-P14). Ein inaktiver
/// Artikel ist wie beim Lesen unbekannt und bleibt unverändert (das Original aktiviert ihn wieder, <c>:337</c>).
/// </summary>
public sealed class SavePortalItemHandler(IPortalAccessGuard guard, IWmsItemReadStore store, IWmsItemCatalog catalog) : ICommandHandler<SavePortalItem, Guid>
{
    public async Task<Result<Guid>> Handle(SavePortalItem request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemsEdit);
        if (principal.IsFailed)
        {
            return principal.ToResult<Guid>();
        }

        var clientId = principal.Value.WmsClientId;
        if (request.Id is { } id && !await PortalItemViews.IsVisibleAsync(store, clientId, id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(PortalErrors.NotFound("Kundenartikel", id));
        }

        var saved = await catalog.SaveAsync(clientId, request.Id, request.Version, PortalItemInputs.Restrict(request.Input), cancellationToken)
            .ConfigureAwait(false);
        return PortalCatalogErrors.Translate(saved, request.Id, "Kundenartikel");
    }
}

/// <summary>
/// Bild anhängen (WR-P32): nur JPEG oder PNG, an den ersten Bytes erkannt (Teil 1 nähme auch GIF und BMP), höchstens
/// <see cref="PortalSettings.MaxUploadMegabytes"/>; Original als Base64 im Artikel (<c>usp_WEBAPI_ITEM_SaveItem.sql:345-346</c>).
/// Nur an aktive Artikel des Lagerkunden; sonst 404 (WR-P23).
/// </summary>
public sealed class AddPortalItemPictureHandler(IPortalAccessGuard guard, IWmsItemReadStore store, IWmsItemCatalog catalog, PortalSettings settings)
    : ICommandHandler<AddPortalItemPicture, Guid>
{
    public async Task<Result<Guid>> Handle(AddPortalItemPicture request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemsEdit);
        if (principal.IsFailed)
        {
            return principal.ToResult<Guid>();
        }

        var content = request.Content ?? [];
        var limit = PortalPictureRules.MaxBytes(settings);
        if (content.LongLength > limit)
        {
            return Result.Fail<Guid>(PortalErrors.UploadTooLarge($"Ein Bild ist höchstens {limit / PortalCatalogLimits.BytesPerMegabyte} MB gross."));
        }

        var contentType = PortalPictureRules.Detect(content);
        if (contentType is null)
        {
            return Result.Fail<Guid>(PortalErrors.UploadType("Erlaubt sind Bilder im Format JPEG oder PNG."));
        }

        if (!await PortalItemViews.IsVisibleAsync(store, principal.Value.WmsClientId, request.ItemId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(PortalErrors.NotFound("Kundenartikel", request.ItemId));
        }

        var added = await catalog.AddPictureAsync(
                principal.Value.WmsClientId,
                request.ItemId,
                new WmsPictureUpload(request.FileName ?? string.Empty, contentType, request.Description ?? string.Empty, content),
                cancellationToken)
            .ConfigureAwait(false);
        return PortalCatalogErrors.Translate(added, request.ItemId, "Kundenartikel");
    }
}

/// <summary>Bild entfernen (WR-P32); fremdes oder unbekanntes Bild, fremder oder inaktiver Artikel: 404.</summary>
public sealed class RemovePortalItemPictureHandler(IPortalAccessGuard guard, IWmsItemReadStore store, IWmsItemCatalog catalog)
    : ICommandHandler<RemovePortalItemPicture>
{
    public async Task<Result> Handle(RemovePortalItemPicture request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemsEdit);
        if (principal.IsFailed)
        {
            return principal.ToResult();
        }

        if (!await PortalItemViews.IsVisibleAsync(store, principal.Value.WmsClientId, request.ItemId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(PortalErrors.NotFound("Bild", request.PictureId));
        }

        var removed = await catalog.RemovePictureAsync(principal.Value.WmsClientId, request.ItemId, request.PictureId, cancellationToken).ConfigureAwait(false);
        return removed.IsSuccess ? removed : Result.Fail(PortalCatalogErrors.Translate(removed.Errors, request.PictureId, "Bild"));
    }
}

/// <summary>
/// Inhalt eines Bildes (Original Miniatur bei jeder Abfrage, <c>IT:422-454</c>); fremd oder unbekannt: 404, ebenso bei einem
/// inaktiven Artikel (das Original liefert Bilder nur mit dem aktiven Artikel, <c>usp_WEBAPI_ITEM_GetItem.sql:160</c>).
/// </summary>
public sealed class OpenPortalItemPictureHandler(IPortalAccessGuard guard, IWmsItemReadStore store, IWmsItemCatalog catalog)
    : IQueryHandler<OpenPortalItemPicture, WmsPictureContent>
{
    public async Task<Result<WmsPictureContent>> Handle(OpenPortalItemPicture request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemsRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<WmsPictureContent>();
        }

        if (!await PortalItemViews.IsVisibleAsync(store, principal.Value.WmsClientId, request.ItemId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<WmsPictureContent>(PortalErrors.NotFound("Bild", request.PictureId));
        }

        var content = await catalog.OpenPictureAsync(principal.Value.WmsClientId, request.ItemId, request.PictureId, request.Size, cancellationToken)
            .ConfigureAwait(false);
        return content is null
            ? Result.Fail<WmsPictureContent>(PortalErrors.NotFound("Bild", request.PictureId))
            : Result.Ok(content);
    }
}

/// <summary>Gruppen des Lagerkunden (WR-P35; Original <c>GetItemGroup</c>, <c>IT:502-578</c>).</summary>
public sealed class ListPortalItemGroupsHandler(IPortalAccessGuard guard, IWmsItemCatalog catalog)
    : IQueryHandler<ListPortalItemGroups, IReadOnlyList<WmsNamedEntry>>
{
    public async Task<Result<IReadOnlyList<WmsNamedEntry>>> Handle(ListPortalItemGroups request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemGroupsRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<IReadOnlyList<WmsNamedEntry>>();
        }

        return Result.Ok(await catalog.ListGroupsAsync(principal.Value.WmsClientId, PortalItemViews.Text(request.Search), cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Gruppe anlegen oder ändern (WR-P35; Original <c>EditItemGroup</c>, <c>IT:456-500</c>; fremde Id 404, S9).</summary>
public sealed class SavePortalItemGroupHandler(IPortalAccessGuard guard, IWmsItemCatalog catalog) : ICommandHandler<SavePortalItemGroup, Guid>
{
    public async Task<Result<Guid>> Handle(SavePortalItemGroup request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemGroupsEdit);
        if (principal.IsFailed)
        {
            return principal.ToResult<Guid>();
        }

        var saved = await catalog.SaveGroupAsync(principal.Value.WmsClientId, request.Id, PortalItemInputs.Restrict(request.Input), cancellationToken)
            .ConfigureAwait(false);
        return PortalCatalogErrors.Translate(saved, request.Id, "Gruppe");
    }
}

/// <summary>Kategorien des Lagerkunden (WR-P35; Original <c>GetItemCategory</c>, <c>IT:626-701</c>).</summary>
public sealed class ListPortalItemCategoriesHandler(IPortalAccessGuard guard, IWmsItemCatalog catalog)
    : IQueryHandler<ListPortalItemCategories, IReadOnlyList<WmsNamedEntry>>
{
    public async Task<Result<IReadOnlyList<WmsNamedEntry>>> Handle(ListPortalItemCategories request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemCategoriesRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<IReadOnlyList<WmsNamedEntry>>();
        }

        return Result.Ok(await catalog.ListCategoriesAsync(principal.Value.WmsClientId, PortalItemViews.Text(request.Search), cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Kategorie anlegen oder ändern (WR-P35; Original <c>EditItemCategory</c>, <c>IT:580-624</c>; fremde Id 404, S9).</summary>
public sealed class SavePortalItemCategoryHandler(IPortalAccessGuard guard, IWmsItemCatalog catalog) : ICommandHandler<SavePortalItemCategory, Guid>
{
    public async Task<Result<Guid>> Handle(SavePortalItemCategory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ItemCategoriesEdit);
        if (principal.IsFailed)
        {
            return principal.ToResult<Guid>();
        }

        var saved = await catalog.SaveCategoryAsync(principal.Value.WmsClientId, request.Id, PortalItemInputs.Restrict(request.Input), cancellationToken)
            .ConfigureAwait(false);
        return PortalCatalogErrors.Translate(saved, request.Id, "Kategorie");
    }
}

/// <summary>
/// Hersteller des Lagerkunden (WR-P35) mit eigener Funktion <c>manufacturers.read</c> (WR-P17; Original verlangt zum Lesen das
/// Schreibrecht <c>EditManufacturer</c>, <c>IT:777</c>).
/// </summary>
public sealed class ListPortalManufacturersHandler(IPortalAccessGuard guard, IWmsItemCatalog catalog)
    : IQueryHandler<ListPortalManufacturers, IReadOnlyList<WmsManufacturerView>>
{
    public async Task<Result<IReadOnlyList<WmsManufacturerView>>> Handle(ListPortalManufacturers request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ManufacturersRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<IReadOnlyList<WmsManufacturerView>>();
        }

        return Result.Ok(await catalog.ListManufacturersAsync(principal.Value.WmsClientId, PortalItemViews.Text(request.Company), cancellationToken)
            .ConfigureAwait(false));
    }
}

/// <summary>
/// Hersteller anlegen oder ändern (WR-P35; Original <c>EditManufacturer</c>, <c>IT:703-747</c>; fremde Id 404, S9). Land wie bei
/// den Adressen: unbekannt 400, ohne Angabe die Schweiz (Original per <c>LIKE</c>, Vorgabe 756,
/// <c>usp_WEBAPI_ITEM_SaveItemManufacturer.sql:85</c>).
/// </summary>
public sealed class SavePortalManufacturerHandler(IPortalAccessGuard guard, IWmsItemCatalog catalog, IPortalCountryDirectory countries)
    : ICommandHandler<SavePortalManufacturer, Guid>
{
    public async Task<Result<Guid>> Handle(SavePortalManufacturer request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.ManufacturersEdit);
        if (principal.IsFailed)
        {
            return principal.ToResult<Guid>();
        }

        var input = PortalItemInputs.Restrict(request.Input);
        var lookup = await PortalCountryLookup.LoadAsync(countries, principal.Value.Language, cancellationToken).ConfigureAwait(false);
        var country = lookup.Resolve(input.CountryId, "countryId");
        if (country.IsFailed)
        {
            return country.ToResult<Guid>();
        }

        var saved = await catalog.SaveManufacturerAsync(principal.Value.WmsClientId, request.Id, input with { CountryId = country.Value }, cancellationToken)
            .ConfigureAwait(false);
        return PortalCatalogErrors.Translate(saved, request.Id, "Hersteller");
    }
}

/// <summary>Ansichten der Kundenartikel für das Portal (Teil 1 B-2) und Preise nach WR-P34.</summary>
internal static class PortalItemViews
{
    public static Guid? Id(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    public static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// «reserviert» (Bestand &gt; 0 und reserviert &gt; 0) geht «verfügbar» vor: beide zusammen ergeben im Original dieselbe
    /// Bedingung (<c>usp_WEBAPI_ITEM_GetItem.sql:250-266</c>).
    /// </summary>
    public static WmsAvailabilityFilter Availability(bool onlyAvailable, bool onlyReserved) =>
        onlyReserved ? WmsAvailabilityFilter.Reserved : onlyAvailable ? WmsAvailabilityFilter.Available : WmsAvailabilityFilter.None;

    /// <summary>
    /// Ansichten in der Reihenfolge der Ids, nur aktive Kundenartikel des Lagerkunden (fremde und inaktive fallen weg, WR-P23),
    /// mit Bestand, Reservierung (WR-62) und Bildern.
    /// </summary>
    public static async Task<IReadOnlyList<WmsItemView>> LoadAsync(IWmsItemReadStore store, Guid clientId, IReadOnlyList<Guid> itemIds, CancellationToken ct)
    {
        if (itemIds.Count == 0)
        {
            return [];
        }

        var found = (await store.ListByIdsAsync(itemIds, ct).ConfigureAwait(false))
            .Where(item => item.ClientId.Value == clientId && item.IsActive)
            .GroupBy(item => item.Id.Value)
            .ToDictionary(group => group.Key, group => group.First());
        if (found.Count == 0)
        {
            return [];
        }

        var stock = await store.StockAsync([.. found.Keys], ct).ConfigureAwait(false);
        var pictures = await store.PicturesAsync([.. found.Keys], ct).ConfigureAwait(false);
        return [.. itemIds.Distinct().Where(found.ContainsKey).Select(id => WmsItemMapping.View(
            found[id], stock.GetValueOrDefault(id), pictures.TryGetValue(id, out var list) ? list : []))];
    }

    /// <summary>
    /// Der Kundenartikel ist aktiv und gehört dem Lagerkunden (WR-P23). Teil 1 prüft beim Speichern und bei den Bildern nur den
    /// Lagerkunden; das Portal sieht inaktive Artikel nicht (<c>usp_WEBAPI_ITEM_GetItem.sql:160</c>) und ändert sie deshalb auch nicht.
    /// </summary>
    public static async Task<bool> IsVisibleAsync(IWmsItemReadStore store, Guid clientId, Guid itemId, CancellationToken ct) =>
        (await store.ListByIdsAsync([itemId], ct).ConfigureAwait(false))
            .Any(item => item.Id.Value == itemId && item.ClientId.Value == clientId && item.IsActive);

    /// <summary>Preise je Artikel nur, wenn der Lagerkunde «Preise anzeigen» hat (WR-P34); sonst <c>null</c>.</summary>
    public static async Task<IReadOnlyList<PortalItemDto>> WithPricesAsync(
        IReadOnlyList<WmsItemView> views,
        Guid clientId,
        IWmsPriceCalculator prices,
        IPortalClientSettingsRepository clientSettings,
        CancellationToken ct)
    {
        if (views.Count == 0)
        {
            return [];
        }

        var settings = await clientSettings.GetByClientAsync(clientId, ct).ConfigureAwait(false);
        if (settings is not { ShowItemPrices: true })
        {
            return [.. views.Select(view => new PortalItemDto(view, null))];
        }

        var list = await prices.ListItemPricesAsync(clientId, [.. views.Select(view => view.Id)], ct).ConfigureAwait(false);
        var byItem = list.GroupBy(price => price.ItemId).ToDictionary(group => group.Key, group => (IReadOnlyList<WmsItemPrice>)group.ToList());
        return [.. views.Select(view => new PortalItemDto(view, byItem.TryGetValue(view.Id, out var rows) ? rows : []))];
    }
}

/// <summary>Was das Portal an Teil 1 übergibt: nur die Felder des Originals; alles andere bleibt unverändert (<c>null</c>).</summary>
internal static class PortalItemInputs
{
    /// <summary>Felder nach <c>API/Models/ItemModel.cs</c> (WR-P33): ohne Preis, Nummern 2 bis 4, Paletten, Anlage-Nr., Lagerbox, aktiv.</summary>
    public static WmsItemInput Restrict(WmsItemInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input with
        {
            Name = Texts(input.Name),
            Description = Texts(input.Description),
            Number2 = null,
            Number3 = null,
            Number4 = null,
            Price = null,
            QuantityOnPallet = null,
            HasAssetNumber = null,
            IsWarehouseBox = null,
            IsActive = null,
        };
    }

    /// <summary>Gruppe und Kategorie: Nummer, Reihenfolge, Namen (de, en, fr); Art, Zubehör und bestellbar wie in Teil 1.</summary>
    public static WmsNamedEntryInput Restrict(WmsNamedEntryInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input with { Name = Texts(input.Name), TypeNumber = null, IsAccessories = null, IsOrderable = null };
    }

    /// <summary>Hersteller ohne Fax (das Portal kennt es nicht, <c>API/Models/ManufacturerModel.cs</c>).</summary>
    public static WmsManufacturerInput Restrict(WmsManufacturerInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input with { Fax = null };
    }

    // Das Portal kennt Deutsch, Englisch und Französisch; Italienisch bleibt, wie es ist.
    private static WmsTexts Texts(WmsTexts? texts) =>
        texts is null ? new WmsTexts(string.Empty, string.Empty, string.Empty) : texts with { It = null };
}

/// <summary>Bilder im Portal (WR-P32).</summary>
internal static class PortalPictureRules
{
    /// <summary>Höchste Grösse eines Bildes in Bytes (Einstellung, mindestens 1 MB).</summary>
    public static long MaxBytes(PortalSettings settings) => Math.Max(1, settings.MaxUploadMegabytes) * PortalCatalogLimits.BytesPerMegabyte;

    /// <summary>JPEG oder PNG nach den ersten Bytes; sonst <c>null</c>.</summary>
    public static string? Detect(ReadOnlySpan<byte> content)
    {
        var detected = WmsPictureFormat.Detect(content);
        return detected is WmsPictureFormat.Jpeg or WmsPictureFormat.Png ? detected : null;
    }
}

/// <summary>Fehler der Stammdaten-Schnittstelle: 404 von Teil 1 mit dem Portal-Code (WR-P23), Sortierfeld unbekannt.</summary>
internal static class PortalCatalogErrors
{
    public static ValidationError UnknownSort(string? sortBy) =>
        new("sortBy", $"Sortiert wird nur nach {string.Join(", ", PortalItemSorts.All)}.", sortBy);

    public static Result<Guid> Translate(Result<Guid> result, Guid? id, string entity) =>
        result.IsSuccess || id is not { } known ? result : Result.Fail<Guid>(Translate(result.Errors, known, entity));

    /// <summary>«Nicht gefunden» von Teil 1 wird «nicht gefunden» des Portals (ohne Unterschied zwischen fremd und unbekannt).</summary>
    public static IEnumerable<IError> Translate(IEnumerable<IError> errors, Guid id, string entity) =>
        errors.Select(error => error is NotFoundError ? PortalErrors.NotFound(entity, id) : error);
}
