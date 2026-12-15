using FluentAssertions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Persistence;

/// <summary>
/// Prüft das Modell des Datenbankkontexts ohne Datenbank: Tabellen, Schlüssel, eindeutige Indizes,
/// Stellen und Filter (Entwurf Auftrag 3.1 bis 3.8). Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class OrderModelTests
{
    internal static OrderDbContext CreateContext(Guid? tenant = null)
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(tenant is not null);
        tenantContext.CurrentTenant.Returns(new TenantId(tenant ?? Guid.Empty));
        var options = new DbContextOptionsBuilder<OrderDbContext>()
            .UseNpgsql("Host=localhost;Database=helios_model_only")
            .Options;
        return new OrderDbContext(options, tenantContext);
    }

    private static IModel DesignModel(OrderDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    [Fact]
    public void Alle_Tabellen_liegen_im_Schema_orders()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var tables = model.GetEntityTypes().Select(entity => (entity.GetSchema(), entity.GetTableName())).ToList();

        tables.Should().BeEquivalentTo(new[]
        {
            ("orders", "orders"),
            ("orders", "order_totals"),
            ("orders", "order_tasks"),
            ("orders", "order_positions"),
            ("orders", "order_task_addresses"),
            ("orders", "order_task_requirements"),
            ("orders", "order_task_assignments"),
            ("orders", "order_carriers"),
            ("orders", "order_carrier_calculation_lines"),
            ("orders", "order_claims"),
            ("orders", "order_claim_journal"),
            ("orders", "order_number_counters"),
            ("orders", "order_task_reports"),
            ("orders", "order_task_report_resources"),
            ("orders", "order_position_reports"),
            ("orders", "order_warehouse_deliveries"),
            ("orders", "order_warehouse_requests"),
        });
    }

    [Fact]
    public void Auftragsnummer_ist_je_Mandant_eindeutig_unter_nicht_geloeschten()
    {
        using var context = CreateContext();
        var orders = Entity<OrderEntry>(DesignModel(context));

        var numberIndex = orders.GetIndexes().Single(index => index.IsUnique && index.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Number"]));
        var deletedNumberIndex = orders.GetIndexes().Single(index => !index.IsUnique && index.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Number"]));
        var legacyIndex = orders.GetIndexes().Single(index => index.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "LegacyId"]));

        numberIndex.IsUnique.Should().BeTrue();
        numberIndex.GetFilter().Should().Be("is_deleted = false");
        deletedNumberIndex.GetFilter().Should().Be("is_deleted = true", "Lager (W2): unbekannte Nummer auch unter gelöschten Aufträgen suchen");
        legacyIndex.IsUnique.Should().BeTrue();
        legacyIndex.GetFilter().Should().Be("legacy_id IS NOT NULL");
        orders.GetIndexes().Should().Contain(index => index.Properties.Select(p => p.Name).SequenceEqual(new[] { "TenantId", "DepartmentId", "OrderDate" }));
    }

    [Fact]
    public void Jede_Tabelle_mit_altem_Schluessel_hat_einen_eindeutigen_Index_je_Mandant()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        foreach (var entity in model.GetEntityTypes().Where(entity => entity.FindProperty("LegacyId") is not null))
        {
            entity.GetIndexes()
                .Should().Contain(
                    index => index.IsUnique && index.Properties.Select(p => p.Name).SequenceEqual(new[] { "TenantId", "LegacyId" }),
                    because: entity.GetTableName() + " braucht (tenant_id, legacy_id) eindeutig (Entwurf 3.8)");
        }
    }

    [Fact]
    public void Etappennummer_ist_je_Auftrag_eindeutig_unter_nicht_geloeschten()
    {
        using var context = CreateContext();
        var tasks = Entity<OrderTask>(DesignModel(context));

        var index = tasks.GetIndexes().Single(candidate => candidate.Properties.Select(p => p.Name).SequenceEqual(["OrderId", "Number"]));

        index.IsUnique.Should().BeTrue();
        index.GetFilter().Should().Be("is_deleted = false");
    }

    [Fact]
    public void Eigene_Zeilen_tragen_ihre_eigene_Versionsmarke()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        foreach (var type in new[] { typeof(OrderEntry), typeof(OrderTask), typeof(OrderPosition), typeof(OrderTaskAddress), typeof(OrderTaskRequirement), typeof(OrderTaskAssignment), typeof(OrderCarrier), typeof(OrderClaim), typeof(OrderTotals) })
        {
            var version = model.FindEntityType(type)!.FindProperty("Version")!;
            version.IsConcurrencyToken.Should().BeTrue(type.Name);
            version.GetColumnName().Should().Be("xmin", type.Name);
        }
    }

    [Fact]
    public void Summen_haben_die_Id_des_Auftrags_als_Schluessel()
    {
        using var context = CreateContext();
        var totals = Entity<OrderTotals>(DesignModel(context));

        var key = totals.FindPrimaryKey()!;

        key.Properties.Should().ContainSingle().Which.GetColumnName().Should().Be("order_id");
        totals.GetForeignKeys().Should().ContainSingle(foreignKey => foreignKey.PrincipalEntityType.ClrType == typeof(OrderEntry));
    }

    [Fact]
    public void Zaehler_hat_den_Schluessel_Mandant_und_Bereichsnummer()
    {
        using var context = CreateContext();
        var counter = Entity<OrderNumberCounter>(DesignModel(context));

        counter.FindPrimaryKey()!.Properties.Select(property => property.GetColumnName())
            .Should().Equal("tenant_id", "department_number");
        counter.GetQueryFilter().Should().BeNull("der Zähler wird nur über die eine Anweisung geschrieben");
    }

    [Fact]
    public void Geld_Mengen_und_Kurs_haben_die_Stellen_des_Entwurfs()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var position = Entity<OrderPosition>(model);
        var order = Entity<OrderEntry>(model);
        var task = Entity<OrderTask>(model);

        position.FindProperty(nameof(OrderPosition.TotalAmountForeign))!.GetPrecision().Should().Be(18);
        position.FindProperty(nameof(OrderPosition.TotalAmountForeign))!.GetScale().Should().Be(2);
        position.FindProperty(nameof(OrderPosition.Quantity))!.GetPrecision().Should().Be(10);
        order.FindProperty(nameof(OrderEntry.ExchangeRate))!.GetScale().Should().Be(6);
        task.FindProperty(nameof(OrderTask.BreakHours))!.GetScale().Should().Be(5);
        order.FindProperty(nameof(OrderEntry.Title))!.GetMaxLength().Should().Be(500);
        order.FindProperty(nameof(OrderEntry.Language))!.GetMaxLength().Should().Be(2);
    }

    [Fact]
    public void Kalkulationszeilen_und_Journal_werden_immer_mitgeladen()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        Entity<OrderCarrier>(model).FindNavigation(nameof(OrderCarrier.CalculationLines))!.IsEagerLoaded.Should().BeTrue();
        Entity<OrderClaim>(model).FindNavigation(nameof(OrderClaim.Journal))!.IsEagerLoaded.Should().BeTrue();
        Entity<OrderCarrier>(model).FindNavigation(nameof(OrderCarrier.OrderedCalculationLines)).Should().BeNull();
    }

    [Fact]
    public void Mandanten_und_Loeschfilter_gelten_fuer_die_eigenen_Zeilen()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        foreach (var type in new[] { typeof(OrderEntry), typeof(OrderTask), typeof(OrderPosition), typeof(OrderTotals), typeof(OrderClaim) })
        {
            model.FindEntityType(type)!.GetQueryFilter().Should().NotBeNull(type.Name);
        }
    }

    [Fact]
    public void Abfragen_lassen_sich_ohne_Datenbank_uebersetzen()
    {
        using var context = CreateContext(Guid.NewGuid());
        var order = OrderEntryId.New();
        var parents = new List<OrderEntryId?> { order };

        var sql = context.Set<OrderEntry>()
            .Where(entry => parents.Contains(entry.ParentOrderId) && EF.Functions.ILike(entry.Title, "%x%", "\\"))
            .OrderBy(entry => entry.Number)
            .ToQueryString();

        sql.Should().Contain("FROM orders.orders");
        sql.Should().Contain("is_deleted");
        sql.Should().Contain("tenant_id");
    }
}
