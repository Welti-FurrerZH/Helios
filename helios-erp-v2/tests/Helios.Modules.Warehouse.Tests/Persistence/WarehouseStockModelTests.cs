#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Persistence;

/// <summary>
/// Modell der Tabellen des Lagerkerns ohne Datenbank (Entwurf «Lager» 3.1 bis 3.5, Gesamtplan 3.3):
/// Tabellen, Stellen, Indizes, Filter, Prüfregeln und Versionsmarke. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class WarehouseStockModelTests
{
    internal static readonly Guid Tenant = Guid.Parse("00000000-0000-7000-8000-0000000000c1");

    private const int PostgresNameMaxLength = 63;

    private static readonly Type[] CoreTypes =
    [
        typeof(StorageLocation),
        typeof(StorageLocationShare),
        typeof(StockBalance),
        typeof(StockMovement),
        typeof(InventoryRun),
        typeof(InventoryCount),
        typeof(InventoryLine),
        typeof(LocationOccupancy),
        typeof(WarehouseCounter),
    ];

    /// <summary>Kontext nur für Modell und SQL-Text; ohne <paramref name="tenant"/> ohne Mandant.</summary>
    internal static WarehouseDbContext CreateContext(Guid? tenant = null)
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(tenant is not null);
        tenantContext.CurrentTenant.Returns(new TenantId(tenant ?? Guid.Empty));
        var options = new DbContextOptionsBuilder<WarehouseDbContext>()
            .UseNpgsql("Host=localhost;Database=helios_model_only")
            .Options;
        return new WarehouseDbContext(options, tenantContext);
    }

    private static IModel DesignModel(WarehouseDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    private static IIndex Index(IEntityType entity, params string[] properties) =>
        entity.GetIndexes().Single(index => index.Properties.Select(p => p.Name).SequenceEqual(properties));

    private static List<IEntityType> Core(IModel model) => [.. CoreTypes.Select(type => model.FindEntityType(type)!)];

    [Fact]
    public void Tabellen_des_Lagerkerns_liegen_im_Schema_warehouse()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        Core(model).Select(entity => (entity.GetSchema(), entity.GetTableName())).Should().Equal(
            ("warehouse", "storage_locations"),
            ("warehouse", "storage_location_shares"),
            ("warehouse", "stock_balances"),
            ("warehouse", "stock_movements"),
            ("warehouse", "inventory_runs"),
            ("warehouse", "inventory_counts"),
            ("warehouse", "inventory_lines"),
            ("warehouse", "location_occupancies"),
            ("warehouse", "warehouse_counters"));
    }

    [Fact]
    public void Ein_Bestand_je_Ort_und_Artikel_und_Menge_nie_negativ_F_L05()
    {
        using var context = CreateContext();
        var balances = Entity<StockBalance>(DesignModel(context));

        var unique = Index(balances, "TenantId", "LocationId", "ItemId");
        unique.IsUnique.Should().BeTrue("im Original gab es doppelte Bestandszeilen je Ort und Artikel");
        unique.GetFilter().Should().BeNull();
        Index(balances, "TenantId", "ItemId").IsUnique.Should().BeFalse();
        balances.GetCheckConstraints().Select(check => (check.Name, check.Sql)).Should().Equal(("ck_stock_balances_quantity", "quantity >= 0"));
    }

    [Fact]
    public void Die_Indizes_des_Journals_decken_Stichtag_Ort_Auftrag_Vorgang_und_Abgleich()
    {
        using var context = CreateContext();
        var movements = Entity<StockMovement>(DesignModel(context));

        var ledger = Index(movements, "TenantId", "ItemId", "ValueDate");
        ledger.GetIncludeProperties().Should().Equal("Kind", "Quantity");
        Index(movements, "TenantId", "ValueDate").GetFilter().Should().BeNull();
        Index(movements, "TenantId", "FromLocationId").GetFilter().Should().Be("from_location_id IS NOT NULL");
        Index(movements, "TenantId", "ToLocationId").GetFilter().Should().Be("to_location_id IS NOT NULL");
        Index(movements, "PositionId").GetFilter().Should().Be("position_id IS NOT NULL");
        Index(movements, "TenantId", "OrderId").GetFilter().Should().Be("order_id IS NOT NULL");
        Index(movements, "TenantId", "BookingId", "LineNumber").IsUnique.Should().BeTrue("eine zweite Übermittlung bucht nicht doppelt (R-L35)");
        Index(movements, "OrderSync", "BookedAt").GetFilter().Should().Be("order_sync = 1");
        movements.GetCheckConstraints().Select(check => check.Sql).Should().BeEquivalentTo(new[] { "kind IN (1, 2, 3)", "order_sync IN (0, 1, 2, 3)" });
    }

    [Fact]
    public void Orte_Indizes_fuer_Kinder_Arten_Bereich_und_alten_Schluessel()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var locations = Entity<StorageLocation>(model);
        var shares = Entity<StorageLocationShare>(model);

        Index(locations, "TenantId", "ParentId").IsUnique.Should().BeFalse();
        Index(locations, "TenantId", "Kind").IsUnique.Should().BeFalse();
        Index(locations, "TenantId", "DepartmentId").GetFilter().Should().Be("kind = 1");
        var legacy = Index(locations, "TenantId", "LegacyMappingId");
        legacy.IsUnique.Should().BeTrue();
        legacy.GetFilter().Should().Be("legacy_mapping_id IS NOT NULL", "auch gelöschte Orte behalten ihren alten Schlüssel");
        locations.GetCheckConstraints().Single().Sql.Should().Be("kind BETWEEN 1 AND 6");

        Index(shares, "LocationId", "DepartmentId").IsUnique.Should().BeTrue();
        Index(shares, "TenantId", "DepartmentId").IsUnique.Should().BeFalse();
    }

    [Fact]
    public void Inventur_Nummer_eindeutig_Seriennummer_je_Lauf_einmal_Zeile_je_Ort_und_Artikel()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var runs = Entity<InventoryRun>(model);
        var counts = Entity<InventoryCount>(model);
        var lines = Entity<InventoryLine>(model);

        var number = Index(runs, "TenantId", "Number");
        number.IsUnique.Should().BeTrue();
        number.GetFilter().Should().BeNull("der Zähler vergibt keine Nummer zweimal, auch nicht nach dem Löschen");
        Index(runs, "TenantId", "DepartmentId").IsUnique.Should().BeFalse();

        var serial = Index(counts, "RunId", "SerialNumber");
        serial.IsUnique.Should().BeTrue();
        serial.GetFilter().Should().Be("serial_number <> ''");
        Index(counts, "RunId").IsUnique.Should().BeFalse();

        Index(lines, "RunId", "LocationId", "ItemId").IsUnique.Should().BeTrue();

        runs.GetCheckConstraints().Single().Sql.Should().Be("status IN (1, 2, 3, 4)", "F-L20: der Status 0 des Originals entfällt");
        counts.GetCheckConstraints().Single().Sql.Should().Be("status IN (1, 2, 3)");
        lines.GetCheckConstraints().Single().Sql.Should().Be("status IN (2, 3)");
        Entity<LocationOccupancy>(model).GetCheckConstraints().Single().Sql.Should().Be("source IN (1, 2)");
        Index(Entity<LocationOccupancy>(model), "LocationId").Should().NotBeNull();
    }

    [Fact]
    public void Ein_Gut_belegt_je_Mandant_hoechstens_einen_Platz()
    {
        using var context = CreateContext();
        var occupancies = Entity<LocationOccupancy>(DesignModel(context));

        var goods = Index(occupancies, "TenantId", "LegacyGoodsId");
        goods.IsUnique.Should().BeTrue("eine wiederholte Übernahme legt ein Gut nicht zweimal ab (KE R-KL-19: je Gut eine Zeile)");
        goods.GetFilter().Should().Be("legacy_goods_id IS NOT NULL", "neue Güter ohne alten Schlüssel bleiben frei");
        goods.GetDatabaseName().Should().Be("ix_location_occupancies_tenant_id_legacy_goods_id");
        Index(occupancies, "LocationId").IsUnique.Should().BeFalse();
    }

    [Fact]
    public void Jede_Tabelle_mit_altem_Schluessel_hat_einen_eindeutigen_Index_je_Mandant()
    {
        using var context = CreateContext();
        var withLegacyId = Core(DesignModel(context)).Where(entity => entity.FindProperty("LegacyId") is not null).ToList();

        withLegacyId.Select(entity => entity.ClrType).Should().BeEquivalentTo(
            new[] { typeof(StockMovement), typeof(InventoryRun), typeof(InventoryCount), typeof(InventoryLine) });
        foreach (var entity in withLegacyId)
        {
            var index = Index(entity, "TenantId", "LegacyId");
            index.IsUnique.Should().BeTrue(entity.ClrType.Name);
            index.GetFilter().Should().Be("legacy_id IS NOT NULL", entity.ClrType.Name);
        }
    }

    [Fact]
    public void Mengen_und_Masse_haben_die_Stellen_des_Entwurfs()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var decimals = Core(model)
            .SelectMany(entity => entity.GetProperties())
            .Where(property => (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(decimal))
            .ToList();
        decimals.Should().HaveCount(14);

        (int, int) Digits<T>(string name) => (Entity<T>(model).FindProperty(name)!.GetPrecision() ?? -1, Entity<T>(model).FindProperty(name)!.GetScale() ?? -1);
        foreach (var name in new[] { "VolumeM3", "LengthM", "BreadthM", "HeightM" })
        {
            Digits<StorageLocation>(name).Should().Be((10, 2), name);
        }

        // Masse der Fächer im WMS (W5, WK).
        foreach (var name in new[] { "BinLengthCm", "BinWidthCm", "BinHeightCm" })
        {
            Digits<StorageLocation>(name).Should().Be((10, 2), name);
        }

        Digits<StockBalance>(nameof(StockBalance.Quantity)).Should().Be((12, 2));
        Digits<StockMovement>(nameof(StockMovement.Quantity)).Should().Be((12, 2));
        Digits<InventoryCount>(nameof(InventoryCount.Quantity)).Should().Be((12, 2));
        Digits<InventoryLine>(nameof(InventoryLine.CountedQuantity)).Should().Be((12, 2));
        Digits<InventoryLine>(nameof(InventoryLine.SystemQuantity)).Should().Be((12, 2));
        Digits<InventoryLine>(nameof(InventoryLine.CorrectedQuantity)).Should().Be((12, 2));
        Digits<LocationOccupancy>(nameof(LocationOccupancy.Quantity)).Should().Be((12, 2));
        decimals.Should().OnlyContain(property => property.GetPrecision() != null && property.GetScale() == 2);
    }

    [Fact]
    public void Mandant_Loeschkennzeichen_und_Versionsmarke_xmin()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        foreach (var entity in Core(model).Where(entity => entity.ClrType != typeof(WarehouseCounter)))
        {
            entity.GetQueryFilter().Should().NotBeNull(entity.ClrType.Name);
            entity.FindProperty("TenantId").Should().NotBeNull(entity.ClrType.Name);
        }

        Core(model).Where(entity => entity.FindProperty("IsDeleted") is not null).Select(entity => entity.ClrType)
            .Should().BeEquivalentTo(new[] { typeof(StorageLocation), typeof(InventoryRun) }, "nur Orte und Läufe werden weich gelöscht");

        foreach (var entity in new[] { Entity<StorageLocation>(model), Entity<StockBalance>(model), Entity<InventoryRun>(model) })
        {
            var version = entity.FindProperty("Version")!;
            version.IsConcurrencyToken.Should().BeTrue(entity.ClrType.Name);
            version.GetColumnName().Should().Be("xmin", entity.ClrType.Name);
        }

        Entity<StockMovement>(model).FindProperty("Version").Should().BeNull("das Journal wird nur angehängt");
    }

    [Fact]
    public void Zaehlertabelle_mit_Schluessel_Mandant_und_Text_Gesamtplan_3_3()
    {
        using var context = CreateContext();
        var counter = Entity<WarehouseCounter>(DesignModel(context));

        counter.FindPrimaryKey()!.Properties.Select(p => p.Name).Should().Equal("TenantId", "Key");
        counter.FindProperty("Key")!.GetMaxLength().Should().Be(100);
        counter.FindProperty("Key")!.GetColumnName().Should().Be("key");
        counter.FindProperty("Value")!.ClrType.Should().Be(typeof(long));
        counter.FindProperty("Value")!.GetColumnName().Should().Be("value");
        counter.FindProperty("TenantId")!.GetColumnName().Should().Be("tenant_id");
        counter.GetQueryFilter().Should().BeNull("der Zähler liest den Mandanten als Parameter");
    }

    [Fact]
    public void Unterzeilen_gehoeren_zum_Aggregat_ohne_Fremdschluessel_in_andere_Tabellen()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var shares = Entity<StorageLocation>(model).FindNavigation("Shares")!;
        shares.IsEagerLoaded.Should().BeTrue("die Freigaben gehören zum Ort (R-L06)");
        shares.GetPropertyAccessMode().Should().Be(PropertyAccessMode.Field);
        shares.ForeignKey.DeleteBehavior.Should().Be(DeleteBehavior.Cascade);

        foreach (var name in new[] { "Counts", "Lines" })
        {
            var navigation = Entity<InventoryRun>(model).FindNavigation(name)!;
            navigation.IsEagerLoaded.Should().BeFalse(name);
            navigation.GetPropertyAccessMode().Should().Be(PropertyAccessMode.Field, name);
            navigation.ForeignKey.DeleteBehavior.Should().Be(DeleteBehavior.Cascade, name);
            navigation.ForeignKey.Properties.Select(p => p.Name).Should().Equal(new[] { "RunId" }, name);
        }

        Core(model).SelectMany(entity => entity.GetForeignKeys()).Select(key => (key.DeclaringEntityType.ClrType, key.PrincipalEntityType.ClrType))
            .Should().BeEquivalentTo(new[]
            {
                (typeof(StorageLocationShare), typeof(StorageLocation)),
                (typeof(InventoryCount), typeof(InventoryRun)),
                (typeof(InventoryLine), typeof(InventoryRun)),
            }, "Orte im Journal, Bestand und Belegung sind Momentaufnahmen ohne Fremdschlüssel (weich gelöschte Orte)");
    }

    [Fact]
    public void Alle_Namen_sind_snake_case_und_passen_in_die_63_Zeichen_von_PostgreSQL()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var names = new List<string>();
        foreach (var entity in Core(model))
        {
            var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
            names.Add(entity.GetTableName()!);
            names.AddRange(entity.GetProperties().Select(property => property.GetColumnName(table)!));
            names.AddRange(entity.GetIndexes().Select(index => index.GetDatabaseName()!));
            names.AddRange(entity.GetKeys().Select(key => key.GetName()!));
            names.AddRange(entity.GetForeignKeys().Select(foreignKey => foreignKey.GetConstraintName()!));
            names.AddRange(entity.GetCheckConstraints().Select(check => check.Name!));
        }

        names.Should().OnlyContain(name => name.Length <= PostgresNameMaxLength);
        names.Where(name => name != "xmin").Should().OnlyContain(name => name == name.ToLowerInvariant() && !name.Contains(' '));
        names.Should().Contain(new[] { "value_date", "from_location_id", "legacy_mapping_id", "volume_m3", "order_sync", "counted_by_name" });
        model.GetEntityTypes().SelectMany(entity => entity.GetIndexes()).Select(index => index.GetDatabaseName())
            .Should().OnlyHaveUniqueItems("zwei Indizes mit demselben Namen überschrieben einander");
    }

    [Fact]
    public void Texte_haben_die_Laengen_des_Entwurfs()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        int? Length<T>(string name) => Entity<T>(model).FindProperty(name)!.GetMaxLength();
        Length<StorageLocation>("Name").Should().Be(200);
        Length<StorageLocation>("Number").Should().Be(50);
        Length<StorageLocation>("City").Should().Be(100);
        Length<StockMovement>("FromPath").Should().Be(400);
        Length<StockMovement>("Text").Should().Be(1000);
        Length<StockMovement>("SyncNote").Should().Be(200);
        Length<InventoryRun>("Name").Should().Be(200);
        Length<InventoryCount>("SerialNumber").Should().Be(100);

        Core(model).SelectMany(entity => entity.GetProperties())
            .Where(property => property.ClrType == typeof(string))
            .Should().OnlyContain(property => property.GetMaxLength() != null, "kein Text ohne Grenze");
    }
}
#endif
