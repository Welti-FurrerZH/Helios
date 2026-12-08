#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Storage;

/// <summary>
/// Abfragen der Maske «Kundenlager» als SQL-Text ohne Datenbank: Mandant und gelöschte gefiltert, Freitexte als
/// Parameter (F-KL-19), jede Abfrage sortiert und begrenzt (Gesamtplan: grosse Tabellen).
/// </summary>
public sealed class StorageReadStoreQueryTests
{
    private static readonly RentAccountLineId[] SomeLines = [RentAccountLineId.New(), RentAccountLineId.New()];

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    private static WarehouseDbContext Context() => WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

    [Fact]
    public void Lines_of_an_order_are_storage_lines_by_order_sorted_and_limited()
    {
        using var context = Context();
        var store = new StorageReadStore(context);

        var sql = store.OrderLinesQuery(Guid.NewGuid()).ToQueryString();

        sql.Should().Contain("FROM warehouse.rent_account_lines");
        sql.Should().Contain("INNER JOIN");
        sql.Should().Contain("rent_accounts");
        Where(sql).Should().Contain("order_id = @");
        Where(sql).Should().Contain("kind = 2");
        Where(sql).Should().Contain("tenant_id = @");
        Where(sql).Should().Contain("is_deleted");
        sql.Should().Contain("ORDER BY r.task_number, r.entered_at, r.id");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Linked_positions_and_goods_of_lines_use_their_indexes_and_limits()
    {
        using var context = Context();
        var store = new StorageReadStore(context);

        var links = store.LinkedPositionsQuery(Guid.NewGuid()).ToQueryString();
        var goods = store.GoodsOfLinesQuery(SomeLines).ToQueryString();
        var places = store.StoredPlacesQuery(SomeLines).ToQueryString();

        links.Should().Contain("FROM warehouse.customer_storage_positions");
        Where(links).Should().Contain("order_id = @");
        links.Should().Contain("LIMIT @");
        goods.Should().Contain("FROM warehouse.customer_goods");
        Where(goods).Should().Contain("rent_account_line_id = ANY (@");
        goods.Should().Contain("ORDER BY c.label_number, c.unique_number, c.id");
        goods.Should().Contain("LIMIT @");
        Where(places).Should().Contain("location_id IS NOT NULL");
        places.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Rent_journal_page_is_ordered_by_value_date_descending_and_paged()
    {
        using var context = Context();
        var store = new StorageReadStore(context);

        var page = store.RentJournalPageQuery(SomeLines, 2, 25).ToQueryString();
        var all = store.RentJournalAllQuery(SomeLines, 50_001).ToQueryString();

        page.Should().Contain("FROM warehouse.rent_journal_entries");
        Where(page).Should().Contain("line_id = ANY (@");
        page.Should().Contain("ORDER BY r.value_date DESC, r.moved_at DESC, r.id");
        page.Should().Contain("LIMIT @");
        page.Should().Contain("OFFSET @");
        all.Should().Contain("ORDER BY r.value_date, r.moved_at, r.id");
        all.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Goods_journal_joins_the_goods_of_the_lines_and_sorts_by_label_and_time()
    {
        using var context = Context();
        var store = new StorageReadStore(context);

        var page = store.GoodsJournalPageQuery(SomeLines, 1, 25).ToQueryString();
        var ofGoods = store.GoodsJournalOfGoodsQuery([CustomerGoodId.New()], 50_001).ToQueryString();

        page.Should().Contain("FROM warehouse.customer_goods_journal");
        page.Should().Contain("INNER JOIN");
        Where(page).Should().Contain("rent_account_line_id = ANY (@");
        page.Should().Contain("label_number");
        page.Should().Contain("moved_at DESC");
        page.Should().Contain("LIMIT @");
        Where(ofGoods).Should().Contain("good_id = ANY (@");
        ofGoods.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Selection_is_per_customer_without_location_and_searches_text_as_parameter()
    {
        // F-KL-19: Freitexte als Parameter mit Escape.
        using var context = Context();
        var store = new StorageReadStore(context);

        var number = store.SelectablePageQuery(Guid.NewGuid(), " 12 ", 1, 25).ToQueryString();
        var text = store.SelectableQuery(Guid.NewGuid(), "So_fa%'; DROP TABLE x;--").ToQueryString();
        var none = store.SelectableQuery(Guid.NewGuid(), null).ToQueryString();

        Where(number).Should().Contain("customer_id = @");
        Where(number).Should().Contain("location_id IS NULL");
        Where(number).Should().Contain("quantity > 0");
        Where(number).Should().Contain("label_number = @");
        Where(number).Should().Contain("unique_number = @");
        number.Should().Contain("ORDER BY c.label_number, c.unique_number, c.id");
        number.Should().Contain("LIMIT @");
        Where(text).Should().Contain("ILIKE @");
        Where(text).Should().Contain("ESCAPE '\\'");
        Where(text).Should().NotContain("DROP TABLE");
        Where(text).Should().NotContain("label_number = @");
        Where(none).Should().NotContain("ILIKE");
    }

    [Fact]
    public void Order_ids_from_goods_search_owner_as_parameter_and_number_exactly_and_are_limited()
    {
        using var context = Context();
        var store = new StorageReadStore(context);

        var sql = store.OrderIdsByGoodsQuery("Mus%ter", 3001, 501).ToQueryString();

        sql.Should().Contain("rent_account_lines");
        sql.Should().Contain("EXISTS");
        Where(sql).Should().Contain("owner ILIKE @");
        Where(sql).Should().Contain("unique_number = @");
        Where(sql).Should().Contain("kind = 2");
        Where(sql).Should().NotContain("Mus");
        sql.Should().Contain("DISTINCT");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Balance_lines_use_the_unsettled_condition_and_the_optional_department()
    {
        using var context = Context();
        var store = new StorageReadStore(context);

        var all = store.BalanceLinesQuery(null, 5001).ToQueryString();
        var department = store.BalanceLinesQuery(Guid.NewGuid(), 5001).ToQueryString();

        Where(all).Should().Contain("quantity <> r.returned_quantity");
        Where(all).Should().Contain("kind = 2");
        Where(all).Should().NotContain("department_id = @");
        all.Should().Contain("LIMIT @");
        Where(department).Should().Contain("department_id = @");
    }

    [Fact]
    public void Escape_like_masks_wildcards()
    {
        StorageReadStore.EscapeLike(@"a%b_c\d").Should().Be(@"a\%b\_c\\d");
    }

    [Fact]
    public void Registration_adds_the_read_store_and_the_account_save_once()
    {
        var services = new ServiceCollection();

        services.AddCustomerStorageScreenReads();
        services.AddCustomerStorageScreenReads();

        services.Where(service => service.ServiceType == typeof(ICustomerStorageReadStore)).Should().ContainSingle()
            .Which.ImplementationType.Should().Be<StorageReadStore>();
        services.Where(service => service.ServiceType == typeof(IStorageAccountSave)).Should().ContainSingle()
            .Which.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }
}
#endif
