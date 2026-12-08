using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Domain.Counters;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt das Kundenlager (Befehl <c>customer-goods</c>; Entwurf Kundenlager 7, 8.7; Gesamtplan 5 Lauf 3):
/// <c>tblCustRentGoods</c> (rund 126'000 Güter) und <c>tblCustRentGoodsJournal</c> (rund 118'000 Zeilen), dazu
/// den Zähler <c>GOODS_UNo</c> aus <c>xst_AutoId</c>. Vorher: <c>customers</c>, <c>identity</c>, <c>orders</c>,
/// <c>warehouse-locations</c>, <c>rent-accounts</c>.
/// </summary>
/// <remarks>
/// <list type="number">
/// <item>Güter vor dem Journal (Fremdschlüssel), je 5'000 Zeilen gespeichert; die Dateien werden gestreamt.</item>
/// <item><c>customer_storage_positions</c> aus den Zeilen der Art 2 mit Auftragsposition.</item>
/// <item>Belegung der Orte über <see cref="IOccupancyWriter"/> (einzige Quelle, G-W04).</item>
/// <item>Zähler «goods-unique» auf das Grösste aus GOODS_UNo, höchster Nr. und bisherigem Stand (nie gesenkt).</item>
/// </list>
/// Wiederholbar: Eine übernommene Zeile (alter Schlüssel) bleibt unverändert, nur fehlende kommen dazu. Der
/// Bericht nennt nur alte Schlüssel und Zahlen.
/// </remarks>
public static class CustomerGoodsImport
{
    public const string Command = "customer-goods";

    public const string CounterFile = "xst_AutoId.json";

    /// <summary>Höchstens so viele Güter je Mandant (Altsystem: rund 126'000).</summary>
    public const int MaxGoods = 1_000_000;

    /// <summary>Höchstens so viele übernommene Mietkonto-Zeilen je Mandant (Altsystem: rund 75'000).</summary>
    public const int MaxLines = 1_000_000;

    /// <summary>Höchstens so viele Belegungen bzw. verknüpfte Positionen je Mandant.</summary>
    public const int MaxRows = 1_000_000;

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    /// <summary>Stand von <c>GOODS_UNo</c> im Export; <c>null</c>, wenn er fehlt.</summary>
    internal static async Task<long?> ReadLegacyCounterAsync(string path, CancellationToken cancellationToken)
    {
        var rows = await OrderRowReader.ReadAllAsync(path, LegacyRentCounterRow.Parse, cancellationToken);
        return rows.FirstOrDefault(row => string.Equals(row.TableName, CustomerGoodsLegacyValues.UniqueCounterKey, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var goodsPath = OrderImportRunner.RequireFile(exportDirectory, LegacyGoodRow.FileName);
        var journalPath = OrderImportRunner.RequireFile(exportDirectory, LegacyGoodsJournalRow.FileName);
        var counterPath = OrderImportRunner.RequireFile(exportDirectory, CounterFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblCustRentGoods, tblCustRentGoodsJournal, xst_AutoId (" + CustomerGoodsLegacyValues.UniqueCounterKey + ")",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var orders = services.GetRequiredService<OrderDbContext>();
        var occupancy = services.GetRequiredService<IOccupancyWriter>();
        var flow = new CustomerGoodsImportFlow
        {
            Run = run,
            Customers = await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken),
            Users = await OrderImportLookups.UsersAsync(systemAdmin, cancellationToken),
            Locations = await WarehouseImportLookups.LocationIndexAsync(warehouse, tenantId, cancellationToken),
            Lines = await LinesAsync(warehouse, tenantId, cancellationToken),
            LegacyCounter = await ReadLegacyCounterAsync(counterPath, cancellationToken),
            LoadGoods = token => GoodsAsync(warehouse, tenantId, token),
            LoadJournalIds = (ids, token) => JournalIdsAsync(warehouse, tenantId, ids, token),
            LoadOrders = async (ids, token) => (await RentImportLookups.OrdersAsync(orders, tenantId, ids, token))
                .ToDictionary(order => order.Key, order => new OrderTarget(order.Value.Id, order.Value.IsDeleted)),
            LoadLinkedPositions = token => LinkedPositionsAsync(warehouse, tenantId, token),
            LoadOccupancy = token => OccupancyAsync(warehouse, tenantId, token),
            LoadCounter = token => CounterQuery(warehouse, tenantId).FirstOrDefaultAsync(token),
            AddGood = good => warehouse.Add(good),
            AddJournalEntry = entry => warehouse.Add(entry),
            AddPosition = position => warehouse.Add(position),
            ReplaceOccupancy = (locationIds, token) => occupancy.ReplaceAsync(locationIds, token),

            // Eine Anweisung, die nie senkt (Muster rent-history-counter).
            RaiseCounter = (target, token) => warehouse.Database.ExecuteSqlRawAsync(
                RentHistoryCounterImport.UpsertSqlFor(warehouse),
                [tenantId, WarehouseCounterKeys.GoodsUnique, target],
                token),
            Save = async token => await warehouse.SaveChangesAsync(token),
            Clear = () => warehouse.ChangeTracker.Clear(),
        };

        await flow.RunAsync(goodsPath, journalPath, cancellationToken);
        return report;
    }

    /// <summary>
    /// Die übernommenen Mietkonto-Zeilen (alter Schlüssel) mit der Art ihres Kontos (auch gelöschte; Index
    /// <c>(tenant_id, legacy_id)</c> der Zeilen, Konto über den Primärschlüssel).
    /// </summary>
    internal static IQueryable<CustomerGoodsLine> LinesQuery(WarehouseDbContext context, Guid tenantId) =>
        from line in context.Set<RentAccountLine>().IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
        join account in context.Set<RentAccount>().IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking() on line.AccountId equals account.Id
        where line.TenantId == tenantId && line.LegacyId != null
        orderby line.LegacyId
        select new CustomerGoodsLine(line.Id, line.LegacyId!.Value, account.Kind, account.IsDeleted, line.PositionId, line.OrderId, line.IsDeleted);

    /// <summary>Alle Güter des Mandanten, auch gelöschte (Index <c>(tenant_id, unique_number)</c>).</summary>
    internal static IQueryable<CustomerGoodsExistingGood> GoodsQuery(WarehouseDbContext context, Guid tenantId) =>
        context.Set<CustomerGood>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(good => good.TenantId == tenantId)
            .OrderBy(good => good.UniqueNumber)
            .Select(good => new CustomerGoodsExistingGood(good.Id, good.LegacyId, good.UniqueNumber));

    /// <summary>Schon übernommene Journalzeilen eines Blocks (Index <c>(tenant_id, legacy_id)</c>).</summary>
    internal static IQueryable<int> JournalIdsQuery(WarehouseDbContext context, Guid tenantId, List<int> legacyIds) =>
        context.Set<GoodsJournalEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(entry => entry.TenantId == tenantId && entry.LegacyId != null && legacyIds.Contains(entry.LegacyId.Value))
            .Select(entry => entry.LegacyId!.Value);

    /// <summary>Auftragspositionen mit nicht gelöschter Kundenlager-Position (Teilindex <c>(tenant_id, position_id)</c>).</summary>
    internal static IQueryable<Guid> LinkedPositionsQuery(WarehouseDbContext context, Guid tenantId) =>
        context.Set<CustomerStoragePosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId && !position.IsDeleted)
            .OrderBy(position => position.PositionId)
            .Select(position => position.PositionId);

    /// <summary>Güter an Lager (nicht gelöscht, mit Ort; Teilindex auf <c>location_id</c>).</summary>
    internal static IQueryable<CustomerGoodsStored> StoredQuery(WarehouseDbContext context, Guid tenantId) =>
        context.Set<CustomerGood>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(good => good.TenantId == tenantId && !good.IsDeleted && good.LocationId != null)
            .OrderBy(good => good.Id)
            .Select(good => new CustomerGoodsStored(good.LegacyId, good.LocationId!.Value));

    /// <summary>Gespeicherte Belegungen des Mandanten (Ort und alter Schlüssel des Guts).</summary>
    internal static IQueryable<CustomerGoodsOccupied> OccupiedQuery(WarehouseDbContext context, Guid tenantId) =>
        context.Set<LocationOccupancy>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(occupancy => occupancy.TenantId == tenantId)
            .OrderBy(occupancy => occupancy.Id)
            .Select(occupancy => new CustomerGoodsOccupied(occupancy.LocationId, occupancy.LegacyGoodsId));

    /// <summary>Stand des Zählers «goods-unique» (Schlüssel <c>(tenant_id, key)</c>).</summary>
    internal static IQueryable<long?> CounterQuery(WarehouseDbContext context, Guid tenantId) =>
        context.Set<WarehouseCounter>()
            .AsNoTracking()
            .Where(counter => counter.TenantId == tenantId && counter.Key == WarehouseCounterKeys.GoodsUnique)
            .Select(counter => (long?)counter.Value);

    private static async Task<IReadOnlyDictionary<int, CustomerGoodsLine>> LinesAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var lines = await LinesQuery(context, tenantId).Take(MaxLines + 1).ToListAsync(cancellationToken);
        Limit(lines.Count, MaxLines, "Mietkonto-Zeilen");
        var map = new Dictionary<int, CustomerGoodsLine>(lines.Count);
        foreach (var line in lines)
        {
            map.TryAdd(line.LegacyId, line);
        }

        return map;
    }

    private static async Task<IReadOnlyList<CustomerGoodsExistingGood>> GoodsAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var goods = await GoodsQuery(context, tenantId).Take(MaxGoods + 1).ToListAsync(cancellationToken);
        Limit(goods.Count, MaxGoods, "Güter");
        return goods;
    }

    private static async Task<IReadOnlySet<int>> JournalIdsAsync(WarehouseDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds, CancellationToken cancellationToken)
    {
        if (legacyIds.Count == 0)
        {
            return new HashSet<int>();
        }

        return (await JournalIdsQuery(context, tenantId, [.. legacyIds]).ToListAsync(cancellationToken)).ToHashSet();
    }

    private static async Task<IReadOnlySet<Guid>> LinkedPositionsAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var positions = await LinkedPositionsQuery(context, tenantId).Take(MaxRows + 1).ToListAsync(cancellationToken);
        Limit(positions.Count, MaxRows, "Kundenlager-Positionen");
        return positions.ToHashSet();
    }

    private static async Task<CustomerGoodsOccupancySource> OccupancyAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var stored = await StoredQuery(context, tenantId).Take(MaxGoods + 1).ToListAsync(cancellationToken);
        Limit(stored.Count, MaxGoods, "Güter an Lager");
        var occupied = await OccupiedQuery(context, tenantId).Take(MaxRows + 1).ToListAsync(cancellationToken);
        Limit(occupied.Count, MaxRows, "Belegungen");
        return new CustomerGoodsOccupancySource(stored, occupied);
    }

    private static void Limit(int count, int max, string what)
    {
        if (count > max)
        {
            throw new InvalidDataException($"Mehr als {max} {what} im neuen System; die Übernahme ist dafür nicht ausgelegt.");
        }
    }
}
