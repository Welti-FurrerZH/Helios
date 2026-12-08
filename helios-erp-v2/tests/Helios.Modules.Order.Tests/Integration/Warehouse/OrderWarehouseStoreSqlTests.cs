using FluentAssertions;
using Helios.Modules.Order.Application.Integration.Warehouse;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Warehouse;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Warehouse;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Tests.Integration.Warehouse;

/// <summary>
/// Datenzugriff der Angebote an das Lager ohne Datenbank (eine Verbindung wird nie geöffnet): Tabelle
/// <c>order_warehouse_deliveries</c>, Teilindex <c>ix_order_positions_ready_for_warehouse</c> und die
/// erzeugten Anweisungen. Bei 422'000 Etappen und 1,39 Mio. Positionen darf keine Abfrage eine ganze
/// Tabelle lesen.
/// </summary>
public sealed class OrderWarehouseStoreSqlTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");

    private static OrderWarehouseStore Store(OrderDbContext context) => new(context);

    private static IModel DesignModel(OrderDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static string MainWhere(string sql) => sql[sql.LastIndexOf("WHERE", StringComparison.Ordinal)..];

    // ---- Modell ------------------------------------------------------------------------------------

    [Fact]
    public void Lieferungen_liegen_in_orders_order_warehouse_deliveries_je_Bewegung_eindeutig()
    {
        using var context = OrderModelTests.CreateContext();
        var entity = DesignModel(context).FindEntityType(typeof(OrderWarehouseDelivery))!;

        (entity.GetSchema(), entity.GetTableName()).Should().Be(("orders", "order_warehouse_deliveries"));
        var perMovement = entity.GetIndexes().Single(index => index.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "MovementId"]));
        perMovement.IsUnique.Should().BeTrue();
        perMovement.GetFilter().Should().BeNull("auch eine gelöschte Zeile sperrt die Bewegung");
        entity.GetIndexes().Should().Contain(index => index.Properties.Select(p => p.Name).SequenceEqual(new[] { "PositionId" }));
        var quantity = entity.FindProperty(nameof(OrderWarehouseDelivery.Quantity))!;
        (quantity.GetPrecision(), quantity.GetScale()).Should().Be((12, 2));
        entity.FindProperty(nameof(OrderWarehouseDelivery.MovementId))!.GetColumnName().Should().Be("movement_id");
        entity.FindProperty(nameof(OrderWarehouseDelivery.RecordedAt))!.GetColumnName().Should().Be("recorded_at");
        var foreignKey = entity.GetForeignKeys().Single();
        foreignKey.PrincipalEntityType.ClrType.Should().Be(typeof(OrderPosition));
        foreignKey.DeleteBehavior.Should().Be(DeleteBehavior.Restrict);

        var names = entity.GetIndexes().Select(index => index.GetDatabaseName())
            .Concat(entity.GetForeignKeys().Select(key => key.GetConstraintName()))
            .Append(entity.GetTableName());
        names.Should().OnlyContain(name => name != null && name.Length <= 63);
    }

    [Fact]
    public void Positionen_haben_den_Teilindex_der_Liste_R_L27_neben_den_bisherigen_Indizes()
    {
        using var context = OrderModelTests.CreateContext();
        var positions = DesignModel(context).FindEntityType(typeof(OrderPosition))!;

        var ready = positions.GetIndexes().Single(index => index.GetDatabaseName() == "ix_order_positions_ready_for_warehouse");
        ready.Properties.Select(p => p.Name).Should().Equal("TenantId", "TaskId");
        ready.GetFilter().Should().Be("status = 20 AND is_deleted = false");
        ready.IsUnique.Should().BeFalse();
        positions.GetIndexes().Should().Contain(
            index => index.Properties.Select(p => p.Name).SequenceEqual(new[] { "TaskId" }) && index.GetFilter() == null,
            "der Index auf task_id bleibt");
        OrderWarehouseRegistration.ReadyForWarehouseIndexName.Should().Be("ix_order_positions_ready_for_warehouse");
        OrderWarehouseRegistration.ReadyForWarehouseIndexFilter.Should().Be("status = 20 AND is_deleted = false");
    }

    [Fact]
    public void Registrierung_traegt_den_Datenzugriff_ein()
    {
        var services = new ServiceCollection().AddOrderWarehouse();

        var descriptor = services.Should().ContainSingle(service => service.ServiceType == typeof(IOrderWarehouseStore)).Subject;
        descriptor.ImplementationType.Should().Be(typeof(OrderWarehouseStore));
        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }

    // ---- Anweisungen -------------------------------------------------------------------------------

    [Fact]
    public void Liste_R_L27_liest_ueber_den_Teilindex_und_zaehlt_in_der_Datenbank()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).IssueTasksQuery(new WarehouseIssueTaskFilter(Guid.NewGuid(), 15_000_123, 2)).ToQueryString();

        sql.Should().Contain("status = 20", "feste Zahl wie der Teilindex");
        sql.Should().Contain("GROUP BY");
        sql.Should().Contain("count(*)");
        sql.Should().Contain("tenant_id = @");
        sql.Should().Contain("is_deleted");
        sql.Should().Contain("is_return");
        sql.Should().Contain("is_warehouse_rent");
        sql.Should().Contain("group_type_number IN (1, 3)").And.Subject.Should().NotContain("group_type_number = @");
        sql.Should().Contain("scheduling_department_id = @");
        sql.Should().MatchRegex(@"\.number = @");
        sql.Should().MatchRegex(@"ORDER BY \w+\.number, \w+\.number, \w+\.id");
    }

    [Fact]
    public void Liste_R_L27_ohne_Einschraenkung_hat_keine_Parameter_der_Suche()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).IssueTasksQuery(new WarehouseIssueTaskFilter(null, null, null)).ToQueryString();

        sql.Should().NotContain("scheduling_department_id");
        sql.Should().NotMatchRegex(@"\.number = @");
    }

    [Fact]
    public void Positionen_einer_Etappe_und_eines_Auftrags_ueber_ihre_Indizes()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = Store(context);

        var issue = store.IssuePositionsQuery(Guid.NewGuid()).ToQueryString();
        var byTask = store.ReturnPositionsQuery(Guid.NewGuid(), Guid.NewGuid()).ToQueryString();
        var byOrder = store.ReturnPositionsQuery(Guid.NewGuid(), null).ToQueryString();

        issue.Should().Contain("task_id = @").And.Contain("status = 20");
        issue.Should().MatchRegex(@"ORDER BY \w+\.sequence");
        byTask.Should().Contain("order_id = @").And.Contain("task_id = @").And.Contain("status > 15").And.Contain("delivered_quantity > 0.0");
        byOrder.Should().Contain("order_id = @").And.NotContain("task_id = @");
        byOrder.Should().Contain("is_deleted", "Positionen gelöschter Etappen und Aufträge gehören nicht dazu");
    }

    [Fact]
    public void Positionen_nach_Ids_auch_geloeschte_ueber_den_Primaerschluessel_und_den_Mandanten()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).PositionsByIdQuery([Guid.NewGuid()]).ToQueryString();
        var where = MainWhere(sql);

        where.Should().Contain(".id = ANY (@");
        where.Should().Contain("tenant_id = @");
        where.Should().NotContain("is_deleted");
    }

    [Fact]
    public void Etappe_zur_Nummer_unter_nicht_geloeschten_dann_unter_geloeschten_Auftraegen()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = Store(context);

        var active = store.ActiveOrderTaskQuery(15_000_123, 2).ToQueryString();
        var deleted = store.DeletedOrderTaskQuery(15_000_123, 2).ToQueryString();
        var byId = store.TaskByIdQuery(Guid.NewGuid()).ToQueryString();

        active.Should().MatchRegex(@"\.number = @").And.Contain("is_deleted");
        MainWhere(deleted).Should().Contain("tenant_id = @").And.MatchRegex(@"\.is_deleted AND");
        MainWhere(byId).Should().MatchRegex(@"\.id = @").And.Contain("tenant_id = @");
    }

    [Fact]
    public void Geloeschter_Auftrag_zur_Nummer_ueber_Mandant_und_Nummer_hoechstens_eine_Zeile()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).DeletedOrderQuery(15_000_123).ToQueryString();

        MainWhere(sql).Should().Contain("tenant_id = @").And.Contain("is_deleted").And.MatchRegex(@"\.number = @");
        sql.Should().Contain("LIMIT");
        sql.Should().Contain("deleted_at DESC");
    }

    [Fact]
    public void Erfasste_Bewegungen_ueber_den_eindeutigen_Index()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var where = MainWhere(Store(context).RecordedDeliveriesQuery([Guid.NewGuid(), Guid.NewGuid()]).ToQueryString());

        where.Should().Contain("tenant_id = @").And.Contain("movement_id = ANY (@");
    }

    [Fact]
    public void Bedarf_filtert_Zeitraum_Bereich_und_Gruppenart_in_der_Datenbank_und_begrenzt()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var filter = new WarehouseDemandFilter(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), Guid.NewGuid(), 3);

        var sql = Store(context).DemandQuery(filter).Take(OrderWarehouseRules.MaxDemandRows + 1).ToQueryString();

        sql.Should().Contain("date_from >= @").And.Contain("date_from <= @");
        sql.Should().Contain("department_id = @");
        sql.Should().Contain("group_type_number = @");
        sql.Should().Contain("is_warehouse_rent");
        sql.Should().Contain("LIMIT @");
        sql.Should().MatchRegex(@"ORDER BY \w+\.number, \w+\.number, \w+\.item_number");
    }

    [Fact]
    public async Task Verwerfen_loest_neue_Zeilen_und_setzt_geaenderte_auf_den_gelesenen_Stand()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = Store(context);
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            OrderEntryId.New(),
            OrderTaskId.New(),
            1,
            new OrderPositionItem(Guid.NewGuid(), "V-1", "Artikel V-1", 1, 1, false, true, false, null),
            new OrderPositionData { Quantity = 4m, UnitPrice = 10m, UnitPriceForeign = 10m });
        context.Attach(position);
        var status = position.Status;
        position.SetDeliveredQuantity(3m);
        position.RaiseStatus(OrderStatusRules.WarehouseIssued);
        var delivery = OrderWarehouseDelivery.Record(OrderWarehouseDeliveryId.New(), Guid.NewGuid(), position.Id, 3m, DateTimeOffset.UtcNow);
        await store.AddDeliveryAsync(delivery);

        var discarded = store.DiscardUnsavedChanges();

        discarded.Should().Be(2);
        context.Entry(delivery).State.Should().Be(EntityState.Detached);
        context.Entry(position).State.Should().Be(EntityState.Unchanged);
        position.DeliveredQuantity.Should().Be(0m);
        position.Status.Should().Be(status);
        context.ChangeTracker.HasChanges().Should().BeFalse("die Klammer des Aufrufers speichert danach nichts vom gescheiterten Befehl");
    }

    [Fact]
    public async Task Ohne_Ids_wird_die_Datenbank_nicht_gefragt()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = Store(context);

        (await store.GetPositionsAsync([])).Should().BeEmpty();
        (await store.ListRecordedDeliveriesAsync([])).Should().BeEmpty();
    }
}
