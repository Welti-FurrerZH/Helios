using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.History;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.History;

// Quelle des Nachtlaufs und Leser der Paletten (Paket WL; Entwurf «WMS-Kern» WR-80 bis WR-82, 6.6). Gezählt wird in
// der Datenbank (Gruppen je Artikel und Fach), ohne Verfolgung, in Blöcken zu 500 Artikeln.

/// <summary>Stand eines Lagerkunden für WR-80 und Bewegungen für WR-81.</summary>
internal sealed class WmsStockHistorySource(WarehouseDbContext context) : IWmsStockHistorySource
{
    /// <summary>Ids je Abfrage.</summary>
    public const int ChunkSize = 500;

    /// <summary>Höchstens so viele Gruppen (Artikel × Fach) je Lagerkunde.</summary>
    public const int MaxGroups = 200_000;

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ListClientIdsAsync(CancellationToken cancellationToken)
    {
        var ids = await context.Set<WmsClient>()
            .AsNoTracking()
            .OrderBy(client => client.Id)
            .Take(WmsHistoryRules.MaxClients + 1)
            .Select(client => client.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ids.Select(id => id.Value).ToList();
    }

    /// <inheritdoc />
    public async Task<WmsHistorySnapshot> LoadAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var items = await ItemsAsync(context, clientId, cancellationToken).ConfigureAwait(false);

        // Seriennummern im Zustand 1, gruppiert je Artikel und Fach (Index serial_numbers (tenant_id, client_id, state)).
        var serialGroups = await SerialGroups(context, clientId).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (serialGroups.Count > MaxGroups)
        {
            throw new InvalidOperationException($"Der Lagerkunde hat mehr als {MaxGroups} Gruppen von Seriennummern.");
        }

        // Mengenartikel: Bestand > 0 in einem Fach.
        var quantityItems = items.Values.Where(item => !item.HasSerialNumbers).Select(item => item.ItemId).ToList();
        var balances = new List<WmsHistoryBalance>();
        foreach (var chunk in quantityItems.Chunk(ChunkSize))
        {
            balances.AddRange(await BinBalances(context, chunk).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        return ToSnapshot(items, serialGroups, balances);
    }

    /// <summary>
    /// Die Tatsachen für WR-80: je Seriennummer eine Tatsache (Zustand 1) mit «Zubehör» des Artikels; je Bestand eines
    /// Mengenartikels eine Tatsache, jüngste Einlagerung zuerst (die Regel zählt je Artikel das erste Fach). Bestände
    /// von Artikeln, die nicht zum Lagerkunden gehören, fallen weg.
    /// </summary>
    internal static WmsHistorySnapshot ToSnapshot(
        IReadOnlyDictionary<Guid, WmsHistoryItemRow> items,
        IReadOnlyList<WmsHistorySerialGroup> serialGroups,
        IReadOnlyList<WmsHistoryBalance> balances)
    {
        var facts = new List<SerialPalletFact>();
        foreach (var group in serialGroups)
        {
            var isAccessories = items.TryGetValue(group.ItemId, out var item) && item.IsAccessories;
            var fact = new SerialPalletFact(group.ItemId, group.LocationId?.Value, isAccessories, true, SerialState.InStock, 0m);
            facts.AddRange(Enumerable.Repeat(fact, group.Count));
        }

        foreach (var balance in balances
                     .Where(balance => items.ContainsKey(balance.ItemId))
                     .OrderByDescending(balance => balance.StoredSince)
                     .ThenBy(balance => balance.LocationId.Value))
        {
            facts.Add(new SerialPalletFact(balance.ItemId, balance.LocationId.Value, items[balance.ItemId].IsAccessories, false, null, balance.Quantity));
        }

        return new WmsHistorySnapshot(
            facts,
            items.Values.ToDictionary(item => item.ItemId, item => new WmsHistoryItem(item.ItemId, item.Number, item.Name)));
    }

    /// <summary>Die Kundenartikel des Lagerkunden (auch gelöschte, Index <c>wms_items (tenant_id, client_id)</c>) mit «Zubehör».</summary>
    internal static async Task<IReadOnlyDictionary<Guid, WmsHistoryItemRow>> ItemsAsync(WarehouseDbContext context, Guid clientId, CancellationToken cancellationToken)
    {
        var tenantId = context.CurrentTenantId;
        var client = WmsClientId.From(clientId);
        var accessories = await context.Set<WmsItemGroup>()
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(group => group.TenantId == tenantId && group.ClientId == client && group.IsAccessories)
            .Select(group => group.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var accessorySet = accessories.ToHashSet();
        var rows = await context.Set<WmsItem>()
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(item => item.TenantId == tenantId && item.ClientId == client)
            .Select(item => new { item.Id, item.Number, item.Name, item.HasSerialNumbers, item.GroupId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.ToDictionary(
            row => row.Id.Value,
            row => new WmsHistoryItemRow(row.Id.Value, row.Number, row.Name, row.HasSerialNumbers, row.GroupId is { } group && accessorySet.Contains(group)));
    }

    /// <summary>Seriennummern (Herkunft WMS, Art Seriennummer) im Zustand 1 je Artikel und Fach.</summary>
    internal static IQueryable<WmsHistorySerialGroup> SerialGroups(WarehouseDbContext context, Guid clientId)
    {
        var client = (WmsClientId?)WmsClientId.From(clientId);
        return context.Set<SerialNumber>()
            .AsNoTracking()
            .Where(serial => serial.ClientId == client
                && serial.Origin == DataOrigin.Wms
                && serial.Kind == SerialKind.Serial
                && serial.State == SerialState.InStock)
            .GroupBy(serial => new { serial.ItemId, serial.LocationId })
            .Select(group => new WmsHistorySerialGroup(group.Key.ItemId, group.Key.LocationId, group.Count()))
            .Take(MaxGroups + 1);
    }

    /// <summary>Bestände > 0 der Artikel in Fächern (Art 4); Index <c>stock_balances (tenant_id, item_id)</c>.</summary>
    internal static IQueryable<WmsHistoryBalance> BinBalances(WarehouseDbContext context, IReadOnlyCollection<Guid> itemIds) =>
        from balance in context.Set<StockBalance>().AsNoTracking()
        join location in context.Set<StorageLocation>().AsNoTracking() on balance.LocationId equals location.Id
        where itemIds.Contains(balance.ItemId) && balance.Quantity > 0m && location.Kind == StorageLocationKind.Bin
        select new WmsHistoryBalance(balance.ItemId, balance.LocationId, balance.Quantity, balance.StoredSince);
}

/// <summary>Ein Kundenartikel der Historie.</summary>
internal sealed record WmsHistoryItemRow(Guid ItemId, string Number, string Name, bool HasSerialNumbers, bool IsAccessories);

/// <summary>Zahl der Seriennummern je Artikel und Fach.</summary>
internal sealed record WmsHistorySerialGroup(Guid ItemId, StorageLocationId? LocationId, int Count);

/// <summary>Bestand eines Mengenartikels in einem Fach.</summary>
internal sealed record WmsHistoryBalance(Guid ItemId, StorageLocationId LocationId, decimal Quantity, DateTimeOffset StoredSince);

/// <summary>Saldo der Bewegungen je Artikel, Art, Quelle und Ziel bis zum Datum.</summary>
internal sealed record WmsJournalSum(Guid ItemId, StockMovementKind Kind, StorageLocationId? FromLocationId, StorageLocationId? ToLocationId, decimal Quantity);

/// <summary>Vertrag für Teil 2 (Listen L03 bis L05): Summen der Läufe, Paletten heute und zum Datum.</summary>
internal sealed class WmsStockHistoryReader(WarehouseDbContext context, IWmsStockHistorySource source, WmsSettings settings) : IWmsStockHistoryReader
{
    /// <summary>Höchstens so viele Läufe liefert die Liste.</summary>
    public const int MaxRuns = 2_000;

    /// <summary>Höchstens so viele Salden (Artikel × Art × Quelle × Ziel) je Block.</summary>
    public const int MaxJournalSums = 200_000;

    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsStockHistoryTotal>> ListTotalsAsync(Guid clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var rows = await Totals(context, clientId, from, to).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows;
    }

    /// <inheritdoc />
    public async Task<WmsSerialPalletCount> CountSerialPalletsNowAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var snapshot = await source.LoadAsync(clientId, cancellationToken).ConfigureAwait(false);
        var totals = PalletCount.OfSerials(snapshot.Facts);
        return new WmsSerialPalletCount(totals.Pallets, totals.Quantity, totals.LocationCount);
    }

    /// <inheritdoc />
    public async Task<int> CountJournalPalletsAsync(Guid clientId, DateOnly date, CancellationToken cancellationToken)
    {
        var items = await WmsStockHistorySource.ItemsAsync(context, clientId, cancellationToken).ConfigureAwait(false);
        var sums = new List<WmsJournalSum>();
        foreach (var chunk in items.Keys.Chunk(WmsStockHistorySource.ChunkSize))
        {
            var found = await JournalSums(context, chunk, date).ToListAsync(cancellationToken).ConfigureAwait(false);
            if (found.Count > MaxJournalSums)
            {
                throw new InvalidOperationException($"Mehr als {MaxJournalSums} Salden im Lagerjournal eines Blocks.");
            }

            sums.AddRange(found);
        }

        // Nur Fächer zählen (Art 4); auch gelöschte, denn das Journal ist Geschichte.
        var locationIds = sums.SelectMany(sum => new[] { sum.FromLocationId, sum.ToLocationId }).OfType<StorageLocationId>().Distinct().ToList();
        var bins = new HashSet<StorageLocationId>();
        var tenantId = context.CurrentTenantId;
        foreach (var chunk in locationIds.Chunk(WmsStockHistorySource.ChunkSize))
        {
            bins.UnionWith(await context.Set<StorageLocation>()
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(location => location.TenantId == tenantId && chunk.Contains(location.Id) && location.Kind == StorageLocationKind.Bin)
                .Select(location => location.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return PalletCount.OfJournal(ToJournalFacts(sums, items, bins, date), date, settings.JournalPalletsRelocationAtBothBins);
    }

    /// <summary>
    /// Die Salden als Bewegungen für WR-81: Quelle und Ziel nur, wenn sie Fächer sind (sonst leer); «Zubehör» aus dem
    /// Kundenartikel; Valuta = das Datum (die Salden enthalten nur Bewegungen bis dahin).
    /// </summary>
    internal static IReadOnlyList<JournalPalletFact> ToJournalFacts(
        IReadOnlyList<WmsJournalSum> sums,
        IReadOnlyDictionary<Guid, WmsHistoryItemRow> items,
        IReadOnlySet<StorageLocationId> bins,
        DateOnly date)
    {
        Guid? Bin(StorageLocationId? id) => id is { } location && bins.Contains(location) ? location.Value : null;
        return sums
            .Select(sum => new JournalPalletFact(
                sum.ItemId,
                items.TryGetValue(sum.ItemId, out var item) && item.IsAccessories,
                sum.Kind,
                Bin(sum.FromLocationId),
                Bin(sum.ToLocationId),
                sum.Quantity,
                date))
            .ToList();
    }

    /// <summary>Summen der Läufe; Index <c>wms_stock_history_runs (tenant_id, client_id, run_date)</c>.</summary>
    internal static IQueryable<WmsStockHistoryTotal> Totals(WarehouseDbContext context, Guid clientId, DateOnly from, DateOnly to)
    {
        var client = WmsClientId.From(clientId);
        return context.Set<WmsStockHistoryRun>()
            .AsNoTracking()
            .Where(run => run.ClientId == client && run.RunDate >= from && run.RunDate <= to)
            .OrderBy(run => run.RunDate)
            .Take(MaxRuns)
            .Select(run => new WmsStockHistoryTotal(clientId, run.RunDate, run.Pallets, run.TotalQuantity, run.LocationCount));
    }

    /// <summary>Salden der Bewegungen bis zum Datum; Index <c>stock_movements (tenant_id, item_id, value_date)</c>.</summary>
    internal static IQueryable<WmsJournalSum> JournalSums(WarehouseDbContext context, IReadOnlyCollection<Guid> itemIds, DateOnly date) =>
        context.Set<StockMovement>()
            .AsNoTracking()
            .Where(movement => itemIds.Contains(movement.ItemId) && movement.ValueDate <= date)
            .GroupBy(movement => new { movement.ItemId, movement.Kind, movement.FromLocationId, movement.ToLocationId })
            .Select(group => new WmsJournalSum(group.Key.ItemId, group.Key.Kind, group.Key.FromLocationId, group.Key.ToLocationId, group.Sum(movement => movement.Quantity)))
            .Take(MaxJournalSums + 1);
}
