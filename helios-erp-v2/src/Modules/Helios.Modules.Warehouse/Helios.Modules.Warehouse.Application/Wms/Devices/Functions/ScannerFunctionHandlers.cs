using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Functions;

/// <summary>Lagerkunden für «Hinzufügen» über Teil 1 (<see cref="IWmsClientDirectory.ListForDevicesAsync"/>).</summary>
public sealed class ListScannerClientsHandler(IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<ListScannerClients, IReadOnlyList<ScannerOptionDto>>
{
    public async Task<Result<IReadOnlyList<ScannerOptionDto>>> Handle(ListScannerClients request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.Edit);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var options = await clients.ListForDevicesAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ScannerOptionDto> result = [.. options
            .OrderBy(client => client.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(client => client.Abbreviation, StringComparer.OrdinalIgnoreCase)
            .Select(client => new ScannerOptionDto(client.Id, client.Name.Length > 0 ? client.Name : client.Abbreviation))];
        return Result.Ok(result);
    }
}

/// <summary>Gruppen eines Lagerkunden über Teil 1 (<see cref="IWmsItemCatalog.ListGroupOptionsAsync"/>), nach Name.</summary>
public sealed class ListScannerGroupsHandler(IWmsItemCatalog catalog, ICurrentUser currentUser)
    : IQueryHandler<ListScannerGroups, IReadOnlyList<ScannerOptionDto>>
{
    public async Task<Result<IReadOnlyList<ScannerOptionDto>>> Handle(ListScannerGroups request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.Edit);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var groups = await catalog.ListGroupOptionsAsync(request.ClientId, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ScannerOptionDto> result = [.. groups
            .OrderBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => group.Id)
            .Select(group => new ScannerOptionDto(group.Id, group.Name))];
        return Result.Ok(result);
    }
}

/// <summary>
/// Kundenartikel einer Gruppe über die Lesesicht von Teil 1 (<see cref="IWmsItemReadStore"/>): aktive Artikel mit
/// Seriennummern (berichtigt: das Original bot jeden Artikel an, Teil 1 lehnt das Erfassen für die übrigen ab).
/// </summary>
/// <remarks>
/// Der Filter «nur mit Seriennummern» (<see cref="WmsItemQuery.OnlySerialItems"/>) wirkt in der Abfrage vor der Grenze
/// von 500 Treffern nach Nummer (<c>WmsItemLimits.MaxDeviceOptions</c>); vorher blieben die Artikel mit Seriennummern
/// erst nach der Grenze, und in grossen Gruppen konnten welche fehlen (Abgleich T3, S4 P5).
/// </remarks>
public sealed class ListScannerItemsHandler(IWmsItemReadStore store, ICurrentUser currentUser)
    : IQueryHandler<ListScannerItems, IReadOnlyList<ScannerOptionDto>>
{
    public async Task<Result<IReadOnlyList<ScannerOptionDto>>> Handle(ListScannerItems request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.Edit);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var known = await store.MasterDataAsync([request.GroupId], [], [], cancellationToken).ConfigureAwait(false);
        if (!known.Groups.TryGetValue(request.GroupId, out var group))
        {
            return Result.Ok<IReadOnlyList<ScannerOptionDto>>([]);
        }

        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim();
        var query = new WmsItemQuery(
            group.ClientId.Value, null, null, search, request.GroupId, null, null, null, OnlyActive: true,
            WmsAvailabilityFilter.None, WmsItemSort.Number, Descending: false, OnlySerialItems: true);
        var page = await store.SearchAsync(query, 0, WmsItemLimits.MaxDeviceOptions, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WmsItem> items = page.ItemIds.Count == 0 ? [] : await store.ListByIdsAsync(page.ItemIds, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ScannerOptionDto> result = [.. items
            .Where(item => item.HasSerialNumbers)
            .Select(item => (
                Id: item.Id.Value,
                item.Number,
                Name: WmsItemTexts.Pick(item.Name, item.TranslationsJson, WmsItemTexts.NameField, WmsValues.DefaultLanguage)))
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Number, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Id)
            .Select(item => new ScannerOptionDto(item.Id, ScannerFunctionSupport.ItemLabel(item.Number, item.Name)))];
        return Result.Ok(result);
    }
}

/// <summary>
/// WR-S40: Artikelwahl auf der eigenen Liste «Hinzufügen». Prüft über Teil 1 Lagerkunde (Kürzel, aktiv) und
/// Kundenartikel (aktiv, des Lagerkunden, mit Seriennummern); <see cref="ScanDraft.SelectItem"/> leert die Liste bei
/// einem Wechsel. Ohne Artikel wählt <see cref="ScanDraft.SelectClient"/> nur den Lagerkunden (Artikel und Liste fallen
/// weg). Eine Speicherung (<c>UnitOfWorkBehavior</c>).
/// </summary>
public sealed class SelectScannerItemHandler(
    IScanDraftRepository drafts,
    IScanDraftViews views,
    IWmsClientDirectory clients,
    IWmsItemReader items,
    IDateTimeProvider clock,
    ICurrentUser currentUser) : ICommandHandler<SelectScannerItem, ScanDraftDto>
{
    public async Task<Result<ScanDraftDto>> Handle(SelectScannerItem request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var access = await ScanDraftAccess.OwnDraftWithRightAsync(drafts, currentUser, request.DraftId, cancellationToken).ConfigureAwait(false);
        if (access.IsFailed)
        {
            return access.ToResult<ScanDraftDto>();
        }

        var (_, draft) = access.Value;
        if (draft.Function != ScanFunction.AddSerials)
        {
            return Result.Fail(WmsErrors.Rule(ScanRuleNames.FunctionInvalid, "Einen Artikel wählt man nur in «Hinzufügen»."));
        }

        var client = await clients.GetAsync(request.ClientId, cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsDeleted || !client.IsActive || string.IsNullOrWhiteSpace(client.Abbreviation))
        {
            return Result.Fail(WmsErrors.Rule(
                ScannerFunctionRuleNames.ClientNotAvailable,
                "Diesen Lagerkunden gibt es am Gerät nicht (ohne Kürzel, inaktiv oder gelöscht)."));
        }

        if (request.ItemId is { } itemId)
        {
            var item = (await items.GetManyAsync([itemId], WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(found => found.ItemId == itemId);
            if (ScannerFunctionSupport.RefuseItem(item, request.ClientId) is { } refused)
            {
                return Result.Fail(WmsErrors.Rule(ScannerFunctionRuleNames.ItemNotSelectable, refused));
            }
        }

        bool changed;
        try
        {
            // Ohne Artikel nur der Lagerkunde (Mandant oder Gruppe gewechselt, AddViewModel.cs:383-398).
            changed = request.ItemId is { } chosen
                ? draft.SelectItem(request.ClientId, chosen)
                : draft.SelectClient(request.ClientId);
        }
        catch (BusinessRuleViolationException exception)
        {
            return Result.Fail(WmsErrors.FromException(exception));
        }

        return await views.BuildAsync(draft, changed ? clock.UtcNow : null, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Gemeinsame Texte und Prüfungen des Pakets S4.</summary>
internal static class ScannerFunctionSupport
{
    /// <summary>Anzeige eines Kundenartikels «Artikelnummer Bezeichnung» (<c>GetClientGroupItem.sql:47</c>).</summary>
    public static string ItemLabel(string number, string name) => $"{number} {name}".Trim();

    /// <summary>Grund, warum der Kundenartikel in «Hinzufügen» nicht wählbar ist; <c>null</c> = wählbar.</summary>
    public static string? RefuseItem(WmsItemSummary? item, Guid clientId)
    {
        if (item is null || item.IsDeleted)
        {
            return "Diesen Kundenartikel gibt es nicht.";
        }

        if (item.ClientId != clientId)
        {
            return $"Der Artikel {item.Number} gehört einem anderen Lagerkunden.";
        }

        if (!item.IsActive)
        {
            return $"Der Artikel {item.Number} ist nicht aktiv.";
        }

        return item.HasSerialNumbers ? null : $"Der Artikel {item.Number} führt keine Seriennummern.";
    }
}
