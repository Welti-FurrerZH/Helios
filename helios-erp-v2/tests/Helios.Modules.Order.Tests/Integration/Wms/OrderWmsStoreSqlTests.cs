using FluentAssertions;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Wms;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Wms;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Tests.Integration.Wms;

/// <summary>
/// Datenzugriff der Angebote an das WMS ohne Datenbank (eine Verbindung wird nie geöffnet): Tabelle
/// <c>order_warehouse_requests</c> und die erzeugten Anweisungen. Bei 161'000 Aufträgen, 422'000 Etappen und
/// 1,25 Mio. Positionen liest jede Abfrage über einen Index.
/// </summary>
public sealed class OrderWmsStoreSqlTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");

    private static OrderWmsStore Store(OrderDbContext context) => new(context);

    private static IModel DesignModel(OrderDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static string MainWhere(string sql) => sql[sql.LastIndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Anfragen_liegen_in_orders_order_warehouse_requests_je_Mandant_eindeutig()
    {
        using var context = OrderModelTests.CreateContext();
        var entity = DesignModel(context).FindEntityType(typeof(OrderWarehouseRequest))!;

        (entity.GetSchema(), entity.GetTableName()).Should().Be(("orders", "order_warehouse_requests"));
        var perRequest = entity.GetIndexes().Single(index => index.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "RequestId"]));
        perRequest.IsUnique.Should().BeTrue();
        perRequest.GetFilter().Should().BeNull("auch eine gelöschte Zeile sperrt die Anfrage");
        entity.GetIndexes().Should().Contain(index => index.Properties.Select(p => p.Name).SequenceEqual(new[] { "OrderId" }));
        entity.GetIndexes().Should().Contain(index => index.Properties.Select(p => p.Name).SequenceEqual(new[] { "TaskId" }));
        entity.FindProperty(nameof(OrderWarehouseRequest.RequestId))!.GetColumnName().Should().Be("request_id");
        entity.FindProperty(nameof(OrderWarehouseRequest.OrderId))!.GetColumnName().Should().Be("order_id");
        entity.FindProperty(nameof(OrderWarehouseRequest.TaskId))!.GetColumnName().Should().Be("task_id");
        entity.GetForeignKeys().Select(key => key.PrincipalEntityType.ClrType).Should().BeEquivalentTo([typeof(OrderEntry), typeof(OrderTask)]);
        entity.GetForeignKeys().Should().OnlyContain(key => key.DeleteBehavior == DeleteBehavior.Restrict);

        var names = entity.GetIndexes().Select(index => index.GetDatabaseName())
            .Concat(entity.GetForeignKeys().Select(key => key.GetConstraintName()))
            .Append(entity.GetTableName());
        names.Should().OnlyContain(name => name != null && name.Length <= 63);
    }

    [Fact]
    public void Registrierung_traegt_den_Datenzugriff_ein()
    {
        var services = new ServiceCollection().AddOrderWms();

        var descriptor = services.Should().ContainSingle(service => service.ServiceType == typeof(IOrderWmsStore)).Subject;
        descriptor.ImplementationType.Should().Be(typeof(OrderWmsStore));
        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }

    [Fact]
    public void Anfrage_ueber_Mandant_und_Anfrage_auch_geloeschte()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var where = MainWhere(Store(context).RequestQuery(Guid.NewGuid()).ToQueryString());

        where.Should().Contain("tenant_id = @").And.Contain("request_id = @").And.NotContain("is_deleted");
    }

    [Fact]
    public void Etappen_ueber_den_Primaerschluessel_mit_der_ersten_Lieferadresse_ueber_ihren_Index()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).TasksQuery([Guid.NewGuid(), Guid.NewGuid()]).ToQueryString();
        var where = MainWhere(sql);

        where.Should().Contain(".id = ANY (@").And.Contain("tenant_id = @");
        sql.Should().Contain("order_task_addresses");
        sql.Should().Contain("kind = 2");
        sql.Should().MatchRegex(@"ORDER BY \w+\.sort_order");
        sql.Should().Contain("LIMIT 1");
    }

    [Fact]
    public void Koepfe_ueber_den_Primaerschluessel_auch_geloeschte()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var where = MainWhere(Store(context).OrderHeadsQuery([Guid.NewGuid()]).ToQueryString());

        where.Should().Contain(".id = ANY (@").And.Contain("tenant_id = @").And.NotContain("is_deleted");
    }

    [Fact]
    public void Etappen_der_Auftraege_ueber_order_id_im_Zeitraum_mit_Grenze()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = Store(context);

        var all = store.TaskIdsQuery([Guid.NewGuid()], new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), false).Take(OrderWmsRules.MaxTaskIds).ToQueryString();
        var shown = store.TaskIdsQuery([Guid.NewGuid()], new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), true).ToQueryString();

        all.Should().Contain("order_id = ANY (@").And.Contain("date_from >= @").And.Contain("date_from <= @").And.Contain("is_deleted");
        all.Should().MatchRegex(@"ORDER BY \w+\.order_id, \w+\.number");
        all.Should().Contain("LIMIT @");
        all.Should().NotContain("show_in_scheduling");
        shown.Should().Contain("show_in_scheduling");
    }

    [Fact]
    public void Lieferschein_Positionen_ueber_task_id_auch_Lagermiete_mit_Kennzeichen()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).DeliveryPositionsQuery(Guid.NewGuid()).ToQueryString();

        sql.Should().Contain("task_id = @").And.Contain("is_deleted");
        sql.Should().Contain("is_warehouse_rent", "das Kennzeichen wird gelesen");
        MainWhere(sql).Should().NotContain("is_warehouse_rent", "WR-59 zählt auch Lagermiete; der Lieferschein lässt sie selbst weg");
        sql.Should().MatchRegex(@"group_type_number IN \(1, 3\)|group_type_number = 1 OR \w+\.group_type_number = 3");
        sql.Should().MatchRegex(@"ORDER BY \w+\.sequence");
    }
}
