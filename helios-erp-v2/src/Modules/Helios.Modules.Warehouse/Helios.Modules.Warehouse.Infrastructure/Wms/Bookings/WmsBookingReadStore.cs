using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Bookings;

/// <summary>
/// Lesesicht des Buchungsdienstes (8.6): ohne Verfolgung, jede Abfrage über einen Index und begrenzt. Die Kundenartikel
/// tragen eine eigene Id-Art (<see cref="WmsItemId"/>), Bestand und Umlagerung die Guid; verbunden wird deshalb über
/// Listen von Ids in Blöcken zu <see cref="Chunk"/> statt über einen Join.
/// </summary>
internal sealed class WmsBookingReadStore(WarehouseDbContext context) : IWmsBookingReadStore
{
    /// <summary>Höchstens so viele Ids je Abfrage.</summary>
    public const int Chunk = 500;

    /// <summary>Höchstens so viele Kundenartikel eines Lagerkunden bzw. Bestandszeilen liest die Bestandsliste.</summary>
    public const int MaxRows = 20_000;

    public async Task<WmsBookingView?> FindBookingAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var row = await BookingQuery(context.Set<WmsBooking>(), bookingId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row is null
            ? null
            : new WmsBookingView(row.BookingId, row.Kind, row.ClientId?.Value, row.TaskId, row.UserId, row.Origin, row.BookedAt, row.LineCount, row.ResultJson);
    }

    public async Task<(IReadOnlyList<WmsRelocationView> Rows, int Total)> ListOpenRelocationsAsync(
        IReadOnlyCollection<Guid>? clientIds,
        DateTimeOffset? startedBefore,
        Guid? userId,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        Guid[]? itemIds = null;
        if (clientIds is not null)
        {
            if (clientIds.Count == 0)
            {
                return ([], 0);
            }

            var items = new List<Guid>();
            foreach (var chunk in clientIds.Distinct().Chunk(Chunk))
            {
                var typed = chunk.Select(WmsClientId.From).ToArray();
                items.AddRange((await ItemsOfClientsQuery(context.Set<WmsItem>(), typed).ToListAsync(cancellationToken).ConfigureAwait(false))
                    .Select(id => id.Value));
            }

            if (items.Count == 0)
            {
                return ([], 0);
            }

            itemIds = [.. items];
        }

        var query = OpenRelocationsQuery(context.Set<WmsRelocation>(), itemIds, startedBefore, userId);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0)
        {
            return ([], 0);
        }

        var page = await OpenRelocationsPage(query, skip, take).ToListAsync(cancellationToken).ConfigureAwait(false);
        var names = await ItemNamesAsync(page.Select(row => row.ItemId), cancellationToken).ConfigureAwait(false);
        var serialIds = page.Select(row => row.SerialNumberId).OfType<SerialNumberId>().Distinct().ToArray();
        var numbers = serialIds.Length == 0
            ? []
            : await SerialNumbersQuery(context.Set<SerialNumber>(), serialIds)
                .ToDictionaryAsync(row => row.Id, row => row.Number, cancellationToken)
                .ConfigureAwait(false);

        IReadOnlyList<WmsRelocationView> rows = page
            .Select(row =>
            {
                var item = names.GetValueOrDefault(row.ItemId);
                return new WmsRelocationView(
                    row.Id.Value,
                    row.OutBookingId,
                    item?.ClientId.Value,
                    row.ItemId,
                    item?.Number ?? string.Empty,
                    item?.Name ?? string.Empty,
                    row.SerialNumberId?.Value,
                    row.SerialNumberId is { } serial ? numbers.GetValueOrDefault(serial) : null,
                    row.Quantity,
                    row.OpenQuantity,
                    row.FromLocationId.Value,
                    row.StartedAt,
                    row.StartedByUserId);
            })
            .ToList();
        return (rows, total);
    }

    public async Task<(IReadOnlyList<WmsStockView> Rows, int Total)> ListStockAsync(
        Guid clientId,
        Guid? itemId,
        Guid? locationId,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var client = WmsClientId.From(clientId);
        Dictionary<Guid, ItemRow> items;
        List<BalanceRow> balances = [];
        if (locationId is { } location && itemId is null)
        {
            // Ein Ort: zuerst seine Bestandszeilen (tenant_id, location_id, item_id), dann die Kundenartikel des Lagerkunden darunter.
            balances = await BalancesAtQuery(context.Set<StockBalance>(), StorageLocationId.From(location), MaxRows)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            items = (await ItemNamesAsync(balances.Select(row => row.ItemId), cancellationToken).ConfigureAwait(false))
                .Where(pair => pair.Value.ClientId == client)
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            balances = balances.Where(row => items.ContainsKey(row.ItemId)).ToList();
        }
        else
        {
            // Die Kundenartikel des Lagerkunden (tenant_id, client_id), dann ihre Bestandszeilen (tenant_id, item_id).
            var typedItem = itemId is { } id ? WmsItemId.From(id) : (WmsItemId?)null;
            items = (await ClientItemsQuery(context.Set<WmsItem>(), client, typedItem, MaxRows).ToListAsync(cancellationToken).ConfigureAwait(false))
                .ToDictionary(row => row.Id.Value);
            var typedLocation = locationId is { } place ? StorageLocationId.From(place) : (StorageLocationId?)null;
            foreach (var chunk in items.Keys.Chunk(Chunk))
            {
                // Auch über alle Blöcke höchstens MaxRows Bestandszeilen (bekannte Grenze, Bericht WB).
                balances.AddRange(await BalancesOfItemsQuery(context.Set<StockBalance>(), chunk, typedLocation, MaxRows - balances.Count)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false));
                if (balances.Count >= MaxRows)
                {
                    break;
                }
            }
        }

        var ordered = balances
            .Select(row => (Balance: row, Item: items[row.ItemId]))
            .OrderBy(row => row.Item.Number, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Item.Id.Value)
            .ThenBy(row => row.Balance.LocationId.Value)
            .ToList();
        IReadOnlyList<WmsStockView> page = ordered
            .Skip(skip)
            .Take(take)
            .Select(row => new WmsStockView(
                row.Item.Id.Value,
                row.Item.Number,
                row.Item.Name,
                row.Item.HasSerialNumbers,
                row.Balance.LocationId.Value,
                row.Balance.Quantity,
                row.Balance.StockSince))
            .ToList();
        return (page, ordered.Count);
    }

    public async Task<IReadOnlyDictionary<(Guid ItemId, Guid LocationId), int>> CountSerialsAsync(
        IReadOnlyCollection<Guid> itemIds,
        IReadOnlyCollection<Guid> locationIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        ArgumentNullException.ThrowIfNull(locationIds);
        var result = new Dictionary<(Guid ItemId, Guid LocationId), int>();
        var locations = locationIds.Select(id => (StorageLocationId?)StorageLocationId.From(id)).Distinct().ToArray();
        foreach (var chunk in itemIds.Distinct().Chunk(Chunk))
        {
            foreach (var row in await SerialCountQuery(context.Set<SerialNumber>(), chunk, locations).ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                if (row.LocationId is { } location)
                {
                    result[(row.ItemId, location.Value)] = row.Count;
                }
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<WmsReservedView>> ListReservedAsync(Guid clientId, int take, CancellationToken cancellationToken)
    {
        // Die Kundenartikel des Lagerkunden (tenant_id, client_id), dann ihre offenen Auslagerungs-Zeilen
        // (tenant_id, item_id, processing_state) und ihr Bestand (tenant_id, item_id), je in Blöcken.
        var items = (await ClientItemsQuery(context.Set<WmsItem>(), WmsClientId.From(clientId), null, MaxRows)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(row => row.Id.Value);
        var reserved = new Dictionary<Guid, decimal>();
        foreach (var chunk in items.Keys.Chunk(Chunk))
        {
            var typed = chunk.Select(WmsItemId.From).ToArray();
            foreach (var row in await ReservedQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), typed).ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                if (row.Quantity > 0m)
                {
                    reserved[row.ItemId.Value] = row.Quantity;
                }
            }
        }

        var stock = new Dictionary<Guid, decimal>();
        foreach (var chunk in reserved.Keys.Chunk(Chunk))
        {
            foreach (var row in await StockOfItemsQuery(context.Set<StockBalance>(), chunk).ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                stock[row.ItemId] = row.Quantity;
            }
        }

        return reserved
            .Select(pair => new WmsReservedView(pair.Key, items[pair.Key].Number, items[pair.Key].Name, stock.GetValueOrDefault(pair.Key), pair.Value))
            .OrderBy(row => row.ItemNumber, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.ItemId)
            .Take(Math.Max(1, take))
            .ToList();
    }

    private async Task<Dictionary<Guid, ItemRow>> ItemNamesAsync(IEnumerable<Guid> itemIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, ItemRow>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(Chunk))
        {
            var typed = chunk.Select(WmsItemId.From).ToArray();
            foreach (var row in await ItemsByIdQuery(context.Set<WmsItem>(), typed).ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                result[row.Id.Value] = row;
            }
        }

        return result;
    }

    // ---- Abfragen (als SQL-Text getestet) ------------------------------------------------------

    /// <summary>Der Vorgang über den eindeutigen Index <c>(tenant_id, booking_id)</c>.</summary>
    internal static IQueryable<WmsBooking> BookingQuery(IQueryable<WmsBooking> bookings, Guid bookingId) =>
        bookings.AsNoTracking().Where(booking => booking.BookingId == bookingId).Take(1);

    /// <summary>Kundenartikel der Lagerkunden (ohne gelöschte).</summary>
    internal static IQueryable<WmsItemId> ItemsOfClientsQuery(IQueryable<WmsItem> items, WmsClientId[] clientIds) =>
        items.AsNoTracking()
            .Where(item => clientIds.Contains(item.ClientId))
            .Select(item => item.Id)
            .Take(MaxRows);

    /// <summary>Offene Umlagerungen (Index <c>(tenant_id, state, item_id)</c>).</summary>
    internal static IQueryable<WmsRelocation> OpenRelocationsQuery(
        IQueryable<WmsRelocation> relocations,
        Guid[]? itemIds,
        DateTimeOffset? startedBefore,
        Guid? userId)
    {
        var query = relocations.AsNoTracking().Where(relocation => relocation.State == WmsRelocationState.Open);
        if (itemIds is not null)
        {
            query = query.Where(relocation => itemIds.Contains(relocation.ItemId));
        }

        if (startedBefore is { } before)
        {
            query = query.Where(relocation => relocation.StartedAt <= before);
        }

        if (userId is { } user)
        {
            query = query.Where(relocation => relocation.StartedByUserId == user);
        }

        return query;
    }

    /// <summary>Eine Seite, älteste zuerst.</summary>
    internal static IQueryable<WmsRelocation> OpenRelocationsPage(IQueryable<WmsRelocation> query, int skip, int take) =>
        query.OrderBy(relocation => relocation.StartedAt).ThenBy(relocation => relocation.Id).Skip(Math.Max(0, skip)).Take(Math.Max(1, take));

    /// <summary>Nummern der Seriennummern über den Primärschlüssel.</summary>
    internal static IQueryable<SerialRow> SerialNumbersQuery(IQueryable<SerialNumber> serials, SerialNumberId[] ids) =>
        serials.AsNoTracking()
            .Where(serial => ids.Contains(serial.Id))
            .Select(serial => new SerialRow(serial.Id, serial.Number));

    /// <summary>Kundenartikel über den Primärschlüssel.</summary>
    internal static IQueryable<ItemRow> ItemsByIdQuery(IQueryable<WmsItem> items, WmsItemId[] ids) =>
        items.AsNoTracking()
            .Where(item => ids.Contains(item.Id))
            .Select(item => new ItemRow(item.Id, item.ClientId, item.Number, item.Name, item.HasSerialNumbers));

    /// <summary>Kundenartikel eines Lagerkunden nach Nummer, begrenzt.</summary>
    internal static IQueryable<ItemRow> ClientItemsQuery(IQueryable<WmsItem> items, WmsClientId clientId, WmsItemId? itemId, int max)
    {
        var query = items.AsNoTracking().Where(item => item.ClientId == clientId);
        if (itemId is { } id)
        {
            query = query.Where(item => item.Id == id);
        }

        return query
            .OrderBy(item => item.Number)
            .ThenBy(item => item.Id)
            .Take(max)
            .Select(item => new ItemRow(item.Id, item.ClientId, item.Number, item.Name, item.HasSerialNumbers));
    }

    /// <summary>Bestandszeilen eines Orts (Index <c>(tenant_id, location_id, item_id)</c>), begrenzt.</summary>
    internal static IQueryable<BalanceRow> BalancesAtQuery(IQueryable<StockBalance> balances, StorageLocationId locationId, int max) =>
        balances.AsNoTracking()
            .Where(balance => balance.LocationId == locationId && balance.Quantity != 0m)
            .OrderBy(balance => balance.ItemId)
            .Take(max)
            .Select(balance => new BalanceRow(balance.ItemId, balance.LocationId, balance.Quantity, balance.StoredSince));

    /// <summary>Bestandszeilen der Artikel (Index <c>(tenant_id, item_id)</c>), wahlweise eines Orts, begrenzt.</summary>
    internal static IQueryable<BalanceRow> BalancesOfItemsQuery(IQueryable<StockBalance> balances, Guid[] itemIds, StorageLocationId? locationId, int max)
    {
        var query = balances.AsNoTracking().Where(balance => itemIds.Contains(balance.ItemId) && balance.Quantity != 0m);
        if (locationId is { } location)
        {
            query = query.Where(balance => balance.LocationId == location);
        }

        return query
            .OrderBy(balance => balance.ItemId)
            .ThenBy(balance => balance.LocationId)
            .Take(Math.Max(1, max))
            .Select(balance => new BalanceRow(balance.ItemId, balance.LocationId, balance.Quantity, balance.StoredSince));
    }

    /// <summary>Seriennummern an Lager (1, 2) je Artikel und Fach (Index <c>(tenant_id, item_id)</c>).</summary>
    internal static IQueryable<SerialCountRow> SerialCountQuery(IQueryable<SerialNumber> serials, Guid[] itemIds, StorageLocationId?[] locationIds) =>
        serials.AsNoTracking()
            .Where(serial => itemIds.Contains(serial.ItemId)
                && serial.Kind == SerialKind.Serial
                && (serial.State == SerialState.InStock || serial.State == SerialState.InStockReturned)
                && serial.LocationId != null
                && locationIds.Contains(serial.LocationId))
            .GroupBy(serial => new { serial.ItemId, serial.LocationId })
            .Select(group => new SerialCountRow(group.Key.ItemId, group.Key.LocationId, group.Count()));

    /// <summary>
    /// WR-62: Σ max(Menge − geliefert, 0) der Zeilen der Richtung 1 im Stand unter 25 nicht gelöschter WMS-Aufträge,
    /// je Kundenartikel (Index <c>(tenant_id, item_id, processing_state)</c>).
    /// </summary>
    internal static IQueryable<ReservedRow> ReservedQuery(IQueryable<WmsOrderLine> lines, IQueryable<WmsOrder> orders, WmsItemId[] itemIds) =>
        lines.AsNoTracking()
            .Where(line => itemIds.Contains(line.ItemId)
                && line.LineTypeNumber == WmsLineTypes.Issue
                && line.ProcessingState < WmsProcessingState.Completed
                && orders.Any(order => order.Id == line.WmsOrderId))
            .GroupBy(line => line.ItemId)
            .Select(group => new ReservedRow(
                group.Key,
                group.Sum(line => line.Quantity > line.DeliveredQuantity ? line.Quantity - line.DeliveredQuantity : 0m)));

    /// <summary>Bestand je Artikel (Summe über die Orte).</summary>
    internal static IQueryable<StockRow> StockOfItemsQuery(IQueryable<StockBalance> balances, Guid[] itemIds) =>
        balances.AsNoTracking()
            .Where(balance => itemIds.Contains(balance.ItemId))
            .GroupBy(balance => balance.ItemId)
            .Select(group => new StockRow(group.Key, group.Sum(balance => balance.Quantity)));

    internal sealed record ItemRow(WmsItemId Id, WmsClientId ClientId, string Number, string Name, bool HasSerialNumbers);

    internal sealed record BalanceRow(Guid ItemId, StorageLocationId LocationId, decimal Quantity, DateTimeOffset StockSince);

    internal sealed record SerialRow(SerialNumberId Id, string Number);

    internal sealed record SerialCountRow(Guid ItemId, StorageLocationId? LocationId, int Count);

    internal sealed record ReservedRow(WmsItemId ItemId, decimal Quantity);

    internal sealed record StockRow(Guid ItemId, decimal Quantity);
}
