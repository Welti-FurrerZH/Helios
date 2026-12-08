#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Corrections;
using Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Corrections;

/// <summary>
/// Abfragen der Korrektur als SQL-Text ohne Datenbank (R-KL-40, R-KL-41): nur Güter mit Lagermiete-Zeile, Filter auf
/// der Zeile, mit Mandant, ohne gelöschte, begrenzt.
/// </summary>
public sealed class CorrectionReadStoreQueryTests
{
    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Suche_mit_Kunde_Bereich_und_Sparte_verbindet_Gueter_mit_ihren_Zeilen_F_KL_16()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var filter = new CorrectionGoodsFilter(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null);

        var sql = GoodsReadStore.PageQuery(CorrectionReadStore.SearchQuery(context, filter), 0, 100).ToQueryString();

        sql.Should().Contain("FROM warehouse.customer_goods");
        sql.Should().Contain("INNER JOIN");
        sql.Should().Contain("warehouse.rent_account_lines");
        sql.Should().Contain("rent_account_line_id");
        sql.Should().Contain("department_id = @");
        sql.Should().Contain("branch_id = @");
        sql.Should().Contain("customer_id = @");
        sql.Should().NotContain("rent_accounts ");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Suche_mit_Auftrags_Nr_nimmt_den_Kunden_des_Kontos_und_nicht_geloeschte_Auftraege()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var filter = new CorrectionGoodsFilter(null, null, Guid.NewGuid(), 30000001);

        var sql = CorrectionReadStore.SearchQuery(context, filter).ToQueryString();

        sql.Should().Contain("order_number = @");
        sql.Should().Contain("is_order_deleted");
        sql.Should().Contain("warehouse.rent_accounts");
        sql.Should().MatchRegex(@"customer_id = \w+\.customer_id");
        sql.Should().NotMatchRegex(@"customer_id = @");
    }

    [Fact]
    public void Zeilen_und_Journal_ueber_Schluessel_begrenzt_und_neueste_zuerst()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var lines = CorrectionReadStore.LinesQuery(context.Set<RentAccountLine>(), [RentAccountLineId.New()]).ToQueryString();
        var journal = CorrectionReadStore.JournalQuery(context.Set<GoodsJournalEntry>(), [CustomerGoodId.New()], 20_001).ToQueryString();
        var goods = CorrectionReadStore.GoodsQuery(context.Set<CustomerGood>(), [CustomerGoodId.New()]).ToQueryString();

        Where(lines).Should().Contain("is_order_deleted");
        Where(lines).Should().Contain("tenant_id = @");
        journal.Should().Contain("FROM warehouse.customer_goods_journal");
        Where(journal).Should().Contain("good_id");
        journal.Should().Contain("moved_at DESC");
        journal.Should().Contain("LIMIT @");
        Where(goods).Should().Contain("is_deleted");
        Where(goods).Should().Contain("tenant_id = @");
    }
}
#endif
