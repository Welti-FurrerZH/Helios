#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Persistence;

/// <summary>
/// Modell der Tabellen des Kundenlagers ohne Datenbank (Entwurf Kundenlager 3.6, 3.7): Tabellen, Spalten,
/// Indizes mit Filtern, Fremdschlüssel und Abfragefilter. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class CustomerStorageModelTests
{
    private const int PostgresNameMaxLength = 63;

    private static IModel DesignModel(WarehouseDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    private static IIndex Index(IEntityType entity, params string[] columns) =>
        entity.GetIndexes().Single(index => index.Properties.Select(p => Column(entity, p.Name)).SequenceEqual(columns));

    private static string Column(IEntityType entity, string property)
    {
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        return entity.FindProperty(property)!.GetColumnName(table)!;
    }

    private static IProperty Property(IEntityType entity, string property) => entity.FindProperty(property)!;

    [Fact]
    public void Die_drei_Tabellen_liegen_im_Schema_warehouse_mit_Mandant_Audit_Soft_Delete_und_xmin()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        foreach (var (type, table) in new[]
        {
            (typeof(CustomerGood), "customer_goods"),
            (typeof(GoodsJournalEntry), "customer_goods_journal"),
            (typeof(CustomerStoragePosition), "customer_storage_positions"),
        })
        {
            var entity = model.FindEntityType(type)!;
            entity.GetSchema().Should().Be("warehouse");
            entity.GetTableName().Should().Be(table);
            entity.GetQueryFilter().Should().NotBeNull("Mandant und gelöscht filtert HeliosDbContext");
            foreach (var column in new[] { "tenant_id", "created_at", "created_by", "modified_at", "is_deleted", "deleted_at", "xmin" })
            {
                entity.GetProperties().Select(p => Column(entity, p.Name)).Should().Contain(column, $"{table} braucht {column}");
            }

            Property(entity, "Version").IsConcurrencyToken.Should().BeTrue();
        }
    }

    [Fact]
    public void Gueter_Spalten_Stellen_und_aufbewahrte_Altfelder()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var goods = Entity<CustomerGood>(DesignModel(context));

        Property(goods, nameof(CustomerGood.Quantity)).GetPrecision().Should().Be(10);
        Property(goods, nameof(CustomerGood.Quantity)).GetScale().Should().Be(2);
        Property(goods, nameof(CustomerGood.ReturnedQuantity)).GetPrecision().Should().Be(10);
        Property(goods, nameof(CustomerGood.NetWeight)).GetPrecision().Should().Be(18);
        Property(goods, nameof(CustomerGood.NetWeight)).GetScale().Should().Be(2);
        Property(goods, nameof(CustomerGood.Description)).GetMaxLength().Should().BeNull("übernommene Texte bleiben ungekürzt");
        Property(goods, nameof(CustomerGood.Description)).IsNullable.Should().BeFalse();
        Property(goods, nameof(CustomerGood.FineArtDetails)).GetColumnType().Should().Be("jsonb");
        Property(goods, nameof(CustomerGood.LocationId)).IsNullable.Should().BeTrue();
        Property(goods, nameof(CustomerGood.RentAccountLineId)).IsNullable.Should().BeTrue();
        Column(goods, nameof(CustomerGood.RentAccountLineId)).Should().Be("rent_account_line_id");
        goods.FindProperty(nameof(CustomerGood.Balance)).Should().BeNull("abgeleitet");
        goods.FindProperty(nameof(CustomerGood.IsStored)).Should().BeNull("abgeleitet");
    }

    [Fact]
    public void Gueter_Indizes_nach_Entwurf_3_7()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var goods = Entity<CustomerGood>(DesignModel(context));

        Index(goods, "tenant_id", "unique_number").IsUnique.Should().BeTrue();
        Index(goods, "tenant_id", "unique_number").GetFilter().Should().BeNull("die Nr. bleibt auch unter gelöschten eindeutig");
        Index(goods, "tenant_id", "customer_id", "label_number").IsUnique.Should().BeFalse("übernommene Doppel bleiben (A-KL-16)");
        Index(goods, "rent_account_line_id").GetFilter().Should().Be("rent_account_line_id IS NOT NULL");
        Index(goods, "location_id").GetFilter().Should().Be("location_id IS NOT NULL");
        Index(goods, "tenant_id", "legacy_id").IsUnique.Should().BeTrue();
        Index(goods, "tenant_id", "legacy_id").GetFilter().Should().Be("legacy_id IS NOT NULL");
        // Teilwortsuche nach Eigentümer und Bezeichnung (R-KL-20, R-KL-34): Trigramm-Indizes, nur nicht gelöschte Güter.
        foreach (var column in new[] { "owner", "description" })
        {
            var search = Index(goods, column);
            search.GetMethod().Should().Be("gin");
            search.GetOperators().Should().Equal("gin_trgm_ops");
            search.GetFilter().Should().Be("is_deleted = false");
        }

        goods.GetIndexes().Should().HaveCount(7);
    }

    [Fact]
    public void Journal_gehoert_zum_Gut_und_hat_seine_Indizes()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var journal = Entity<GoodsJournalEntry>(model);

        var foreignKey = journal.GetForeignKeys().Should().ContainSingle().Subject;
        foreignKey.PrincipalEntityType.ClrType.Should().Be(typeof(CustomerGood));
        foreignKey.DeleteBehavior.Should().Be(DeleteBehavior.Restrict);
        foreignKey.IsRequired.Should().BeTrue();

        var byGood = Index(journal, "good_id", "moved_at");
        byGood.IsDescending.Should().Equal(false, true);
        Index(journal, "order_id").GetFilter().Should().Be("order_id IS NOT NULL");
        Index(journal, "tenant_id", "legacy_id").IsUnique.Should().BeTrue();
        journal.GetIndexes().Should().HaveCount(3, "der Index (good_id, moved_at) dient auch dem Fremdschlüssel");

        Property(journal, nameof(GoodsJournalEntry.Movement)).ClrType.Should().Be(typeof(int), "Typen 5 bis 7 bleiben als Zahl");
        Property(journal, nameof(GoodsJournalEntry.Quantity)).GetPrecision().Should().Be(10);
        Property(journal, nameof(GoodsJournalEntry.Text)).GetMaxLength().Should().BeNull();
        Property(journal, nameof(GoodsJournalEntry.FineArtDetails)).GetColumnType().Should().Be("jsonb");
        Column(journal, nameof(GoodsJournalEntry.FromLocationId)).Should().Be("from_location_id");
    }

    [Fact]
    public void Eine_Zuordnung_je_Position_unter_den_nicht_geloeschten()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var positions = Entity<CustomerStoragePosition>(DesignModel(context));

        var unique = Index(positions, "tenant_id", "position_id");
        unique.IsUnique.Should().BeTrue();
        unique.GetFilter().Should().Be("is_deleted = false");
        unique.GetDatabaseName().Should().Be(CustomerStoragePositionConfiguration.PositionIndexName);
        Index(positions, "tenant_id", "order_id").IsUnique.Should().BeFalse();
        Index(positions, "line_id").IsUnique.Should().BeFalse();
        positions.GetForeignKeys().Should().BeEmpty("Verweise über Bereiche nur als Id (3.10)");
    }

    [Fact]
    public void Namen_passen_in_PostgreSQL_und_sind_im_Modell_eindeutig()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var ours = new[] { typeof(CustomerGood), typeof(GoodsJournalEntry), typeof(CustomerStoragePosition) };

        foreach (var entity in ours.Select(type => model.FindEntityType(type)!))
        {
            foreach (var index in entity.GetIndexes())
            {
                index.GetDatabaseName()!.Length.Should().BeLessThanOrEqualTo(PostgresNameMaxLength, index.GetDatabaseName());
            }

            foreach (var key in entity.GetForeignKeys())
            {
                key.GetConstraintName()!.Length.Should().BeLessThanOrEqualTo(PostgresNameMaxLength, key.GetConstraintName());
            }
        }

        model.GetEntityTypes().SelectMany(entity => entity.GetIndexes()).Select(index => index.GetDatabaseName())
            .Should().OnlyHaveUniqueItems();
    }
}
#endif
