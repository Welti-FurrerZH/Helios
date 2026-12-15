using System.Globalization;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Modules.Warehouse.Infrastructure.Wms.Items;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Clients;

/// <summary>
/// Lesesicht der Lagerkunden (Paket WS): ohne Verfolgung; die Liste über den Index <c>wms_clients (tenant_id, number)</c>,
/// geblättert; Sparten über <c>wms_client_branches (client_id, number)</c>; die Löschsperren über die Indizes der
/// Kundenartikel, Bestände und Zeilen (Kern 3.13). Die Textsuche in Kürzel und Name wirkt ohne eigenen Index auf die
/// wenigen hundert Lagerkunden.
/// </summary>
internal sealed class WmsClientReadStore(WarehouseDbContext context) : IWmsClientReadStore
{
    public async Task<WmsClientPage> SearchAsync(string? search, bool includeDeleted, int skip, int take, CancellationToken ct)
    {
        var query = SearchQuery(Clients(includeDeleted), search);
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        if (total == 0)
        {
            return new WmsClientPage([], 0);
        }

        var clients = await PageQuery(query, Math.Max(0, skip), Math.Max(1, take)).ToListAsync(ct).ConfigureAwait(false);
        return new WmsClientPage(clients, total);
    }

    public Task<WmsClient?> FindAsync(Guid clientId, CancellationToken ct)
    {
        var id = WmsClientId.From(clientId);
        return Clients(includeDeleted: true).FirstOrDefaultAsync(client => client.Id == id, ct);
    }

    public async Task<IReadOnlyList<WmsClient>> ListByIdsAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(clientIds);
        var result = new List<WmsClient>();
        foreach (var chunk in clientIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsClientLimits.MaxChunk))
        {
            var ids = chunk.Select(WmsClientId.From).ToArray();
            result.AddRange(await ByIdsQuery(Clients(includeDeleted: true), ids).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    public Task<WmsClient?> FindByLegacyIdAsync(int legacyId, CancellationToken ct) =>
        Clients(includeDeleted: true).FirstOrDefaultAsync(client => client.LegacyId == legacyId, ct);

    public async Task<IReadOnlyList<WmsClient>> ListForDevicesAsync(int maxRows, CancellationToken ct) =>
        await DevicesQuery(Clients(includeDeleted: false), maxRows).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ListIdsOfDepartmentAsync(Guid departmentId, CancellationToken ct)
    {
        var ids = await Clients(includeDeleted: false)
            .Where(client => client.DepartmentId == departmentId)
            .Select(client => client.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return [.. ids.Select(id => id.Value)];
    }

    public async Task<IReadOnlyList<WmsClientBranch>> ListBranchesAsync(Guid clientId, CancellationToken ct) =>
        await BranchesQuery(context.Set<WmsClientBranch>(), WmsClientId.From(clientId)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<bool> HasStockAsync(Guid clientId, CancellationToken ct)
    {
        var itemIds = await ItemIdsQuery(context.Set<WmsItem>(), WmsClientId.From(clientId)).ToListAsync(ct).ConfigureAwait(false);
        return await new WmsStockFigures(context).AnyStockAsync([.. itemIds.Select(id => id.Value)], ct).ConfigureAwait(false);
    }

    public async Task<bool> HasOpenLinesAsync(Guid clientId, CancellationToken ct)
    {
        var itemIds = await ItemIdsQuery(context.Set<WmsItem>(), WmsClientId.From(clientId)).ToListAsync(ct).ConfigureAwait(false);
        foreach (var chunk in itemIds.Distinct().Chunk(WmsStockFigures.Chunk))
        {
            if (await OpenLinesQuery(context.Set<WmsOrder>(), context.Set<WmsOrderLine>(), chunk).AnyAsync(ct).ConfigureAwait(false))
            {
                return true;
            }
        }

        return false;
    }

    public Task<bool> BranchHasOrdersAsync(Guid clientId, Guid branchId, CancellationToken ct) =>
        BranchOrdersQuery(context.Set<WmsOrder>(), WmsClientId.From(clientId), WmsClientBranchId.From(branchId)).AnyAsync(ct);

    public Task<bool> DistanceBelongsToAsync(Guid clientId, Guid distanceId, CancellationToken ct)
    {
        var client = WmsClientId.From(clientId);
        var distance = WmsPriceDistanceId.From(distanceId);
        return context.Set<WmsPriceDistance>().AsNoTracking().AnyAsync(row => row.Id == distance && row.ClientId == client, ct);
    }

    /// <summary>Lagerkunden des Mandanten; mit gelöschten ohne den Löschfilter, aber mit dem Mandanten.</summary>
    private IQueryable<WmsClient> Clients(bool includeDeleted)
    {
        var clients = context.Set<WmsClient>().AsNoTracking();
        if (!includeDeleted)
        {
            return clients;
        }

        var tenantId = context.CurrentTenantId;
        return clients.IgnoreQueryFilters().Where(client => client.TenantId == tenantId);
    }

    /// <summary>Eine ganze Zahl trifft die Nummer genau, jeder Text Kürzel und Name als Teiltext (Parameter, maskiert).</summary>
    internal static IQueryable<WmsClient> SearchQuery(IQueryable<WmsClient> clients, string? search)
    {
        var term = (search ?? string.Empty).Trim();
        if (term.Length == 0)
        {
            return clients;
        }

        var pattern = "%" + StorageLocationRepository.EscapeLike(term) + "%";
        if (int.TryParse(term, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return clients.Where(client =>
                client.Number == number
                || EF.Functions.ILike(client.Abbreviation, pattern, "\\")
                || EF.Functions.ILike(client.Name, pattern, "\\"));
        }

        return clients.Where(client =>
            EF.Functions.ILike(client.Abbreviation, pattern, "\\") || EF.Functions.ILike(client.Name, pattern, "\\"));
    }

    /// <summary>Eine Seite nach Nummer und Id.</summary>
    internal static IQueryable<WmsClient> PageQuery(IQueryable<WmsClient> query, int skip, int take) =>
        query.OrderBy(client => client.Number).ThenBy(client => client.Id).Skip(skip).Take(take);

    /// <summary>Lagerkunden nach Id über den Primärschlüssel.</summary>
    internal static IQueryable<WmsClient> ByIdsQuery(IQueryable<WmsClient> clients, WmsClientId[] ids) =>
        clients.Where(client => ids.Contains(client.Id));

    /// <summary>Geräteauswahl: aktiv, mit Kürzel, nach Kürzel, begrenzt.</summary>
    internal static IQueryable<WmsClient> DevicesQuery(IQueryable<WmsClient> clients, int maxRows) =>
        clients.Where(client => client.IsActive && client.Abbreviation != string.Empty)
            .OrderBy(client => client.Abbreviation)
            .ThenBy(client => client.Number)
            .Take(Math.Max(1, maxRows));

    /// <summary>Sparten des Lagerkunden nach Nummer.</summary>
    internal static IQueryable<WmsClientBranch> BranchesQuery(IQueryable<WmsClientBranch> branches, WmsClientId clientId) =>
        branches.AsNoTracking().Where(branch => branch.ClientId == clientId).OrderBy(branch => branch.Number);

    /// <summary>Ids der Kundenartikel des Lagerkunden über <c>wms_items (tenant_id, client_id, number)</c>.</summary>
    internal static IQueryable<WmsItemId> ItemIdsQuery(IQueryable<WmsItem> items, WmsClientId clientId) =>
        items.AsNoTracking().Where(item => item.ClientId == clientId).Select(item => item.Id);

    /// <summary>
    /// WR-04: offene Zeilen (Stand unter 25) nicht gelöschter WMS-Aufträge zu den Kundenartikeln, über
    /// <c>wms_order_lines (tenant_id, item_id, processing_state)</c>.
    /// </summary>
    internal static IQueryable<WmsOrderLine> OpenLinesQuery(IQueryable<WmsOrder> orders, IQueryable<WmsOrderLine> lines, WmsItemId[] itemIds) =>
        lines.AsNoTracking().Where(line =>
            itemIds.Contains(line.ItemId)
            && line.ProcessingState < WmsProcessingState.Completed
            && orders.Any(order => order.Id == line.WmsOrderId));

    /// <summary>WR-03: nicht gelöschte WMS-Aufträge der Sparte (über <c>wms_orders (tenant_id, client_id)</c>).</summary>
    internal static IQueryable<WmsOrder> BranchOrdersQuery(IQueryable<WmsOrder> orders, WmsClientId clientId, WmsClientBranchId branchId) =>
        orders.AsNoTracking().Where(order => order.ClientId == clientId && order.ClientBranchId == branchId);
}
