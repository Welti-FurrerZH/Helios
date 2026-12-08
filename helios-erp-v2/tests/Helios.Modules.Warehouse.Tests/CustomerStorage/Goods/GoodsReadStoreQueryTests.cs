#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;
using Helios.Modules.Warehouse.Application.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Goods;

/// <summary>
/// Abfragen der Maske «Güter» als SQL-Text ohne Datenbank: je Kunde, mit Mandant, ohne gelöschte, Suchtext als
/// Parameter, sortiert und begrenzt (R-KL-34, 5.8).
/// </summary>
public sealed class GoodsReadStoreQueryTests
{
    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Suche_je_Kunde_mit_Zahl_trifft_Etikett_Nr_und_Text_als_Parameter()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var query = GoodsReadStore.SearchQuery(context.Set<CustomerGood>(), Guid.NewGuid(), " 12 ");

        var sql = GoodsReadStore.PageQuery(query, 50, 50).ToQueryString();

        sql.Should().Contain("FROM warehouse.customer_goods");
        Where(sql).Should().Contain("customer_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
        Where(sql).Should().Contain("label_number = @");
        Where(sql).Should().Contain("unique_number = @");
        Where(sql).Should().Contain("ILIKE @");
        Where(sql).Should().Contain("ESCAPE '\\'");
        Where(sql).Should().NotContain("'%12%'");
        sql.Should().Contain("ORDER BY c.label_number, c.unique_number, c.id");
        sql.Should().Contain("LIMIT @");
        sql.Should().Contain("OFFSET @");
    }

    [Fact]
    public void Suche_mit_Text_ohne_Zahlvergleich_und_ohne_Text_nur_der_Kunde()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var text = GoodsReadStore.SearchQuery(context.Set<CustomerGood>(), Guid.NewGuid(), "So_fa%").ToQueryString();
        var none = GoodsReadStore.SearchQuery(context.Set<CustomerGood>(), Guid.NewGuid(), null).ToQueryString();

        Where(text).Should().NotContain("label_number");
        Where(text).Should().Contain("description");
        Where(text).Should().Contain("owner");
        Where(none).Should().NotContain("ILIKE");
        Where(none).Should().Contain("customer_id = @");
    }

    [Fact]
    public void Gueterliste_je_Kunde_sortiert_und_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = GoodsReadStore.PrintQuery(context.Set<CustomerGood>(), Guid.NewGuid(), CustomerGoodsLimits.MaxPrintGoods + 1).ToQueryString();

        Where(sql).Should().Contain("customer_id = @");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("ORDER BY c.label_number, c.unique_number");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Gueter_nach_Id_ueber_den_Primaerschluessel()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = GoodsReadStore.ByIdsQuery(context.Set<CustomerGood>(), [CustomerGoodId.New(), CustomerGoodId.New()]).ToQueryString();

        sql.Should().Contain("FROM warehouse.customer_goods");
        Where(sql).Should().Contain("c.id = ANY (@");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
        sql.Should().NotContain("LIMIT");
    }

    [Fact]
    public void Auftraege_der_Zeilen_ueber_den_Primaerschluessel()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = GoodsReadStore.LineOrdersQuery(context.Set<RentAccountLine>(), [RentAccountLineId.New()]).ToQueryString();

        sql.Should().Contain("FROM warehouse.rent_account_lines");
        sql.Should().Contain("order_number");
        Where(sql).Should().Contain("id");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
    }

    [Fact]
    public void Registrierung_der_beiden_Lesesichten()
    {
        var services = new ServiceCollection();

        services.AddCustomerGoodsReads();

        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IGoodsReadStore) && descriptor.Lifetime == ServiceLifetime.Scoped);
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(ICorrectionReadStore) && descriptor.Lifetime == ServiceLifetime.Scoped);
    }
}
#endif
