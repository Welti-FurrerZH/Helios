#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Devices.Setup;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Infrastructure.Wms.Devices.Setup;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Setup;

/// <summary>
/// Leser der Maske «Handscanner» als SQL-Text ohne Datenbank (Nachprüfung W6, F-S9): gesperrte Etappen ohne Scanliste der
/// gesperrten Richtung, Mandant, gelöschte Aufträge, Teilindex der Sperre, begrenzt.
/// </summary>
public sealed class ScannerSetupReaderQueryTests
{
    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Gesperrte_Etappen_ohne_Scanliste_der_Richtung_aelteste_zuerst_und_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = ScannerSetupReader.LockedWithoutDraftQuery(context.Set<WmsTask>(), context.Set<WmsOrder>(), context.Set<ScanDraft>())
            .Take(ScannerSetupLimits.MaxPageSize)
            .ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_tasks");
        sql.Should().Contain("warehouse.wms_orders");
        sql.Should().Contain("warehouse.wms_scan_drafts");
        var main = sql[sql.LastIndexOf("WHERE NOT (w.is_deleted)", StringComparison.Ordinal)..];
        main.Should().Contain("w.tenant_id = @");
        main.Should().Contain("w.locked_by_user_id IS NOT NULL", "Teilindex der Sperre");
        main.Should().Contain("w.locked_direction IS NOT NULL");
        main.Should().Contain("NOT EXISTS");
        main.Should().Contain("w2.tenant_id = @");
        main.Should().Contain("w2.task_id = w.task_id", "Index (tenant_id, task_id, function) der Scanlisten");
        main.Should().Contain("(w.locked_direction = 1 AND w2.function = 6) OR (w.locked_direction = 2 AND w2.function = 7)");
        Where(sql).Should().Contain("is_deleted", "gelöschte Aufträge fallen weg");
        main.Should().Contain("ORDER BY w.locked_at, w.id");
        main.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Registrierung_meldet_den_Leser_an_und_aendert_bei_mehrfachem_Aufruf_nichts()
    {
        var services = new ServiceCollection();

        services.AddWmsScannerSetup();
        services.AddWmsScannerSetup();

        services.Where(service => service.ServiceType == typeof(IScannerSetupReader)).Should().ContainSingle()
            .Which.ImplementationType.Should().Be<ScannerSetupReader>();
    }
}
#endif
