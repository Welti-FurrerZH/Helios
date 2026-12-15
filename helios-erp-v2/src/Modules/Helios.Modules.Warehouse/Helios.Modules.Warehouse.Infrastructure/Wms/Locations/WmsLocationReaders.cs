using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Locations;

// Leser der Lagerorte des WMS (Paket WL; Entwurf «WMS-Kern» 3.7, 6.6). Ohne Verfolgung, begrenzt, über Primärschlüssel
// bzw. Indizes; Listen von Ids in Blöcken zu 500.

/// <summary>Platzcode und Pfad von Orten: liest die Kette über die Eltern (auch gelöschte Orte, für die Historie).</summary>
internal sealed class WmsLocationCodes(WarehouseDbContext context, IWarehouseTreeReader trees) : IWmsLocationCodes
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, WmsLocationCodeInfo>> GetAsync(
        IReadOnlyCollection<Guid> locationIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        var wanted = locationIds.Where(id => id != Guid.Empty).Distinct().Select(StorageLocationId.From).ToList();
        var rows = await LoadChainsAsync(context, wanted, cancellationToken).ConfigureAwait(false);
        var result = new Dictionary<Guid, WmsLocationCodeInfo>(wanted.Count);
        foreach (var id in wanted)
        {
            if (WmsLocationCodeBuilder.Build(rows, id) is { } info)
            {
                result[id.Value] = info;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsLocationCodeInfo>> ListBinsUnderAsync(Guid locationId, int maxRows, CancellationToken cancellationToken)
    {
        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var root = StorageLocationId.From(locationId);
        if (tree.Find(root) is not { } node)
        {
            return [];
        }

        var bins = tree.DescendantsOf(root)
            .Select(tree.Find)
            .Where(child => child is { Kind: StorageLocationKind.Bin })
            .Select(child => child!.Id)
            .ToList();
        if (node.Kind == StorageLocationKind.Bin)
        {
            bins.Insert(0, node.Id);
        }

        // Eine Zeile mehr als erlaubt zeigt dem Aufrufer die Überschreitung.
        var take = bins.Take(Math.Max(0, maxRows) + 1).ToList();
        var codes = await GetAsync(take.Select(id => id.Value).ToList(), cancellationToken).ConfigureAwait(false);
        return take.Where(id => codes.ContainsKey(id.Value)).Select(id => codes[id.Value]).ToList();
    }

    /// <summary>Die Orte und ihre Vorfahren (höchstens <see cref="WmsLocationCodeBuilder.MaxDepth"/> Ebenen).</summary>
    internal static async Task<IReadOnlyDictionary<StorageLocationId, WmsLocationRow>> LoadChainsAsync(
        WarehouseDbContext context,
        IReadOnlyCollection<StorageLocationId> ids,
        CancellationToken cancellationToken)
    {
        var rows = new Dictionary<StorageLocationId, WmsLocationRow>();
        var pending = ids.Distinct().ToList();
        for (var depth = 0; depth < WmsLocationCodeBuilder.MaxDepth && pending.Count > 0; depth++)
        {
            foreach (var chunk in pending.Chunk(WmsLocationLimits.ChunkSize))
            {
                foreach (var row in await Rows(context, chunk).ToListAsync(cancellationToken).ConfigureAwait(false))
                {
                    rows[row.Id] = row;
                }
            }

            pending = pending
                .Select(id => rows.TryGetValue(id, out var row) ? row.ParentId : null)
                .OfType<StorageLocationId>()
                .Where(parent => !rows.ContainsKey(parent))
                .Distinct()
                .ToList();
        }

        return rows;
    }

    /// <summary>Die Abfrage eines Blocks: Primärschlüssel, Mandant ausdrücklich (Filter aus, damit gelöschte Orte mitkommen).</summary>
    internal static IQueryable<WmsLocationRow> Rows(WarehouseDbContext context, IReadOnlyCollection<StorageLocationId> ids)
    {
        var tenantId = context.CurrentTenantId;
        return context.Set<StorageLocation>()
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(location => location.TenantId == tenantId && ids.Contains(location.Id))
            .Select(location => new WmsLocationRow(
                location.Id,
                location.ParentId,
                location.Kind,
                location.Name,
                location.Number,
                location.Abbreviation,
                location.IsWmsWarehouse,
                location.IsDeleted));
    }
}

/// <summary>Kennzeichen «WMS-Lagerhaus» (Teil 2 WR-M70, WR-94).</summary>
internal sealed class WmsLocationAdmin(WarehouseDbContext context, IWmsLocationCodes codes) : IWmsLocationAdmin
{
    /// <summary>Höchstens so viele WMS-Lagerhäuser liest die Liste.</summary>
    public const int MaxWarehouses = 1_000;

    /// <inheritdoc />
    public async Task<bool> IsWmsWarehouseAsync(Guid locationId, CancellationToken cancellationToken)
    {
        var found = await codes.GetAsync([locationId], cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(locationId, out var info) && !info.IsDeleted && info.IsWmsWarehouse;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListWmsWarehouseIdsAsync(CancellationToken cancellationToken)
    {
        var ids = await WmsWarehouses(context).ToListAsync(cancellationToken).ConfigureAwait(false);
        return ids.Select(id => id.Value).ToList();
    }

    /// <summary>Die nicht gelöschten Lagerhäuser mit Kennzeichen (begrenzt).</summary>
    internal static IQueryable<StorageLocationId> WmsWarehouses(WarehouseDbContext context) =>
        context.Set<StorageLocation>()
            .AsNoTracking()
            .Where(location => location.Kind == StorageLocationKind.Warehouse && location.IsWmsWarehouse)
            .OrderBy(location => location.Id)
            .Take(MaxWarehouses)
            .Select(location => location.Id);
}

/// <summary>Orte mit Seriennummern (WR-35).</summary>
internal sealed class WmsLocationUsage(WarehouseDbContext context) : IWmsLocationUsage
{
    /// <inheritdoc />
    public async Task<IReadOnlySet<StorageLocationId>> LocationsWithSerialsAsync(
        IReadOnlyCollection<StorageLocationId> locationIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        var result = new HashSet<StorageLocationId>();
        foreach (var chunk in locationIds.Distinct().Chunk(WmsLocationLimits.ChunkSize))
        {
            var found = await Query(context, chunk).ToListAsync(cancellationToken).ConfigureAwait(false);
            result.UnionWith(found.OfType<StorageLocationId>());
        }

        return result;
    }

    /// <summary>Die belegten Orte eines Blocks (Index <c>serial_numbers (tenant_id, location_id)</c>).</summary>
    internal static IQueryable<StorageLocationId?> Query(WarehouseDbContext context, IReadOnlyCollection<StorageLocationId> ids)
    {
        var nullable = ids.Select(id => (StorageLocationId?)id).ToList();
        return context.Set<SerialNumber>()
            .AsNoTracking()
            .Where(serial => serial.LocationId != null && nullable.Contains(serial.LocationId))
            .Select(serial => serial.LocationId)
            .Distinct();
    }
}
