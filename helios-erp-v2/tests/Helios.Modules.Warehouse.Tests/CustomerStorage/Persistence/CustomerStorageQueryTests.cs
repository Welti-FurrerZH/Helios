#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Persistence;

/// <summary>
/// Abfragen des Kundenlager-Kerns als SQL-Text ohne Datenbank: übersetzbar, begrenzt, mit Mandant und über die
/// Spalten der Indizes (Entwurf Kundenlager 3.7).
/// </summary>
public sealed class CustomerStorageQueryTests
{
    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Gueter_an_Orten_ueber_location_id_mit_Mandant_ohne_geloeschte_und_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        StorageLocationId?[] ids = [StorageLocationId.New(), StorageLocationId.New()];

        var sql = CustomerGoodRepository.StoredAtQuery(context.Set<CustomerGood>(), ids).ToQueryString();

        sql.Should().Contain("FROM warehouse.customer_goods");
        Where(sql).Should().Contain("location_id");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Gueter_an_Lager_der_Zeilen_ueber_rent_account_line_id()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        RentAccountLineId?[] ids = [RentAccountLineId.New()];

        var sql = CustomerGoodRepository.StoredByLinesQuery(context.Set<CustomerGood>(), ids).ToQueryString();

        Where(sql).Should().Contain("rent_account_line_id");
        Where(sql).Should().Contain("location_id IS NOT NULL");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Etiketten_Nr_ueber_Kunde_und_Nummer_mit_Parametern()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = CustomerGoodRepository.LabelQuery(context.Set<CustomerGood>(), Guid.NewGuid(), 12, CustomerGoodId.New())
            .Take(3)
            .ToQueryString();

        Where(sql).Should().Contain("customer_id = @");
        Where(sql).Should().Contain("label_number = @");
        Where(sql).Should().Contain("is_deleted");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Untergrenzen_der_Nummern_zaehlen_geloeschte_Gueter_mit_aber_nur_des_Mandanten_F_KL_14()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var unique = GoodsNumberAllocator.UniqueFloorQuery(context.Set<CustomerGood>(), WarehouseStockModelTests.Tenant).ToQueryString();
        var label = GoodsNumberAllocator.LabelFloorQuery(context.Set<CustomerGood>(), WarehouseStockModelTests.Tenant, Guid.NewGuid(), 1, 599_999)
            .ToQueryString();

        Where(unique).Should().Contain("tenant_id = @");
        Where(unique).Should().NotContain("is_deleted");
        Where(label).Should().Contain("customer_id = @");
        Where(label).Should().Contain("label_number >= @");
        Where(label).Should().Contain("label_number <= @");
        Where(label).Should().NotContain("is_deleted");
    }

    [Fact]
    public void Zuordnungen_nach_Auftrag_und_Zeile_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var byOrders = CustomerStoragePositionRepository.ByOrdersQuery(context.Set<CustomerStoragePosition>(), [Guid.NewGuid()]).ToQueryString();
        var byLines = CustomerStoragePositionRepository.ByLinesQuery(context.Set<CustomerStoragePosition>(), [RentAccountLineId.New()]).ToQueryString();

        byOrders.Should().Contain("FROM warehouse.customer_storage_positions");
        Where(byOrders).Should().Contain("order_id");
        Where(byOrders).Should().Contain("tenant_id = @");
        byOrders.Should().Contain("LIMIT @");
        Where(byLines).Should().Contain("line_id");
        byLines.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Angaben_der_Zeilen_fuer_die_Belegung_ohne_Journal()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = OccupancyWriter.LineFactsQuery(context.Set<RentAccountLine>(), [RentAccountLineId.New()]).ToQueryString();

        sql.Should().Contain("FROM warehouse.rent_account_lines");
        sql.Should().NotContain("rent_journal_entries");
        sql.Should().Contain("order_number");
        sql.Should().Contain("item_id");
        Where(sql).Should().Contain("tenant_id = @");
    }
}
#endif
