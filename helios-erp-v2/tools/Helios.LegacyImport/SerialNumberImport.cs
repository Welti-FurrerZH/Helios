using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Seriennummern des ERP mit ihrem Journal (Befehl <c>serial-numbers [--from-year 2020]</c>; Entwurf
/// 7.1, 7.3, Q-WK-3): Herkunft 1, Fach über <c>StorageLocation.LegacyMappingId</c> (wie <c>LE</c> 7), Mietzeile über
/// <c>RentAccountLine.LegacyId</c>, Position über <c>OrderPosition.LegacyId</c>. Das Journal (3,3 Mio. Zeilen) wird
/// gestreamt; vor dem Stichjahr bleiben nur Zeilen offener Mietzeilen und die letzte Zeile je Seriennummer.
/// Vorher: <c>items</c>, <c>warehouse-locations</c>, <c>rent-accounts</c>, <c>order-positions</c>.
/// </summary>
public static class SerialNumberImport
{
    public const string Command = "serial-numbers";

    public const string SerialFile = "tblItemSerialNo.json";

    public const string JournalFile = "tblItemSerialNoJournal.json";

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, WmsImportOptions.Parse(arguments), cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        WmsImportOptions options,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var serialPath = OrderImportRunner.RequireFile(exportDirectory, SerialFile);
        var journalPath = OrderImportRunner.RequireFile(exportDirectory, JournalFile);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = $"tblItemSerialNo, tblItemSerialNoJournal des ERP (Journal ab {options.FromYear}, offene Mietzeilen und letzte Zeile je Nummer)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var orders = services.GetRequiredService<OrderDbContext>();
        var locations = await WarehouseImportLookups.LocationIndexAsync(warehouse, tenantId, cancellationToken);
        var items = await WarehouseImportLookups.ItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken);
        var flow = SerialImportStore.Flow(services, warehouse, tenantId, new OrderImportRun(tenantId, dryRun, legacyCompanyId, report), DataOrigin.Erp);
        flow.FromYear = options.FromYear;
        flow.Items = items.ToDictionary(item => item.Key, item => new SerialItem(item.Value, null, false, 0));
        flow.Customers = await OrderImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken);

        // Mietzeilen und Positionen je Block über (tenant_id, legacy_id), nie alle auf einmal.
        flow.RentLinesAsync = (legacyIds, token) => SerialImportStore.RentLinesAsync(warehouse, tenantId, legacyIds, token);
        flow.PositionsAsync = async (legacyIds, token) => await WmsImportLookups.PositionIdsAsync(orders, tenantId, legacyIds, token);
        flow.Bin = row => SerialErpBin(locations, row.MappingId);
        await flow.RunAsync(serialPath, journalPath, null, cancellationToken);
        return report;
    }

    /// <summary>Fach einer ERP-Seriennummer über die Zuordnung des Lagers (<c>LE</c> 7); 0, gelöscht, unbekannt → leer.</summary>
    internal static (Helios.Modules.Warehouse.Domain.Locations.StorageLocationId? Location, WmsSerialBinCause Cause) SerialErpBin(WarehouseLocationIndex locations, int? mappingId)
    {
        if (mappingId is null)
        {
            return (null, WmsSerialBinCause.Empty);
        }

        if (mappingId == 0)
        {
            return (null, WmsSerialBinCause.Zero);
        }

        return locations.ByMapping(mappingId.Value) is { IsDeleted: false } entry ? (entry.Id, WmsSerialBinCause.Resolved) : (null, WmsSerialBinCause.NoStockLine);
    }
}
