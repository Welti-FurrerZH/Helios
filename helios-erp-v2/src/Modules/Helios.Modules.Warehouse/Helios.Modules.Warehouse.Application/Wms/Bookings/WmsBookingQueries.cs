using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Bookings;

// Abfragen des Buchungsdienstes (8.6): Recht «Kundenartikel ansehen» (4.9); Lagerkunden ausserhalb des Sichtbereichs
// (IWmsClientDirectory) gelten als nicht vorhanden (wie WR-94).

/// <summary>Ein Vorgang, wie er in <c>wms_bookings</c> steht.</summary>
/// <param name="BookingId">Vorgangsschlüssel.</param>
/// <param name="Kind">Art.</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="TaskId">Etappe.</param>
/// <param name="UserId">Benutzer.</param>
/// <param name="Origin">Herkunft.</param>
/// <param name="BookedAt">Zeitpunkt.</param>
/// <param name="LineCount">Zeilen.</param>
/// <param name="ResultJson">Ergebnis (<see cref="WmsBookingRecord"/>).</param>
public sealed record WmsBookingView(
    Guid BookingId,
    WmsBookingKind Kind,
    Guid? ClientId,
    Guid? TaskId,
    Guid? UserId,
    int Origin,
    DateTimeOffset BookedAt,
    int LineCount,
    string ResultJson);

/// <summary>Offene Umlagerung mit Artikel und Seriennummer.</summary>
public sealed record WmsRelocationView(
    Guid RelocationId,
    Guid OutBookingId,
    Guid? ClientId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    Guid? SerialNumberId,
    string? SerialNumber,
    decimal Quantity,
    decimal OpenQuantity,
    Guid FromLocationId,
    DateTimeOffset StartedAt,
    Guid? StartedByUserId);

/// <summary>Bestandszeile eines Kundenartikels.</summary>
public sealed record WmsStockView(
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    bool HasSerialNumbers,
    Guid LocationId,
    decimal Quantity,
    DateTimeOffset StockSince);

/// <summary>Reservierung und Bestand eines Kundenartikels (WR-62).</summary>
public sealed record WmsReservedView(Guid ItemId, string ItemNumber, string ItemName, decimal Stock, decimal Reserved);

/// <summary>Lesesicht des Buchungsdienstes (Umsetzung in der Infrastruktur, ohne Verfolgung, je Abfrage begrenzt).</summary>
public interface IWmsBookingReadStore
{
    /// <summary>Der Vorgang über den eindeutigen Index <c>(tenant_id, booking_id)</c>.</summary>
    Task<WmsBookingView?> FindBookingAsync(Guid bookingId, CancellationToken cancellationToken);

    /// <summary>Offene Umlagerungen (Stand 1), älteste zuerst, geblättert.</summary>
    /// <param name="clientIds">Nur Kundenartikel dieser Lagerkunden; <c>null</c> = alle.</param>
    /// <param name="startedBefore">Nur Ausgänge vor diesem Zeitpunkt.</param>
    /// <param name="userId">Nur Ausgänge dieses Benutzers.</param>
    /// <param name="skip">Übersprungene Zeilen.</param>
    /// <param name="take">Höchstens so viele Zeilen.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<(IReadOnlyList<WmsRelocationView> Rows, int Total)> ListOpenRelocationsAsync(
        IReadOnlyCollection<Guid>? clientIds,
        DateTimeOffset? startedBefore,
        Guid? userId,
        int skip,
        int take,
        CancellationToken cancellationToken);

    /// <summary>Bestand der Kundenartikel eines Lagerkunden nach Artikelnummer und Ort, geblättert.</summary>
    Task<(IReadOnlyList<WmsStockView> Rows, int Total)> ListStockAsync(
        Guid clientId,
        Guid? itemId,
        Guid? locationId,
        int skip,
        int take,
        CancellationToken cancellationToken);

    /// <summary>Seriennummern an Lager (Zustand 1, 2) je Artikel und Fach für die genannten Artikel und Fächer.</summary>
    Task<IReadOnlyDictionary<(Guid ItemId, Guid LocationId), int>> CountSerialsAsync(
        IReadOnlyCollection<Guid> itemIds,
        IReadOnlyCollection<Guid> locationIds,
        CancellationToken cancellationToken);

    /// <summary>Kundenartikel des Lagerkunden mit reservierter Menge &gt; 0 (WR-62), mit Bestand, höchstens <paramref name="take"/>.</summary>
    Task<IReadOnlyList<WmsReservedView>> ListReservedAsync(Guid clientId, int take, CancellationToken cancellationToken);
}

/// <summary>Beleg eines Vorgangs.</summary>
public sealed class GetWmsBookingHandler(
    IWmsBookingReadStore store,
    IWmsItemReader items,
    IWarehouseTreeReader trees,
    IWmsClientDirectory clients,
    ICurrentUser currentUser)
    : IQueryHandler<GetWmsBooking, WmsBookingDto>
{
    /// <inheritdoc />
    public async Task<Result<WmsBookingDto>> Handle(GetWmsBooking request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var booking = await store.FindBookingAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
        if (booking is null || !await WmsBookingQuerySupport.IsVisibleAsync(clients, booking.ClientId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(new NotFoundError("WMS-Vorgang", request.BookingId));
        }

        var record = WmsBookingRecord.TryParse(booking.ResultJson);
        var lines = record?.Lines ?? [];
        var itemIds = lines.Select(line => line.ItemId).Distinct().ToList();
        var names = new Dictionary<Guid, WmsItemSummary>();
        foreach (var chunk in itemIds.Chunk(200))
        {
            foreach (var item in await items.GetManyAsync(chunk, WmsBookingLimits.Language, cancellationToken).ConfigureAwait(false))
            {
                names.TryAdd(item.ItemId, item);
            }
        }

        var tree = lines.Count > 0 ? await trees.LoadAsync(cancellationToken).ConfigureAwait(false) : null;
        return Result.Ok(new WmsBookingDto(
            booking.BookingId,
            booking.Kind,
            WmsBookingTexts.For(booking.Kind),
            booking.ClientId,
            booking.TaskId,
            booking.UserId,
            booking.Origin,
            booking.BookedAt,
            record?.SerialCount ?? 0,
            record?.Quantity ?? 0m,
            lines
                .Select(line => new WmsBookingLineDto(
                    line.LineNumber,
                    line.SerialNumber,
                    line.ItemId,
                    names.TryGetValue(line.ItemId, out var item) ? item.Number : string.Empty,
                    names.TryGetValue(line.ItemId, out var named) ? named.Name : string.Empty,
                    line.Quantity,
                    line.SourceLocationId,
                    WmsBookingQuerySupport.PathOf(tree, line.SourceLocationId),
                    line.TargetLocationId,
                    WmsBookingQuerySupport.PathOf(tree, line.TargetLocationId),
                    line.Text,
                    line.OrderLineId))
                .ToList(),
            record?.Issues ?? [],
            record?.MovementIds ?? []));
    }
}

/// <summary>Offene Umlagerungen («Fehlumlagerungen» ab <c>OpenRelocationWarnDays</c>, WR-46).</summary>
public sealed class ListOpenRelocationsHandler(
    IWmsBookingReadStore store,
    IWarehouseTreeReader trees,
    IWmsClientDirectory clients,
    WmsSettings settings,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<ListOpenRelocations, PagedResult<WmsRelocationRowDto>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<WmsRelocationRowDto>>> Handle(ListOpenRelocations request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyCollection<Guid>? clientIds = visible;
        if (request.ClientId is { } clientId)
        {
            if (visible is not null && !visible.Contains(clientId))
            {
                return Result.Ok(PagedResult<WmsRelocationRowDto>.Empty(request.Page, request.PageSize));
            }

            clientIds = [clientId];
        }

        var now = clock.UtcNow;
        var startedBefore = request.OlderThanDays is { } days ? now.AddDays(-days) : (DateTimeOffset?)null;
        var skip = (request.Page - 1) * request.PageSize;
        var (rows, total) = await store
            .ListOpenRelocationsAsync(clientIds, startedBefore, request.StartedByUserId, skip, request.PageSize, cancellationToken)
            .ConfigureAwait(false);
        var tree = rows.Count > 0 ? await trees.LoadAsync(cancellationToken).ConfigureAwait(false) : null;
        var warnDays = Math.Max(0, settings.OpenRelocationWarnDays);
        var items = rows
            .Select(row =>
            {
                var openDays = Math.Max(0, (int)Math.Floor((now - row.StartedAt).TotalDays));
                return new WmsRelocationRowDto(
                    row.RelocationId,
                    row.OutBookingId,
                    row.ClientId,
                    row.ItemId,
                    row.ItemNumber,
                    row.ItemName,
                    row.SerialNumberId,
                    row.SerialNumber,
                    row.Quantity,
                    row.OpenQuantity,
                    row.FromLocationId,
                    WmsBookingQuerySupport.PathOf(tree, row.FromLocationId),
                    row.StartedAt,
                    row.StartedByUserId,
                    openDays,
                    openDays >= warnDays);
            })
            .ToList();
        return Result.Ok(PagedResult<WmsRelocationRowDto>.Create(items, request.Page, request.PageSize, total));
    }
}

/// <summary>Bestand je Kundenartikel und Ort mit der Zahl der Seriennummern (WR-23: Abweichungen sichtbar).</summary>
public sealed class ListWmsStockHandler(
    IWmsBookingReadStore store,
    IWarehouseTreeReader trees,
    IWmsClientDirectory clients,
    ICurrentUser currentUser)
    : IQueryHandler<ListWmsStock, PagedResult<WmsStockRowDto>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<WmsStockRowDto>>> Handle(ListWmsStock request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        if (!await WmsBookingQuerySupport.IsVisibleAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(new NotFoundError("Lagerkunde", request.ClientId));
        }

        var skip = (request.Page - 1) * request.PageSize;
        var (rows, total) = await store
            .ListStockAsync(request.ClientId, request.ItemId, request.LocationId, skip, request.PageSize, cancellationToken)
            .ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return Result.Ok(PagedResult<WmsStockRowDto>.Create([], request.Page, request.PageSize, total));
        }

        var serialItems = rows.Where(row => row.HasSerialNumbers).ToList();
        var counts = serialItems.Count == 0
            ? new Dictionary<(Guid ItemId, Guid LocationId), int>()
            : await store.CountSerialsAsync(
                    serialItems.Select(row => row.ItemId).Distinct().ToList(),
                    serialItems.Select(row => row.LocationId).Distinct().ToList(),
                    cancellationToken)
                .ConfigureAwait(false);
        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var items = rows
            .Select(row => new WmsStockRowDto(
                row.ItemId,
                row.ItemNumber,
                row.ItemName,
                row.HasSerialNumbers,
                row.LocationId,
                WmsBookingQuerySupport.PathOf(tree, row.LocationId),
                row.Quantity,
                row.HasSerialNumbers ? counts.GetValueOrDefault((row.ItemId, row.LocationId)) : null,
                row.StockSince))
            .ToList();
        return Result.Ok(PagedResult<WmsStockRowDto>.Create(items, request.Page, request.PageSize, total));
    }
}

/// <summary>Reservierte Kundenartikel mit Bestand und verfügbarer Menge (WR-62).</summary>
public sealed class ListReservedItemsHandler(
    IWmsBookingReadStore store,
    IWmsClientDirectory clients,
    ICurrentUser currentUser)
    : IQueryHandler<ListReservedItems, IReadOnlyList<WmsReservedItemDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsReservedItemDto>>> Handle(ListReservedItems request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        if (!await WmsBookingQuerySupport.IsVisibleAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(new NotFoundError("Lagerkunde", request.ClientId));
        }

        var rows = await store.ListReservedAsync(request.ClientId, WmsBookingLimits.MaxReservedItems, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WmsReservedItemDto> items = rows
            .Select(row => new WmsReservedItemDto(row.ItemId, row.ItemNumber, row.ItemName, row.Stock, row.Reserved, row.Stock - row.Reserved))
            .ToList();
        return Result.Ok(items);
    }
}

/// <summary>Gemeinsames der Abfragen.</summary>
internal static class WmsBookingQuerySupport
{
    /// <summary>Lagerkunde im Sichtbereich (leer: Vorgang ohne Lagerkunde, sichtbar).</summary>
    public static async Task<bool> IsVisibleAsync(IWmsClientDirectory clients, Guid? clientId, CancellationToken cancellationToken)
    {
        if (clientId is not { } id)
        {
            return true;
        }

        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        return visible is null || visible.Contains(id);
    }

    /// <summary>Pfad eines Orts (R-L10); leer ohne Ort, die Id bei einem unbekannten.</summary>
    public static string PathOf(LocationTree? tree, Guid? locationId)
    {
        if (locationId is not { } id || id == Guid.Empty)
        {
            return string.Empty;
        }

        var location = StorageLocationId.From(id);
        return tree?.Find(location) is not null ? tree.PathOf(location) : id.ToString();
    }
}
