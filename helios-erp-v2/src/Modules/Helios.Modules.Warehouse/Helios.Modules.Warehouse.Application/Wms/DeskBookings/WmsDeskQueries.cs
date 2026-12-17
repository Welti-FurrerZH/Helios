using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

// Abfragen der Handbuchung (Entwurf «WMS-Kern» 8.9): lesen ohne Verfolgung; Lagerkunde und Fächer nur im Sichtbereich;
// jede Abfrage verlangt warehouse.stock.view und warehouse.wms.deskbookings.view (WR-99).

/// <summary>Lagerkunden der Zeile «Lagerkunde»: aktiv, nicht gelöscht, im Sichtbereich, nach Nummer.</summary>
public sealed class ListWmsDeskClientsHandler(IWmsClientDirectory clients, IWmsDeskReader reader, ICurrentUser currentUser)
    : IQueryHandler<ListWmsDeskClients, IReadOnlyList<WmsDeskClientDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsDeskClientDto>>> Handle(ListWmsDeskClients request, CancellationToken cancellationToken)
    {
        var allowed = WmsDeskAccess.EnsureView(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        return Result.Ok(await reader.ListClientsAsync(visible, cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>
/// Gruppen der Kundenartikel des Lagerkunden für die Auswahl «Artikelgruppe» (Nachzug W6): beide Rechte der Handbuchung,
/// Lagerkunde im Sichtbereich, nach Reihenfolge und Name, höchstens <see cref="WmsDeskLimits.MaxGroups"/>.
/// </summary>
public sealed class ListWmsDeskGroupsHandler(IWmsClientDirectory clients, IWmsDeskReader reader, ICurrentUser currentUser)
    : IQueryHandler<ListWmsDeskGroups, IReadOnlyList<WmsDeskGroupDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsDeskGroupDto>>> Handle(ListWmsDeskGroups request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WmsDeskAccess.EnsureView(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var client = await WmsDeskAccess.GetVisibleClientAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult();
        }

        return Result.Ok(await reader.ListGroupsAsync(request.ClientId, WmsDeskLimits.MaxGroups, cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Kundenartikel des Lagerkunden mit Bestand und reservierter Menge (WR-62).</summary>
public sealed class ListWmsDeskItemsHandler(IWmsClientDirectory clients, IWmsDeskReader reader, ICurrentUser currentUser)
    : IQueryHandler<ListWmsDeskItems, PagedResult<WmsDeskItemDto>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<WmsDeskItemDto>>> Handle(ListWmsDeskItems request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WmsDeskAccess.EnsureView(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var client = await WmsDeskAccess.GetVisibleClientAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult();
        }

        var page = await reader
            .ListItemsAsync(request.ClientId, request.Search, request.GroupId, (request.Page - 1) * request.PageSize, request.PageSize, cancellationToken)
            .ConfigureAwait(false);
        var reserved = await reader.GetReservedAsync(page.Rows.Select(row => row.ItemId).ToList(), cancellationToken).ConfigureAwait(false);
        var items = page.Rows.Select(row => WmsDeskQuerySupport.ToDto(row, reserved)).ToList();
        return Result.Ok(PagedResult<WmsDeskItemDto>.Create(items, request.Page, request.PageSize, page.TotalCount));
    }
}

/// <summary>Ein Kundenartikel (für einen gezogenen Bestandsknoten); <c>null</c>, wenn er keiner ist oder sein Lagerkunde nicht sichtbar ist.</summary>
public sealed class GetWmsDeskItemHandler(IWmsClientDirectory clients, IWmsDeskReader reader, ICurrentUser currentUser)
    : IQueryHandler<GetWmsDeskItem, WmsDeskItemDto?>
{
    /// <inheritdoc />
    public async Task<Result<WmsDeskItemDto?>> Handle(GetWmsDeskItem request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WmsDeskAccess.EnsureView(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var row = await reader.GetItemAsync(request.ItemId, cancellationToken).ConfigureAwait(false);
        if (row is null
            || (await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false) is { } visible && !visible.Contains(row.ClientId)))
        {
            return Result.Ok<WmsDeskItemDto?>(null);
        }

        var reserved = await reader.GetReservedAsync([row.ItemId], cancellationToken).ConfigureAwait(false);
        return Result.Ok<WmsDeskItemDto?>(WmsDeskQuerySupport.ToDto(row, reserved));
    }
}

/// <summary>Quellfächer: Fächer nach WR-94 mit Bestand des Kundenartikels, nach Platzcode, höchstens <c>Take</c>.</summary>
public sealed class ListWmsDeskSourcesHandler(
    IWmsClientDirectory clients,
    IWmsDeskReader reader,
    IWmsDeskLocations locations,
    IStockRepository stock,
    ICurrentUser currentUser)
    : IQueryHandler<ListWmsDeskSources, IReadOnlyList<WmsDeskSourceDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsDeskSourceDto>>> Handle(ListWmsDeskSources request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await WmsDeskQuerySupport.LoadItemAsync(currentUser, clients, reader, request.ItemId, cancellationToken).ConfigureAwait(false);
        if (item.IsFailed)
        {
            return item.ToResult();
        }

        var balances = (await stock.ListOfItemsAsync([request.ItemId], cancellationToken).ConfigureAwait(false))
            .Where(balance => balance.ItemId == request.ItemId && balance.Quantity > 0m)
            .GroupBy(balance => balance.LocationId.Value)
            .ToDictionary(group => group.Key, group => group.Sum(balance => balance.Quantity));
        if (balances.Count == 0)
        {
            return Result.Ok<IReadOnlyList<WmsDeskSourceDto>>([]);
        }

        var context = await locations.LoadAsync(cancellationToken).ConfigureAwait(false);
        var bins = await locations.ListUsableBinsAsync(context, balances.Keys, cancellationToken).ConfigureAwait(false);
        var shown = WmsDeskQuerySupport.Filter(bins, request.Search, searchPath: false).Take(request.Take).ToList();
        if (shown.Count == 0)
        {
            return Result.Ok<IReadOnlyList<WmsDeskSourceDto>>([]);
        }

        var serialCounts = item.Value.HasSerialNumbers
            ? await reader.CountSerialsInStockAsync(request.ItemId, cancellationToken).ConfigureAwait(false)
            : new Dictionary<Guid, int>();
        return Result.Ok<IReadOnlyList<WmsDeskSourceDto>>(shown
            .Select(bin => new WmsDeskSourceDto(bin.LocationId, bin.Code, bin.Path, balances[bin.LocationId], serialCounts.GetValueOrDefault(bin.LocationId)))
            .ToList());
    }
}

/// <summary>Zielfächer nach WR-94, nach Platzcode, gesucht in Platzcode und Pfad.</summary>
public sealed class ListWmsDeskTargetsHandler(IWmsDeskLocations locations, ICurrentUser currentUser)
    : IQueryHandler<ListWmsDeskTargets, IReadOnlyList<WmsDeskTargetDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsDeskTargetDto>>> Handle(ListWmsDeskTargets request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WmsDeskAccess.EnsureView(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var context = await locations.LoadAsync(cancellationToken).ConfigureAwait(false);
        var bins = await locations.ListUsableBinsAsync(context, null, cancellationToken).ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<WmsDeskTargetDto>>(WmsDeskQuerySupport.Filter(bins, request.Search, searchPath: true)
            .Take(request.Take)
            .Select(bin => new WmsDeskTargetDto(bin.LocationId, bin.Code, bin.Path))
            .ToList());
    }
}

/// <summary>Seriennummern des Kundenartikels an Lager (Zustand 1, 2) im Fach, nach Nummer, höchstens 2'000.</summary>
public sealed class ListWmsDeskSerialsHandler(
    IWmsClientDirectory clients,
    IWmsDeskReader reader,
    IWmsDeskLocations locations,
    ICurrentUser currentUser)
    : IQueryHandler<ListWmsDeskSerials, IReadOnlyList<WmsDeskSerialDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsDeskSerialDto>>> Handle(ListWmsDeskSerials request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await WmsDeskQuerySupport.LoadItemAsync(currentUser, clients, reader, request.ItemId, cancellationToken).ConfigureAwait(false);
        if (item.IsFailed)
        {
            return item.ToResult();
        }

        var context = await locations.LoadAsync(cancellationToken).ConfigureAwait(false);
        var facts = await locations.GetFactsAsync(context, [request.LocationId], cancellationToken).ConfigureAwait(false);
        if (!facts.TryGetValue(request.LocationId, out var location) || location.IsDeleted)
        {
            return Result.Fail(WarehouseErrors.LocationNotFound(request.LocationId));
        }

        if (!location.IsInScope)
        {
            return Result.Fail(WarehouseErrors.NotVisible());
        }

        var rows = await reader
            .ListSerialsInStockAsync(request.ItemId, request.LocationId, WmsDeskLimits.MaxSerials, cancellationToken)
            .ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<WmsDeskSerialDto>>(rows
            .Select(row => new WmsDeskSerialDto(row.SerialId, row.Number, row.State, SerialStateRules.Text(row.State, WmsDeskLimits.Language)))
            .ToList());
    }
}

/// <summary>
/// Etappen des Lagerkunden mit offenen Kundenartikel-Zeilen der Richtung, nach Auftragsnummer absteigend (ohne
/// Datumsfenster, wie <c>usp_WARE_GetOrderTaskList</c>); eine fremde Sperre steht in <c>LockedByName</c>.
/// </summary>
public sealed class ListWmsDeskTasksHandler(
    IWmsClientDirectory clients,
    IWmsDeskReader reader,
    IWmsTaskDirectory taskDirectory,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ListWmsDeskTasks, PagedResult<WmsDeskTaskDto>>
{
    /// <summary>Höchstens so viele Etappen je Aufruf von <see cref="IWmsTaskDirectory.GetTasksAsync"/>.</summary>
    public const int TaskChunk = 200;

    /// <inheritdoc />
    public async Task<Result<PagedResult<WmsDeskTaskDto>>> Handle(ListWmsDeskTasks request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WmsDeskAccess.EnsureView(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var client = await WmsDeskAccess.GetVisibleClientAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult();
        }

        // Die Auftragsnummer steht im Auftrag, nicht in wms_tasks: gelesen werden alle Etappen mit offenen Zeilen
        // (höchstens WmsDeskLimits.MaxOpenTasks), sortiert und geblättert wird danach.
        var open = await reader.ListOpenTasksAsync(request.ClientId, request.Direction, WmsDeskLimits.MaxOpenTasks, cancellationToken).ConfigureAwait(false);
        if (open.Count == 0)
        {
            return Result.Ok(PagedResult<WmsDeskTaskDto>.Empty(request.Page, request.PageSize));
        }

        var views = new List<WmsTaskView>(open.Count);
        foreach (var chunk in open.Select(row => row.TaskId).Chunk(TaskChunk))
        {
            views.AddRange(await taskDirectory.GetTasksAsync(chunk, cancellationToken).ConfigureAwait(false));
        }

        var customerIds = views.Select(view => view.CustomerId).OfType<Guid>().Distinct().ToList();
        var customers = customerIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await names.GetCustomersAsync(customerIds, cancellationToken).ConfigureAwait(false)).ToDictionary(customer => customer.Id, customer => customer.Name);
        var openCount = open.ToDictionary(row => row.TaskId, row => row.OpenLineCount);
        var userId = currentUser.Id?.Value;
        var search = (request.Search ?? string.Empty).Trim();
        var rows = views
            .Where(view => !view.IsDeleted && openCount.ContainsKey(view.TaskId))
            .Select(view => new WmsDeskTaskDto(
                view.TaskId,
                view.DossierNumber,
                view.OrderNumber,
                view.TaskNumber,
                view.DateFrom,
                view.CustomerId is { } customerId ? customers.GetValueOrDefault(customerId, string.Empty) : string.Empty,
                openCount[view.TaskId],
                view.LockedByUserId is { } lockedBy && lockedBy != userId ? view.LockedByName : null))
            .Where(row => search.Length == 0 || WmsDeskQuerySupport.MatchesTask(row, search))
            .OrderByDescending(row => row.OrderNumber)
            .ThenByDescending(row => row.TaskNumber)
            .ToList();
        var pageRows = rows.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToList();
        return Result.Ok(PagedResult<WmsDeskTaskDto>.Create(pageRows, request.Page, request.PageSize, rows.Count));
    }
}

/// <summary>
/// Vorschlag «aus Auftrag übernehmen»: je offene Kundenartikel-Zeile der Richtung die offene Menge; beim Auslagern die
/// Quelle, wenn genau ein Fach nach WR-94 Bestand hat. Mehr als 200 offene Zeilen: <c>wms.desk.task_too_large</c> (WR-93).
/// </summary>
public sealed class ProposeWmsDeskLinesHandler(
    IWmsClientDirectory clients,
    IWmsTaskDirectory taskDirectory,
    IWmsDeskLocations locations,
    IStockRepository stock,
    ICurrentUser currentUser)
    : IQueryHandler<ProposeWmsDeskLines, IReadOnlyList<WmsDeskLineProposalDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsDeskLineProposalDto>>> Handle(ProposeWmsDeskLines request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WmsDeskAccess.EnsureView(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var task = await taskDirectory.GetTaskAsync(request.TaskId, cancellationToken).ConfigureAwait(false);
        if (task is null || task.IsDeleted)
        {
            return Result.Fail(new NotFoundError("Etappe", request.TaskId));
        }

        var client = await WmsDeskAccess.GetVisibleClientAsync(clients, task.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return Result.Fail(new NotFoundError("Etappe", request.TaskId));
        }

        var open = (await taskDirectory.ListLinesAsync(request.TaskId, request.Direction, cancellationToken).ConfigureAwait(false))
            .Where(line => line.State < WmsProcessingState.Completed)
            .ToList();
        if (open.Count > WmsDeskLimits.MaxTaskLines)
        {
            return Result.Fail(WarehouseErrors.Rule(
                WmsDeskRuleNames.TaskTooLarge,
                WmsDeskTexts.TaskTooLarge(WmsDeskTexts.TaskLabel(task.OrderNumber, task.TaskNumber))));
        }

        var sources = request.Direction == WmsDirection.Issue && open.Count > 0
            ? await SingleSourcesAsync(open.Select(line => line.ItemId).Distinct().ToList(), cancellationToken).ConfigureAwait(false)
            : new Dictionary<Guid, WmsDeskBin>();
        return Result.Ok<IReadOnlyList<WmsDeskLineProposalDto>>(open
            .Select(line =>
            {
                var source = sources.GetValueOrDefault(line.ItemId);
                return new WmsDeskLineProposalDto(
                    line.LineId,
                    line.ItemId,
                    line.ItemNumber,
                    line.ItemName,
                    line.HasSerialNumbers,
                    Math.Max(0m, line.Quantity - line.DeliveredQuantity),
                    source?.LocationId,
                    source?.Code);
            })
            .ToList());
    }

    // Je Kundenartikel das einzige Fach nach WR-94 mit Bestand; Artikel mit keinem oder mehreren Fächern fehlen.
    private async Task<Dictionary<Guid, WmsDeskBin>> SingleSourcesAsync(IReadOnlyList<Guid> itemIds, CancellationToken cancellationToken)
    {
        var balances = (await stock.ListOfItemsAsync(itemIds, cancellationToken).ConfigureAwait(false))
            .Where(balance => balance.Quantity > 0m)
            .ToList();
        if (balances.Count == 0)
        {
            return [];
        }

        var context = await locations.LoadAsync(cancellationToken).ConfigureAwait(false);
        var bins = (await locations
                .ListUsableBinsAsync(context, balances.Select(balance => balance.LocationId.Value).Distinct().ToList(), cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(bin => bin.LocationId);
        var result = new Dictionary<Guid, WmsDeskBin>();
        foreach (var group in balances.Where(balance => bins.ContainsKey(balance.LocationId.Value)).GroupBy(balance => balance.ItemId))
        {
            var locationsOfItem = group.Select(balance => balance.LocationId.Value).Distinct().ToList();
            if (locationsOfItem.Count == 1)
            {
                result[group.Key] = bins[locationsOfItem[0]];
            }
        }

        return result;
    }
}

/// <summary>Gemeinsames der Abfragen.</summary>
internal static class WmsDeskQuerySupport
{
    /// <summary>Recht, Kundenartikel und sichtbarer Lagerkunde; sonst 403 bzw. 404.</summary>
    public static async Task<Result<WmsDeskItemRow>> LoadItemAsync(
        ICurrentUser currentUser,
        IWmsClientDirectory clients,
        IWmsDeskReader reader,
        Guid itemId,
        CancellationToken cancellationToken)
    {
        var allowed = WmsDeskAccess.EnsureView(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var item = await reader.GetItemAsync(itemId, cancellationToken).ConfigureAwait(false);
        if (item is null
            || (await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false) is { } visible && !visible.Contains(item.ClientId)))
        {
            return Result.Fail(new NotFoundError("Kundenartikel", itemId));
        }

        return Result.Ok(item);
    }

    /// <summary>Zeile mit reservierter Menge.</summary>
    public static WmsDeskItemDto ToDto(WmsDeskItemRow row, IReadOnlyDictionary<Guid, decimal> reserved) =>
        new(
            row.ItemId,
            row.ClientId,
            row.Number,
            row.Name,
            row.GroupId,
            row.GroupName,
            row.HasSerialNumbers,
            row.HasAssetNumber,
            row.Stock,
            reserved.GetValueOrDefault(row.ItemId));

    /// <summary>Fächer, deren Platzcode (und Pfad) den Suchtext enthält; ohne Suchtext alle.</summary>
    public static IEnumerable<WmsDeskBin> Filter(IEnumerable<WmsDeskBin> bins, string? search, bool searchPath)
    {
        var text = (search ?? string.Empty).Trim();
        return text.Length == 0
            ? bins
            : bins.Where(bin => bin.Code.Contains(text, StringComparison.OrdinalIgnoreCase)
                || (searchPath && bin.Path.Contains(text, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Suche in Auftrags-Nr., «‹Nr›-M‹n›», Dossier-Nr. (mit oder ohne Punkte) und Auftraggeber.</summary>
    public static bool MatchesTask(WmsDeskTaskDto row, string search) =>
        WmsDeskTexts.TaskLabel(row.OrderNumber, row.TaskNumber).Contains(search, StringComparison.OrdinalIgnoreCase)
        || row.OrderNumber.ToString(System.Globalization.CultureInfo.InvariantCulture).Contains(search, StringComparison.Ordinal)
        || MatchesDossier(row.DossierNumber, search)
        || row.CustomerName.Contains(search, StringComparison.OrdinalIgnoreCase);

    /// <summary>Dossier-Nr. als Ziffernfolge; Punkte im Suchtext zählen nicht («226.11.04» findet 2261104…).</summary>
    private static bool MatchesDossier(long? number, string search)
    {
        var digits = search.Replace(".", string.Empty, StringComparison.Ordinal);
        return number is { } value && digits.Length > 0
            && value.ToString(System.Globalization.CultureInfo.InvariantCulture).Contains(digits, StringComparison.Ordinal);
    }
}
