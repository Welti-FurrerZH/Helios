using FluentAssertions;
using Helios.Modules.Order.Application.Integration.CustomerStorage;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.CustomerStorage;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Tests.Integration.CustomerStorage;

/// <summary>
/// Datenzugriff der Abfragen für das Kundenlager ohne Datenbank (eine Verbindung wird nie geöffnet): Die
/// Suche prüft «hat Lagermiete-Position» über den Teilindex auf <c>order_id</c>, alle Texte gehen als
/// Parameter an die Datenbank (berichtigt F-KL-19), die Listen nach Ids liefern gelöschte Zeilen und
/// schränken den Mandanten selbst ein.
/// </summary>
public sealed class OrderCustomerStorageStoreSqlTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");

    private static OrderCustomerStorageStore Store(OrderDbContext context) => new(context);

    private static string MainWhere(string sql) => sql[sql.LastIndexOf("WHERE", StringComparison.Ordinal)..];

    /// <summary>Die Anweisung ohne die vorangestellten Kommentare mit den Werten der Parameter.</summary>
    private static string Statement(string sql) => sql[sql.IndexOf("SELECT", StringComparison.Ordinal)..];

    [Fact]
    public void Positionen_haben_den_Teilindex_der_Lagermiete_neben_dem_Index_auf_order_id()
    {
        using var context = OrderModelTests.CreateContext();
        var positions = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(OrderPosition))!;

        var rent = positions.GetIndexes().Single(index => index.GetDatabaseName() == "ix_order_positions_warehouse_rent");
        rent.Properties.Select(p => p.Name).Should().Equal("OrderId");
        rent.GetFilter().Should().Be("is_warehouse_rent AND NOT is_deleted");
        positions.GetIndexes().Should().Contain(
            index => index.Properties.Select(p => p.Name).SequenceEqual(new[] { "OrderId" }) && index.GetFilter() == null,
            "der Index auf order_id bleibt ungefiltert");
        OrderCustomerStorageRegistration.WarehouseRentIndexName.Should().Be("ix_order_positions_warehouse_rent");
        OrderCustomerStorageRegistration.WarehouseRentIndexFilter.Should().Be("is_warehouse_rent AND NOT is_deleted");
    }

    [Fact]
    public void Registrierung_traegt_den_Datenzugriff_ein()
    {
        var services = new ServiceCollection().AddOrderCustomerStorage();

        var descriptor = services.Should().ContainSingle(service => service.ServiceType == typeof(IOrderCustomerStorageStore)).Subject;
        descriptor.ImplementationType.Should().Be(typeof(OrderCustomerStorageStore));
        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }

    [Fact]
    public void Suche_prueft_die_Lagermiete_Position_mit_EXISTS_und_setzt_alle_Werte_als_Parameter()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var criteria = new StorageRentOrderCriteria(
            DepartmentId: Guid.NewGuid(),
            BranchId: Guid.NewGuid(),
            OrderNumberMin: 100,
            OrderNumberMax: 200,
            TaskDateMin: new DateOnly(2026, 12, 1),
            TaskDateMax: new DateOnly(2026, 12, 31),
            TitleContains: "Muster'; DROP TABLE orders; --",
            DossierIds: [Guid.NewGuid()],
            CustomerIds: [Guid.NewGuid()],
            ResponsibleUserId: Guid.NewGuid(),
            ExternalUserId: Guid.NewGuid(),
            OrderIds: [Guid.NewGuid()]);

        var sql = Statement(Store(context).SearchQuery(criteria).ToQueryString());

        sql.Should().Contain("EXISTS");
        sql.Should().Contain("is_warehouse_rent").And.Contain("group_type_number = 3");
        sql.Should().Contain("order_tasks").And.Contain("date_from >= @").And.Contain("date_from <= @");
        sql.Should().MatchRegex(@"title ILIKE @\w+ ESCAPE");
        sql.Should().NotContain("Muster", "der Text geht als Parameter an die Datenbank (F-KL-19)");
        sql.Should().Contain("dossier_id = ANY (@").And.Contain("customer_id = ANY (@").And.Contain(".id = ANY (@");
        sql.Should().Contain("department_id = @").And.Contain("branch_id = @");
        sql.Should().Contain("responsible_user_id = @").And.Contain("external_user_id = @");
        sql.Should().Contain("number >= @").And.Contain("number <= @");
        sql.Should().Contain("tenant_id = @").And.Contain("is_deleted");
        sql.Should().MatchRegex(@"ORDER BY \w+\.order_date DESC, \w+\.number, \w+\.id");
    }

    [Fact]
    public void Suche_ohne_Einschraenkung_fragt_nur_nach_der_Lagermiete()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Statement(Store(context).SearchQuery(new StorageRentOrderCriteria()).ToQueryString());

        sql.Should().Contain("EXISTS").And.Contain("is_warehouse_rent");
        sql.Should().NotContain("order_tasks").And.NotContain("ILIKE").And.NotContain("ANY (");
    }

    [Theory]
    [InlineData("Muster", "Muster")]
    [InlineData("50%", "50\\%")]
    [InlineData("a_b", "a\\_b")]
    [InlineData("c:\\x", "c:\\\\x")]
    public void Platzhalter_im_Titel_gelten_als_Zeichen(string input, string expected)
    {
        OrderCustomerStorageStore.Escape(input).Should().Be(expected);
    }

    [Fact]
    public void Auftraege_nach_Ids_auch_geloeschte_ueber_den_Primaerschluessel()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var where = MainWhere(Store(context).OrdersByIdQuery([Guid.NewGuid()]).ToQueryString());

        where.Should().Contain(".id = ANY (@").And.Contain("tenant_id = @");
        where.Should().NotContain("is_deleted", "gelöschte Aufträge werden geliefert (K-4)");
    }

    [Fact]
    public void Lagermiete_Positionen_der_Auftraege_auch_geloeschte_ueber_order_id()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).PositionsQuery([Guid.NewGuid(), Guid.NewGuid()]).ToQueryString();
        var where = MainWhere(sql);

        where.Should().Contain("order_id = ANY (@").And.Contain("tenant_id = @");
        where.Should().Contain("is_warehouse_rent").And.Contain("group_type_number = 3");
        where.Should().NotContain("is_deleted");
        sql.Should().MatchRegex(@"ORDER BY \w+\.order_id, \w+\.number, \w+\.sequence");
    }

    [Fact]
    public async Task Ohne_Ids_oder_mit_leerer_Liste_wird_die_Datenbank_nicht_gefragt()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = Store(context);

        (await store.ListOrdersAsync([])).Should().BeEmpty();
        (await store.ListPositionsAsync([])).Should().BeEmpty();
        (await store.SearchOrdersAsync(new StorageRentOrderCriteria(CustomerIds: []), 1, 25)).Items.Should().BeEmpty();
    }
}
