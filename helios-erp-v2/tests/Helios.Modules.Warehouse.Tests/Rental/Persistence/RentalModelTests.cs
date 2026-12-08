#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Persistence;

/// <summary>
/// Modell der Tabellen des Mietkontos ohne Datenbank (Entwurf Mietkonto 3.1 bis 3.6): Tabellen, Schlüssel,
/// Indizes mit Filtern, Stellen und JSON-Spalten. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class RentalModelTests
{
    private const int PostgresNameMaxLength = 63;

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
        entity.GetIndexes().Single(index => index.Name is null && index.Properties.Select(p => p.Name).SequenceEqual(properties));

    private static IIndex Named(IEntityType entity, string name) => entity.GetIndexes().Single(index => index.Name == name);

    private static string Column(IEntityType entity, string property)
    {
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        return entity.FindProperty(property)!.GetColumnName(table)!;
    }

    [Fact]
    public void Die_sieben_Tabellen_liegen_im_Schema_warehouse()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var tables = model.GetEntityTypes()
            .Where(entity => entity.GetTableName()!.StartsWith("rent_", StringComparison.Ordinal))
            .Select(entity => (entity.GetSchema(), entity.GetTableName()))
            .ToList();

        tables.Should().BeEquivalentTo(new[]
        {
            ("warehouse", "rent_accounts"),
            ("warehouse", "rent_account_lines"),
            ("warehouse", "rent_journal_entries"),
            ("warehouse", "rent_history_runs"),
            ("warehouse", "rent_history_entries"),
            ("warehouse", "rent_transfers"),
            ("warehouse", "rent_transfer_steps"),
        });
    }

    [Fact]
    public void Jede_Tabelle_hat_Mandant_Audit_Soft_Delete_und_xmin()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        foreach (var type in new[] { typeof(RentAccount), typeof(RentAccountLine), typeof(RentJournalEntry), typeof(RentHistoryRun), typeof(RentHistoryEntry), typeof(RentTransfer), typeof(RentTransferStep) })
        {
            var entity = model.FindEntityType(type)!;
            entity.FindPrimaryKey()!.Properties.Select(p => p.Name).Should().Equal("Id");
            entity.FindProperty("TenantId").Should().NotBeNull(type.Name);
            entity.FindProperty("IsDeleted").Should().NotBeNull(type.Name);
            entity.FindProperty("CreatedBy")!.GetMaxLength().Should().Be(RentalValues.AuditUserMaxLength);
            entity.FindProperty("Version")!.IsConcurrencyToken.Should().BeTrue(type.Name);
            entity.GetQueryFilter().Should().NotBeNull(type.Name + " braucht Mandanten- und Löschfilter");
        }
    }

    [Fact]
    public void Festpreis_je_Periode_ist_ein_Betrag_mit_zwei_Stellen_und_darf_fehlen_C091()
    {
        using var context = CreateContext();
        var lines = Entity<RentAccountLine>(DesignModel(context));
        var property = lines.FindProperty(nameof(RentAccountLine.FixedPricePerPeriod))!;

        Column(lines, nameof(RentAccountLine.FixedPricePerPeriod)).Should().Be("fixed_price_per_period");
        lines.GetTableName().Should().Be("rent_account_lines");
        property.GetPrecision().Should().Be(RentalValues.MoneyPrecision);
        property.GetScale().Should().Be(RentalValues.MoneyScale);
        property.IsNullable.Should().BeTrue();
        lines.GetIndexes().Should().NotContain(index => index.Properties.Any(p => p.Name == nameof(RentAccountLine.FixedPricePerPeriod)));
    }

    [Fact]
    public void Mengen_haben_zwei_Stellen_und_Betraege_achtzehn()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var lines = Entity<RentAccountLine>(model);
        var entries = Entity<RentJournalEntry>(model);
        var history = Entity<RentHistoryEntry>(model);

        foreach (var (entity, property) in new[] { (lines, "Quantity"), (lines, "ReturnedQuantity"), (entries, "Quantity") })
        {
            entity.FindProperty(property)!.GetPrecision().Should().Be(RentalValues.QuantityPrecision, property);
            entity.FindProperty(property)!.GetScale().Should().Be(RentalValues.QuantityScale, property);
        }

        foreach (var property in new[] { "Quantity", "ReturnedQuantity", "Balance", "UnitPrice", "Amount" })
        {
            history.FindProperty(property)!.GetPrecision().Should().Be(RentalValues.MoneyPrecision, property);
            history.FindProperty(property)!.GetScale().Should().Be(RentalValues.MoneyScale, property);
        }

        entries.FindProperty("Text")!.GetMaxLength().Should().BeNull("übernommene Texte bleiben ungekürzt");
        history.FindProperty("Text")!.GetMaxLength().Should().Be(RentalValues.TextMaxLength);
        history.FindProperty("ExportReference")!.GetMaxLength().Should().Be(RentalValues.ExportReferenceMaxLength);
        Entity<RentTransfer>(model).FindProperty("Message")!.GetMaxLength().Should().Be(RentalValues.MessageMaxLength);
    }

    [Fact]
    public void Berechnete_Werte_sind_nicht_im_Modell()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        foreach (var name in new[] { "Balance", "Reference", "Item", "EntriesInOrder" })
        {
            Entity<RentAccountLine>(model).FindProperty(name).Should().BeNull(name);
        }

        Entity<RentJournalEntry>(model).FindProperty("SignedQuantity").Should().BeNull();
        Entity<RentHistoryRun>(model).FindProperty("IsFinished").Should().BeNull();
        Entity<RentTransfer>(model).FindProperty("NextOpenStep").Should().BeNull();
        Entity<RentTransfer>(model).FindNavigation("NextOpenStep").Should().BeNull();
    }

    [Fact]
    public void Konto_ist_je_Mandant_Kunde_und_Art_eindeutig()
    {
        using var context = CreateContext();
        var accounts = Entity<RentAccount>(DesignModel(context));

        var unique = Named(accounts, RentAccountConfiguration.CustomerKindIndexName);

        unique.IsUnique.Should().BeTrue();
        unique.Properties.Select(p => p.Name).Should().Equal("TenantId", "CustomerId", "Kind");
        unique.GetFilter().Should().Be("is_deleted = false");
    }

    [Fact]
    public void Jede_Tabelle_mit_altem_Schluessel_hat_einen_eindeutigen_Index_je_Mandant()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        foreach (var type in new[] { typeof(RentAccount), typeof(RentAccountLine), typeof(RentJournalEntry) })
        {
            var legacy = Index(model.FindEntityType(type)!, "TenantId", "LegacyId");
            legacy.IsUnique.Should().BeTrue(type.Name);
            legacy.GetFilter().Should().Be("legacy_id IS NOT NULL");
        }
    }

    [Fact]
    public void Positionen_haben_die_Indizes_der_Suche_und_der_Nachtlaeufe()
    {
        using var context = CreateContext();
        var lines = Entity<RentAccountLine>(DesignModel(context));

        foreach (var columns in new[] { new[] { "AccountId", "TenantId" }, ["TenantId", "OrderId"], ["TenantId", "TaskId", "ItemId"], ["TenantId", "ItemId"], ["TenantId", "DossierNumber"], ["TenantId", "OrderNumber"] })
        {
            Index(lines, columns).IsUnique.Should().BeFalse(string.Join(",", columns));
        }

        lines.GetIndexes().Should().NotContain(
            index => index.Properties.Count == 1 && index.Properties[0].Name == "AccountId",
            "der Index (account_id, tenant_id) dient auch dem Fremdschlüssel");

        var byDate = Named(lines, RentAccountLineConfiguration.OpenByOrderDateIndexName);
        byDate.Properties.Select(p => p.Name).Should().Equal("TenantId", "OrderDate");
        byDate.IsDescending.Should().Equal(false, true);
        byDate.GetFilter().Should().Be("is_closed = false");
        Named(lines, RentAccountLineConfiguration.UnsettledByAccountIndexName).GetFilter().Should().Be("quantity <> returned_quantity");

        foreach (var name in new[] { RentAccountLineConfiguration.OpenByIdIndexName, RentAccountLineConfiguration.AutoCloseIndexName, RentAccountLineConfiguration.HistoryIndexName })
        {
            Named(lines, name).Properties.Select(p => p.Name).Should().Equal("TenantId", "Id");
        }

        Named(lines, RentAccountLineConfiguration.AutoCloseIndexName).GetFilter().Should().Be(RentAccountLineConfiguration.AutoCloseFilter);
        Named(lines, RentAccountLineConfiguration.HistoryIndexName).GetFilter().Should().Be(RentAccountLineConfiguration.HistoryFilter);
    }

    [Fact]
    public void Die_Filter_nennen_vorhandene_Spalten_und_die_Werte_der_Aufzaehlungen()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var lines = Entity<RentAccountLine>(model);
        var entries = Entity<RentJournalEntry>(model);

        foreach (var property in new[] { "PositionId", "ItemGroupTypeNumber", "IsWarehouseRent", "HasSerialNumbers", "Quantity", "ReturnedQuantity", "IsClosed" })
        {
            var column = Column(lines, property);
            RentAccountLineConfiguration.AutoCloseFilter.Contains(column, StringComparison.Ordinal)
                .Should().Be(property != "IsClosed", "R-46 nimmt auch geschlossene Positionen: " + property);
            RentAccountLineConfiguration.HistoryFilter.Contains(column, StringComparison.Ordinal)
                .Should().Be(property != "HasSerialNumbers", "R-51 fragt nicht nach Seriennummern: " + property);
        }

        RentAccountLineConfiguration.AutoCloseFilter.Should().Contain($"item_group_type_number = {RentLineRules.RentGroupType}");
        RentJournalEntryConfiguration.UnrecordedSalesFilter.Should().Be($"{Column(entries, "IsRecordedInHistory")} = false AND {Column(entries, "Kind")} IN ({(int)RentEntryKind.Sale}, {(int)RentEntryKind.AutoReturn})");
        RentJournalEntryConfiguration.MovementFilter.Should().StartWith(Column(entries, "MovementId"));
        Entity<RentHistoryEntry>(model).FindProperty("ExportedAt").Should().NotBeNull();
        RentHistoryEntryConfiguration.PendingFilter.Should().StartWith(Column(Entity<RentHistoryEntry>(model), "ExportedAt"));
    }

    [Fact]
    public void Journal_hat_die_Indizes_fuer_Valuta_Verkaeufe_und_Lagerbewegungen()
    {
        using var context = CreateContext();
        var entries = Entity<RentJournalEntry>(DesignModel(context));

        Index(entries, "LineId", "ValueDate").Should().NotBeNull();
        var sales = Named(entries, RentJournalEntryConfiguration.UnrecordedSalesIndexName);
        sales.Properties.Select(p => p.Name).Should().Equal("TenantId", "LineId");
        sales.GetFilter().Should().Be("is_recorded_in_history = false AND kind IN (3, 4)");
        var movement = Named(entries, RentJournalEntryConfiguration.MovementIndexName);
        movement.Properties.Select(p => p.Name).Should().Equal("TenantId", "MovementId");
        movement.GetFilter().Should().Be("movement_id IS NOT NULL");
    }

    [Fact]
    public void Journal_gehoert_zur_Position_und_wird_mit_ihr_geloescht()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var lines = Entity<RentAccountLine>(model);

        var journal = lines.FindNavigation(nameof(RentAccountLine.Entries))!;
        journal.ForeignKey.DeleteBehavior.Should().Be(DeleteBehavior.Cascade);
        journal.ForeignKey.Properties.Select(p => p.Name).Should().Equal("LineId");
        journal.IsEagerLoaded.Should().BeFalse("1,6 Mio. Zeilen werden nur auf Wunsch geladen");
        journal.GetPropertyAccessMode().Should().Be(PropertyAccessMode.Field);

        var account = lines.GetForeignKeys().Single(fk => fk.PrincipalEntityType.ClrType == typeof(RentAccount));
        account.DeleteBehavior.Should().Be(DeleteBehavior.Restrict);
        account.Properties.Select(p => p.Name).Should().Equal("AccountId");

        Entity<RentJournalEntry>(model).FindProperty("HistoryRunId")!.IsNullable.Should().BeTrue();
    }

    [Fact]
    public void Mietverlauf_ein_Lauf_je_Tag_und_Schluessel_je_Mandant_eindeutig_auch_ueber_geloeschte()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var runs = Entity<RentHistoryRun>(model);
        var entries = Entity<RentHistoryEntry>(model);

        var day = Named(runs, RentHistoryRunConfiguration.RunDateIndexName);
        day.IsUnique.Should().BeTrue();
        day.Properties.Select(p => p.Name).Should().Equal("TenantId", "RunDate");
        day.GetFilter().Should().Be("is_deleted = false");

        var key = Named(entries, RentHistoryEntryConfiguration.ExportKeyIndexName);
        key.IsUnique.Should().BeTrue();
        key.Properties.Select(p => p.Name).Should().Equal("TenantId", "ExportKey");
        key.GetFilter().Should().BeNull();
        Named(entries, RentHistoryEntryConfiguration.PendingIndexName).GetFilter().Should().Be("exported_at IS NULL");
        Index(entries, "RunId").Should().NotBeNull();
        runs.FindNavigation(nameof(RentHistoryRun.Entries))!.ForeignKey.DeleteBehavior.Should().Be(DeleteBehavior.Cascade);
    }

    [Fact]
    public void Transfer_Schritte_mit_JSON_Listen()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var transfers = Entity<RentTransfer>(model);
        var steps = Entity<RentTransferStep>(model);

        Index(transfers, "TenantId", "SourceDossierId").Should().NotBeNull();
        var sequence = Index(steps, "TransferId", "Sequence");
        sequence.IsUnique.Should().BeTrue();
        sequence.GetFilter().Should().Be("is_deleted = false");
        steps.FindProperty("LineIds")!.GetColumnType().Should().Be("jsonb");
        steps.FindProperty("PositionIds")!.GetColumnType().Should().Be("jsonb");
        transfers.FindNavigation(nameof(RentTransfer.Steps))!.ForeignKey.DeleteBehavior.Should().Be(DeleteBehavior.Cascade);
    }

    [Fact]
    public void Id_Listen_werden_als_nackte_Ids_geschrieben_und_gelesen()
    {
        using var context = CreateContext();
        var lineIds = Entity<RentTransferStep>(DesignModel(context)).FindProperty("LineIds")!;
        var converter = lineIds.GetValueConverter()!;
        var id = RentAccountLineId.New();

        var json = (string)converter.ConvertToProvider(new List<RentAccountLineId> { id })!;
        var back = (IReadOnlyList<RentAccountLineId>)converter.ConvertFromProvider(json)!;

        json.Should().Be($"[\"{id.Value:D}\"]");
        back.Should().Equal(id);
        ((IReadOnlyList<RentAccountLineId>)converter.ConvertFromProvider(string.Empty)!).Should().BeEmpty();
        lineIds.GetValueComparer().Equals(new List<RentAccountLineId> { id }, new[] { id }).Should().BeTrue();
    }

    [Fact]
    public void Namen_passen_in_PostgreSQL()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        foreach (var entity in model.GetEntityTypes().Where(e => e.GetTableName()!.StartsWith("rent_", StringComparison.Ordinal)))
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
    }
}
#endif
