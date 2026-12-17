#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Wms.Reports;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Tests.Wms.Reports;

/// <summary>Die Abfragen der Listen lassen sich übersetzen, sind begrenzt, gruppieren auf dem Server und lesen über den Mandanten.</summary>
public sealed class WmsReportStoreSqlTests : IDisposable
{
    private static readonly Guid Client = ReportTestData.ClientK;
    private readonly WarehouseDbContext _context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

    public void Dispose() => _context.Dispose();

    [Fact]
    public void Gruppen_je_Artikel_und_Fach_begrenzt_ueber_Lagerkunde_und_Zustand()
    {
        var sql = WmsReportStore.SerialGroups(_context, Client, [SerialState.InStock, SerialState.InStockReturned], 100).ToQueryString();

        sql.Should().Contain("FROM warehouse.serial_numbers").And.Contain("client_id").And.Contain("GROUP BY").And.Contain("LIMIT").And.Contain("tenant_id");
    }

    [Fact]
    public void Journal_gezaehlt_mit_Art_der_Buchung()
    {
        var sql = WmsReportStore.JournalSums(_context, Client, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1)).ToQueryString();

        sql.Should().Contain("warehouse.serial_number_journal").And.Contain("LEFT JOIN").And.Contain("warehouse.wms_bookings").And.Contain("GROUP BY").And.Contain("warehouse.serial_numbers");
    }

    [Fact]
    public void Bewegungen_summiert_mit_Text_der_einseitigen_Umlagerung()
    {
        var sql = WmsReportStore.MovementSums(_context, [Guid.NewGuid()], new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)).ToQueryString();

        sql.Should().Contain("warehouse.stock_movements").And.Contain("LEFT JOIN").And.Contain("warehouse.wms_bookings").And.Contain("LIKE").And.Contain("GROUP BY").And.Contain("value_date").And.Contain("origin");
    }

    [Fact]
    public void Ungerade_Umlagerungen_mit_HAVING_und_Grenze()
    {
        var sql = WmsReportStore.RelocationCounts(_context, Client, 100).ToQueryString();

        sql.Should().Contain("HAVING").And.Contain("% 2").And.Contain("LIMIT");
    }

    [Fact]
    public void Letzte_Bewegung_je_Seriennummer_ohne_Umlagerungen()
    {
        var sql = WmsReportStore.SerialStatus(_context, Client, 100).ToQueryString();

        sql.Should().Contain("warehouse.serial_number_journal").And.Contain("ORDER BY").And.Contain("LIMIT").And.Contain("warehouse.wms_bookings");
    }

    [Fact]
    public void Auslagerungen_auf_Zeilen_und_offene_Zeilen_begrenzt()
    {
        var issued = WmsReportStore.IssuedSerials(_context, Client, [Guid.NewGuid()], 10).ToQueryString();
        var open = WmsReportStore.OpenIssueLines(_context, Client, [Guid.NewGuid()], 10).ToQueryString();

        issued.Should().Contain("order_line_id").And.Contain("LIMIT");
        open.Should().Contain("FROM warehouse.wms_order_lines").And.Contain("processing_state").And.Contain("EXISTS").And.Contain("LIMIT");
    }

    [Fact]
    public void Lagerkunden_der_Filterzeile_im_Sichtbereich_ohne_geloeschte_begrenzt()
    {
        var all = WmsReportClients.Query(_context, null, 2_000).ToQueryString();
        var visible = WmsReportClients.Query(_context, new HashSet<Guid> { Client }, 2_000).ToQueryString();

        all.Should().Contain("FROM warehouse.wms_clients").And.Contain("is_deleted").And.Contain("tenant_id").And.Contain("ORDER BY").And.Contain("LIMIT");
        visible.Should().Contain("FROM warehouse.wms_clients").And.Contain("= ANY (").And.Contain("LIMIT");
    }

    [Fact]
    public void Seriennummern_des_Lagerkunden_begrenzt()
    {
        var sql = WmsReportStore.Serials(_context, Client, [SerialState.InTransit], true, 100).ToQueryString();

        sql.Should().Contain("location_id IS NOT NULL").And.Contain("LIMIT").And.Contain("is_deleted");
    }
}
#endif
