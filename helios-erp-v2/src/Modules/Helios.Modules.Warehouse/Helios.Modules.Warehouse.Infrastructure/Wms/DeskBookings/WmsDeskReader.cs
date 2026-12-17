using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Modules.Warehouse.Infrastructure.Wms.Items;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.DeskBookings;

/// <summary>
/// Leser der Handbuchung über <see cref="WarehouseDbContext"/> (ohne Verfolgung; gelöschte Zeilen und fremde Mandanten
/// blendet der Filter des Kontexts aus). Jede Abfrage ist begrenzt und läuft über einen Index (Entwurf «WMS-Kern» 3.15).
/// </summary>
public sealed class WmsDeskReader(WarehouseDbContext context) : IWmsDeskReader
{
    /// <summary>Höchstens so viele Ids je Abfrage.</summary>
    public const int Chunk = 500;

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsDeskClientDto>> ListClientsAsync(IReadOnlySet<Guid>? visibleClientIds, CancellationToken cancellationToken)
    {
        var query = context.Set<WmsClient>().AsNoTracking().Where(client => client.IsActive);
        if (visibleClientIds is not null)
        {
            if (visibleClientIds.Count == 0)
            {
                return [];
            }

            var ids = visibleClientIds.Select(WmsClientId.From).ToArray();
            query = query.Where(client => ids.Contains(client.Id));
        }

        var rows = await query
            .OrderBy(client => client.Number)
            .ThenBy(client => client.Id)
            .Take(WmsDeskLimits.MaxClients)
            .Select(client => new { client.Id, client.Number, client.Abbreviation, client.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(row => new WmsDeskClientDto(row.Id.Value, row.Number, row.Abbreviation, row.Name)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsDeskGroupDto>> ListGroupsAsync(Guid clientId, int max, CancellationToken cancellationToken)
    {
        if (clientId == Guid.Empty || max <= 0)
        {
            return [];
        }

        var rows = await GroupsQuery(context.Set<WmsItemGroup>(), clientId)
            .Take(max)
            .Select(group => new { group.Id, group.Number, group.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(row => new WmsDeskGroupDto(row.Id.Value, row.Number, row.Name)).ToList();
    }

    /// <inheritdoc />
    public async Task<WmsDeskItemPage> ListItemsAsync(
        Guid clientId,
        string? search,
        Guid? groupId,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var query = ItemsQuery(context.Set<WmsItem>(), clientId, search, groupId);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0 || skip >= total)
        {
            return new WmsDeskItemPage([], total);
        }

        var items = await query
            .OrderBy(item => item.Number)
            .ThenBy(item => item.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new WmsDeskItemPage(await RowsAsync(items, cancellationToken).ConfigureAwait(false), total);
    }

    /// <inheritdoc />
    public async Task<WmsDeskItemRow?> GetItemAsync(Guid itemId, CancellationToken cancellationToken)
    {
        if (itemId == Guid.Empty)
        {
            return null;
        }

        var id = WmsItemId.From(itemId);
        var item = await context.Set<WmsItem>()
            .AsNoTracking()
            .Where(candidate => candidate.Id == id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return item is null ? null : (await RowsAsync([item], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, decimal>> GetReservedAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new Dictionary<Guid, decimal>();
        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(Chunk))
        {
            var typed = chunk.Select(WmsItemId.From).ToArray();
            var rows = await ReservedQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), typed)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.ItemId.Value] = row.Quantity;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, int>> CountSerialsInStockAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var rows = await InStockQuery(context.Set<SerialNumber>(), itemId)
            .Where(serial => serial.LocationId != null)
            .GroupBy(serial => serial.LocationId)
            .Select(group => new { LocationId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Where(row => row.LocationId is not null).ToDictionary(row => row.LocationId!.Value.Value, row => row.Count);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsDeskSerialRow>> ListSerialsInStockAsync(Guid itemId, Guid locationId, int take, CancellationToken cancellationToken)
    {
        var location = (StorageLocationId?)new StorageLocationId(locationId);
        var rows = await InStockQuery(context.Set<SerialNumber>(), itemId)
            .Where(serial => serial.LocationId == location)
            .OrderBy(serial => serial.Number)
            .ThenBy(serial => serial.Id)
            .Take(take)
            .Select(serial => new { serial.Id, serial.Number, serial.ItemId, serial.ClientId, serial.State, serial.LocationId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows
            .Select(row => new WmsDeskSerialRow(row.Id.Value, row.Number, row.ItemId, string.Empty, row.ClientId?.Value, row.State, row.LocationId?.Value))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsDeskSerialRow>> FindSerialsAsync(IReadOnlyCollection<string> numbers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        var result = new List<WmsDeskSerialRow>();
        foreach (var chunk in numbers.Where(number => !string.IsNullOrEmpty(number)).Distinct(StringComparer.Ordinal).Chunk(Chunk))
        {
            var rows = await ByNumbersQuery(context.Set<SerialNumber>(), chunk)
                .Select(serial => new { serial.Id, serial.Number, serial.ItemId, serial.ClientId, serial.State, serial.LocationId })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var itemIds = rows.Select(row => WmsItemId.From(row.ItemId)).Distinct().ToArray();
            var numbersOfItems = await context.Set<WmsItem>()
                .AsNoTracking()
                .Where(item => itemIds.Contains(item.Id))
                .Select(item => new { item.Id, item.Number })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var itemNumbers = numbersOfItems.ToDictionary(item => item.Id.Value, item => item.Number);
            result.AddRange(rows.Select(row => new WmsDeskSerialRow(
                row.Id.Value,
                row.Number,
                row.ItemId,
                itemNumbers.GetValueOrDefault(row.ItemId, string.Empty),
                row.ClientId?.Value,
                row.State,
                row.LocationId?.Value)));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsDeskTaskRow>> ListOpenTasksAsync(Guid clientId, WmsDirection direction, int max, CancellationToken cancellationToken)
    {
        var rows = await OpenTasksQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), clientId, direction)
            .OrderByDescending(row => row.LastLine)
            .Take(max)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(row => new WmsDeskTaskRow(row.TaskId, row.OpenLineCount)).ToList();
    }

    /// <summary>
    /// Gruppen des Lagerkunden nach Reihenfolge, Name und Id wie das Original (<c>usp_ITEM_GetItemGroup.sql:157</c>; Index
    /// <c>(tenant_id, client_id)</c>; gelöschte blendet der Filter des Kontexts aus).
    /// </summary>
    internal static IQueryable<WmsItemGroup> GroupsQuery(IQueryable<WmsItemGroup> groups, Guid clientId)
    {
        var client = WmsClientId.From(clientId);
        return groups.AsNoTracking()
            .Where(group => group.ClientId == client)
            .OrderBy(group => group.SortOrder)
            .ThenBy(group => group.Name)
            .ThenBy(group => group.Id);
    }

    /// <summary>Aktive Kundenartikel des Lagerkunden, gesucht in Nummer, Zusatznummern und Name (Index <c>(tenant_id, client_id, number)</c>).</summary>
    internal static IQueryable<WmsItem> ItemsQuery(IQueryable<WmsItem> items, Guid clientId, string? search, Guid? groupId)
    {
        var client = WmsClientId.From(clientId);
        var result = items.AsNoTracking().Where(item => item.ClientId == client && item.IsActive);
        if (groupId is { } group)
        {
            var typed = (WmsItemGroupId?)WmsItemGroupId.From(group);
            result = result.Where(item => item.GroupId == typed);
        }

        var term = (search ?? string.Empty).Trim();
        if (term.Length > 0)
        {
            var pattern = "%" + StorageLocationRepository.EscapeLike(term) + "%";
            result = result.Where(item =>
                EF.Functions.ILike(item.Number, pattern, "\\")
                || EF.Functions.ILike(item.Number1, pattern, "\\")
                || EF.Functions.ILike(item.Number2, pattern, "\\")
                || EF.Functions.ILike(item.Number3, pattern, "\\")
                || EF.Functions.ILike(item.Number4, pattern, "\\")
                || EF.Functions.ILike(item.Name, pattern, "\\"));
        }

        return result;
    }

    /// <summary>
    /// WR-62: Σ max(Menge − geliefert, 0) der Auslagerungs-Zeilen im Stand unter 25 nicht gelöschter WMS-Aufträge. Eine
    /// Definition mit der Maske «Artikel» (<see cref="WmsStockFigures.ReservedQuery"/>, WS; Nachprüfung W5).
    /// </summary>
    internal static IQueryable<WmsStockFigures.TypedItemQuantity> ReservedQuery(IQueryable<WmsOrderLine> lines, IQueryable<WmsOrder> orders, WmsItemId[] itemIds) =>
        WmsStockFigures.ReservedQuery(lines, orders, itemIds);

    /// <summary>Seriennummern (Art 1) des WMS eines Artikels an Lager (Zustand 1, 2).</summary>
    internal static IQueryable<SerialNumber> InStockQuery(IQueryable<SerialNumber> serials, Guid itemId) =>
        serials.AsNoTracking()
            .Where(serial => serial.ItemId == itemId
                && serial.Origin == DataOrigin.Wms
                && serial.Kind == SerialKind.Serial
                && (serial.State == SerialState.InStock || serial.State == SerialState.InStockReturned));

    /// <summary>Seriennummern (Art 1) des WMS mit diesen Nummern (Index <c>(tenant_id, origin, number)</c>).</summary>
    internal static IQueryable<SerialNumber> ByNumbersQuery(IQueryable<SerialNumber> serials, string[] numbers) =>
        serials.AsNoTracking()
            .Where(serial => serial.Origin == DataOrigin.Wms && serial.Kind == SerialKind.Serial && numbers.Contains(serial.Number));

    /// <summary>
    /// Etappen mit offenen Kundenartikel-Zeilen der Richtung (Stand unter 25) nicht gelöschter WMS-Aufträge des
    /// Lagerkunden, mit Zahl der offenen Zeilen (Index <c>(tenant_id, client_id)</c> der Aufträge, <c>(task_id, sequence)</c>
    /// der Zeilen).
    /// </summary>
    internal static IQueryable<OpenTask> OpenTasksQuery(IQueryable<WmsOrderLine> lines, IQueryable<WmsOrder> orders, Guid clientId, WmsDirection direction)
    {
        var client = WmsClientId.From(clientId);
        var lineType = direction == WmsDirection.Issue ? WmsLineTypes.Issue : WmsLineTypes.Receipt;
        var orderIds = orders.AsNoTracking().Where(order => order.ClientId == client).Select(order => order.Id);
        return lines.AsNoTracking()
            .Where(line => orderIds.Contains(line.WmsOrderId)
                && line.LineTypeNumber == lineType
                && line.ProcessingState < WmsProcessingState.Completed)
            .GroupBy(line => line.TaskId)
            .Select(group => new OpenTask
            {
                TaskId = group.Key,
                OpenLineCount = group.Count(),
                LastLine = group.Max(line => line.CreatedAt),
            });
    }

    /// <summary>Etappe mit Zahl der offenen Zeilen und der jüngsten Zeile.</summary>
    internal sealed class OpenTask
    {
        public Guid TaskId { get; init; }

        public int OpenLineCount { get; init; }

        public DateTimeOffset LastLine { get; init; }
    }

    // Gruppennamen und Bestand der Kundenartikel (je eine Abfrage über die Ids).
    private async Task<IReadOnlyList<WmsDeskItemRow>> RowsAsync(IReadOnlyList<WmsItem> items, CancellationToken cancellationToken)
    {
        var groupIds = items.Select(item => item.GroupId).OfType<WmsItemGroupId>().Distinct().ToArray();
        var groups = groupIds.Length == 0
            ? new Dictionary<Guid, string>()
            : (await context.Set<WmsItemGroup>()
                    .AsNoTracking()
                    .Where(group => groupIds.Contains(group.Id))
                    .Select(group => new { group.Id, group.Name })
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false))
                .ToDictionary(group => group.Id.Value, group => group.Name);
        var itemIds = items.Select(item => item.Id.Value).ToArray();
        var stock = await context.Set<StockBalance>()
            .AsNoTracking()
            .Where(balance => itemIds.Contains(balance.ItemId))
            .GroupBy(balance => balance.ItemId)
            .Select(group => new { ItemId = group.Key, Quantity = group.Sum(balance => balance.Quantity) })
            .ToDictionaryAsync(row => row.ItemId, row => row.Quantity, cancellationToken)
            .ConfigureAwait(false);
        return items
            .Select(item => new WmsDeskItemRow(
                item.Id.Value,
                item.ClientId.Value,
                item.Number,
                item.Name,
                item.GroupId?.Value,
                item.GroupId is { } group ? groups.GetValueOrDefault(group.Value, string.Empty) : string.Empty,
                item.HasSerialNumbers,
                item.HasAssetNumber,
                item.IsActive,
                stock.GetValueOrDefault(item.Id.Value)))
            .ToList();
    }
}
