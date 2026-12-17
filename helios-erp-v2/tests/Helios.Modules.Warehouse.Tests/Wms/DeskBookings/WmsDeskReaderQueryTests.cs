#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.DeskBookings;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>
/// Abfragen des Lesers der Handbuchung als SQL-Text ohne Datenbank: je Mandant, ohne gelöschte, Suchtext als Parameter,
/// über die Spalten der Indizes und begrenzt.
/// </summary>
public sealed class WmsDeskReaderQueryTests
{
    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Kundenartikel_des_Lagerkunden_nur_aktive_mit_Suche_als_Parameter()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsDeskReader.ItemsQuery(context.Set<WmsItem>(), Guid.NewGuid(), " Vit_% ", Guid.NewGuid())
            .OrderBy(item => item.Number)
            .Skip(50)
            .Take(50)
            .ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_items");
        Where(sql).Should().Contain("client_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
        Where(sql).Should().Contain("is_active");
        Where(sql).Should().Contain("group_id = @");
        Where(sql).Should().Contain("ILIKE @");
        Where(sql).Should().NotContain("Vit");
        sql.Should().Contain("LIMIT @").And.Contain("OFFSET @");
    }

    [Fact]
    public void Gruppen_des_Lagerkunden_ohne_geloeschte_nach_Reihenfolge_und_Name_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsDeskReader.GroupsQuery(context.Set<WmsItemGroup>(), Guid.NewGuid()).Take(2_000).ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_item_groups");
        Where(sql).Should().Contain("client_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
        sql.Should().MatchRegex(@"ORDER BY \w+\.sort_order, \w+\.name, \w+\.id");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Kundenartikel_ohne_Suche_ohne_Textvergleich()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsDeskReader.ItemsQuery(context.Set<WmsItem>(), Guid.NewGuid(), null, null).ToQueryString();

        Where(sql).Should().NotContain("ILIKE");
        Where(sql).Should().NotContain("group_id");
    }

    [Fact]
    public void Reservierte_Menge_ueber_offene_Auslagerungszeilen_nicht_geloeschter_Auftraege()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsDeskReader.ReservedQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), [WmsItemId.New(), WmsItemId.New()])
            .ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_order_lines");
        Where(sql).Should().Contain("item_id = ANY (@");
        Where(sql).Should().Contain("line_type_number = 1");
        Where(sql).Should().Contain("processing_state < 25");
        Where(sql).Should().Contain("EXISTS");
        Where(sql).Should().Contain("wms_orders");
        sql.Should().Contain("GROUP BY");
    }

    [Fact]
    public void Seriennummern_an_Lager_eines_Artikels_ueber_den_Artikel()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsDeskReader.InStockQuery(context.Set<SerialNumber>(), Guid.NewGuid()).Take(2_000).ToQueryString();

        sql.Should().Contain("FROM warehouse.serial_numbers");
        Where(sql).Should().Contain("item_id = @");
        Where(sql).Should().Contain("origin = 2");
        Where(sql).Should().Contain("kind = 1");
        Where(sql).Should().Contain("state");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Seriennummern_nach_Nummern_ueber_Herkunft_und_Nummer()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsDeskReader.ByNumbersQuery(context.Set<SerialNumber>(), ["SN-1", "SN-2"]).ToQueryString();

        Where(sql).Should().Contain("origin = 2");
        Where(sql).Should().Contain("number = ANY (@");
        Where(sql).Should().NotContain("SN-1");
    }

    [Fact]
    public void Etappen_mit_offenen_Zeilen_des_Lagerkunden_je_Richtung_gruppiert_und_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = WmsDeskReader.OpenTasksQuery(context.Set<WmsOrderLine>(), context.Set<WmsOrder>(), Guid.NewGuid(), WmsDirection.Receipt)
            .OrderByDescending(row => row.LastLine)
            .Take(2_000)
            .ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_order_lines");
        Where(sql).Should().Contain("client_id = @");
        Where(sql).Should().Contain("line_type_number = @");
        Where(sql).Should().Contain("processing_state < 25");
        sql.Should().Contain("GROUP BY").And.Contain("task_id");
        sql.Should().Contain("LIMIT @");
    }
}
#endif
