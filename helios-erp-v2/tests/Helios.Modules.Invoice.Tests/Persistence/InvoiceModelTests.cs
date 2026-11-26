#if HELIOS_INVOICE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Modules.Invoice.Tests.Domain;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Persistence;

/// <summary>
/// Prüft das Modell des Datenbankkontexts ohne Datenbank: Tabellen, Schlüssel, eindeutige Indizes,
/// Stellen und Filter (Entwurf 3.1 bis 3.5). Eine Verbindung wird nie geöffnet.
/// </summary>
/// <remarks>
/// Die Tests dieses Ordners brauchen den Projektverweis auf <c>Helios.Modules.Invoice.Infrastructure</c>
/// und das Symbol <c>HELIOS_INVOICE_INFRASTRUCTURE</c> im Testprojekt (Bericht des Pakets R1).
/// </remarks>
public sealed class InvoiceModelTests
{
    private const int PostgresNameMaxLength = 63;

    internal static InvoiceDbContext CreateContext(Guid? tenant = null, params IInterceptor[] interceptors)
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(tenant is not null);
        tenantContext.CurrentTenant.Returns(new TenantId(tenant ?? Guid.Empty));
        var options = new DbContextOptionsBuilder<InvoiceDbContext>()
            .UseNpgsql("Host=localhost;Database=helios_model_only")
            .AddInterceptors(interceptors)
            .Options;
        return new InvoiceDbContext(options, tenantContext);
    }

    private static IModel DesignModel(InvoiceDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    private static IIndex Index(IEntityType entity, params string[] properties) =>
        entity.GetIndexes().Single(index => index.Name is null && index.Properties.Select(p => p.Name).SequenceEqual(properties));

    [Fact]
    public void Alle_Tabellen_liegen_im_Schema_invoice()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var tables = model.GetEntityTypes().Select(entity => (entity.GetSchema(), entity.GetTableName())).ToList();

        tables.Should().BeEquivalentTo(new[]
        {
            ("invoice", "invoices"),
            ("invoice", "invoice_lines"),
            ("invoice", "invoice_line_periods"),
            ("invoice", "invoice_vat_totals"),
            ("invoice", "invoice_advance_deductions"),
            ("invoice", "invoice_journal"),
            ("invoice", "invoice_ledger_exports"),
            ("invoice", "invoice_number_counters"),
            ("invoice", "invoice_series_runs"),
            ("invoice", "invoice_series_run_items"),
        });
    }

    [Fact]
    public void R60_Die_Nummer_ist_je_Mandant_eindeutig_ausser_bei_uebernommenen_Rechnungen()
    {
        using var context = CreateContext();
        var invoices = Entity<InvoiceDocument>(DesignModel(context));

        var unique = invoices.GetIndexes().Single(index => index.Name == InvoiceDocumentConfiguration.UniqueNumberIndexName);
        var all = invoices.GetIndexes().Single(index => index.Name == InvoiceDocumentConfiguration.NumberIndexName);

        unique.IsUnique.Should().BeTrue();
        unique.Properties.Select(p => p.Name).Should().Equal("TenantId", "Number");
        unique.GetFilter().Should().Be("number IS NOT NULL AND is_legacy = false");
        all.IsUnique.Should().BeFalse("der Zähler und die Suche lesen auch übernommene Nummern");
        all.GetFilter().Should().BeNull();
        all.Properties.Select(p => p.Name).Should().Equal("TenantId", "Number");
        invoices.GetCheckConstraints().Select(check => check.Sql).Should().Contain(["number IS NULL OR number > 0", "status IN (35, 40, 45)"]);
    }

    [Fact]
    public void Die_Indizes_des_Entwurfs_sind_vorhanden()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var invoices = Entity<InvoiceDocument>(model);
        var lines = Entity<InvoiceLine>(model);

        foreach (var column in new[] { "DossierId", "CustomerId", "Status", "InvoiceDate", "SeriesRunId", "FinalizedAt", "CurrencyId", "BankId", "VatCodeId", "SourceInvoiceId" })
        {
            Index(invoices, "TenantId", column).IsUnique.Should().BeFalse(column);
        }

        Index(invoices, "TenantId", "DepartmentId", "Number").IsUnique.Should().BeFalse();
        Index(lines, "InvoiceId", "Sequence").Should().NotBeNull();
        Index(lines, "OrderPositionId").IsUnique.Should().BeFalse("die Wahrheit «Position gehört zu Rechnung» führt der Auftrag");
        Index(lines, "OrderId").Should().NotBeNull();
        Index(lines, "OrderTaskId").Should().NotBeNull();
        Index(lines, "LedgerAccountNumber").Should().NotBeNull();
        Index(lines, "TenantId", "VatCodeId").Should().NotBeNull();

        var vat = Index(Entity<InvoiceVatTotal>(model), "InvoiceId", "VatCodeId", "RatePercent");
        vat.IsUnique.Should().BeTrue();
        vat.GetFilter().Should().Be("is_deleted = false");

        var deduction = Index(Entity<InvoiceAdvanceDeduction>(model), "InvoiceId", "AdvanceInvoiceId");
        deduction.IsUnique.Should().BeTrue();
        deduction.GetFilter().Should().Be("is_deleted = false");

        Index(Entity<InvoiceLedgerExport>(model), "InvoiceId").IsUnique.Should().BeTrue("je Rechnung höchstens ein Übergabesatz");
        Index(Entity<InvoiceLedgerExport>(model), "TenantId", "State", "QueuedAt").Should().NotBeNull();
        Index(Entity<InvoiceJournalEntry>(model), "InvoiceId", "At").Should().NotBeNull();
        Index(Entity<InvoiceLinePeriod>(model), "RentAccountLineId").GetFilter().Should().Be("rent_account_line_id IS NOT NULL");

        var item = Index(Entity<InvoiceSeriesRunItem>(model), "RunId", "OrderId");
        item.IsUnique.Should().BeTrue();
        item.GetFilter().Should().Be("is_deleted = false");

        var openRun = Entity<InvoiceSeriesRun>(model).GetIndexes().Single(index => index.Name == "ux_invoice_series_runs_open");
        openRun.IsUnique.Should().BeTrue();
        openRun.GetFilter().Should().Be("state = 0 AND is_deleted = false");
    }

    [Fact]
    public void Jede_Tabelle_mit_altem_Schluessel_hat_einen_eindeutigen_Index_je_Mandant()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var withLegacyId = model.GetEntityTypes().Where(entity => entity.FindProperty("LegacyId") is not null).ToList();

        withLegacyId.Select(entity => entity.ClrType).Should().BeEquivalentTo(
            [typeof(InvoiceDocument), typeof(InvoiceLine), typeof(InvoiceLinePeriod), typeof(InvoiceSeriesRun)]);
        foreach (var entity in withLegacyId)
        {
            var index = Index(entity, "TenantId", "LegacyId");
            index.IsUnique.Should().BeTrue(entity.ClrType.Name);
            index.GetFilter().Should().Be("legacy_id IS NOT NULL", entity.ClrType.Name);
        }
    }

    [Fact]
    public void Alle_Namen_sind_snake_case_und_passen_in_die_63_Zeichen_von_PostgreSQL()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var names = new List<string>();
        foreach (var entity in model.GetEntityTypes())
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
        names.Should().Contain(["discount2_percent", "discount1_amount_foreign", "ledger_export_state", "is_legacy", "legacy_id"]);
        model.GetEntityTypes().SelectMany(entity => entity.GetIndexes()).Select(index => index.GetDatabaseName())
            .Should().OnlyHaveUniqueItems("zwei Indizes mit demselben Namen überschrieben einander");
    }

    [Fact]
    public void Betraege_Saetze_und_Perioden_haben_die_Stellen_des_Entwurfs()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var decimals = model.GetEntityTypes()
            .SelectMany(entity => entity.GetProperties())
            .Where(property => (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(decimal))
            .ToList();

        decimals.Should().OnlyContain(property => property.GetPrecision() != null && property.GetScale() != null);

        (int, int) Digits<T>(string name) => (Entity<T>(model).FindProperty(name)!.GetPrecision() ?? -1, Entity<T>(model).FindProperty(name)!.GetScale() ?? -1);
        Digits<InvoiceDocument>(nameof(InvoiceDocument.GrossAmount)).Should().Be((18, 2));
        Digits<InvoiceDocument>(nameof(InvoiceDocument.ExchangeRate)).Should().Be((18, 6));
        Digits<InvoiceDocument>(nameof(InvoiceDocument.DiscountPercent)).Should().Be((5, 2));
        Digits<InvoiceDocument>(nameof(InvoiceDocument.RoundingDifference)).Should().Be((5, 2));
        Digits<InvoiceLine>(nameof(InvoiceLine.Quantity)).Should().Be((18, 2));
        Digits<InvoiceLine>(nameof(InvoiceLine.VatRatePercent)).Should().Be((5, 2));
        Digits<InvoiceLine>(nameof(InvoiceLine.Discount4AmountForeign)).Should().Be((18, 2));
        Digits<InvoiceLinePeriod>(nameof(InvoiceLinePeriod.Period)).Should().Be((10, 2), "F-23: halbe Perioden gehen nicht mehr verloren");
        Digits<InvoiceLinePeriod>(nameof(InvoiceLinePeriod.Quantity)).Should().Be((10, 2));
    }

    [Fact]
    public void Jede_Zeile_traegt_Mandant_Loeschkennzeichen_und_die_Versionsmarke_xmin()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        var rows = model.GetEntityTypes().Where(entity => entity.ClrType != typeof(InvoiceNumberCounter)).ToList();

        rows.Should().HaveCount(9);
        foreach (var entity in rows)
        {
            entity.GetQueryFilter().Should().NotBeNull(entity.ClrType.Name);
            entity.FindProperty("TenantId").Should().NotBeNull(entity.ClrType.Name);
            entity.FindProperty("IsDeleted").Should().NotBeNull(entity.ClrType.Name);
            var version = entity.FindProperty("Version")!;
            version.IsConcurrencyToken.Should().BeTrue(entity.ClrType.Name);
            version.GetColumnName().Should().Be("xmin", entity.ClrType.Name);
        }

        var counter = Entity<InvoiceNumberCounter>(model);
        counter.FindPrimaryKey()!.Properties.Select(p => p.Name).Should().Equal("TenantId", "Key");
        counter.FindProperty("LastNumber")!.ClrType.Should().Be(typeof(long));
    }

    [Fact]
    public void Unterzeilen_gehoeren_zum_Aggregat_und_werden_gezielt_geladen()
    {
        using var context = CreateContext();
        var model = DesignModel(context);
        var invoices = Entity<InvoiceDocument>(model);

        INavigation Navigation(IEntityType entity, string name) => entity.FindNavigation(name)!;

        foreach (var name in new[] { "Lines", "VatTotals", "AdvanceDeductions", "Journal" })
        {
            var navigation = Navigation(invoices, name);
            navigation.GetPropertyAccessMode().Should().Be(PropertyAccessMode.Field, name);
            navigation.IsEagerLoaded.Should().BeFalse(name);
            navigation.ForeignKey.DeleteBehavior.Should().Be(DeleteBehavior.Cascade, name);
            navigation.ForeignKey.Properties.Select(p => p.Name).Should().Equal(["InvoiceId"], name);
        }

        Navigation(invoices, "LedgerExport").IsEagerLoaded.Should().BeTrue("der Übergabesatz gehört zum Kopf");
        Navigation(Entity<InvoiceLine>(model), "Periods").IsEagerLoaded.Should().BeTrue("Perioden werden mit ihrer Zeile geladen");
        Navigation(Entity<InvoiceSeriesRun>(model), "Items").IsEagerLoaded.Should().BeTrue();

        // Verweise in andere Module tragen keinen Fremdschlüssel; innerhalb des Schemas nur die Akontorechnung und die Periode.
        invoices.GetForeignKeys().Should().BeEmpty();
        Entity<InvoiceAdvanceDeduction>(model).GetForeignKeys().Select(key => key.Properties.Single().Name)
            .Should().BeEquivalentTo(["InvoiceId", "AdvanceInvoiceId"]);
        Entity<InvoiceSeriesRunItem>(model).GetForeignKeys().Select(key => key.Properties.Single().Name).Should().Equal("RunId");
    }

    [Fact]
    public void Momentaufnahmen_liegen_als_jsonb_und_kommen_unveraendert_zurueck()
    {
        using var context = CreateContext();
        var invoices = Entity<InvoiceDocument>(DesignModel(context));
        var debtor = invoices.FindProperty(nameof(InvoiceDocument.DebtorSnapshot))!;
        var payment = invoices.FindProperty(nameof(InvoiceDocument.PaymentSnapshot))!;

        debtor.GetColumnType().Should().Be("jsonb");
        payment.GetColumnType().Should().Be("jsonb");
        debtor.IsNullable.Should().BeTrue();

        var converter = debtor.GetValueConverter()!;
        var json = converter.ConvertToProvider(InvoiceTestData.Debtor());
        var back = converter.ConvertFromProvider(json);

        json.Should().BeOfType<string>().Which.Should().Contain("\"CustomerNumber\":20000001");
        back.Should().BeEquivalentTo(InvoiceTestData.Debtor());

        var comparer = debtor.GetValueComparer()!;
        comparer.Equals(InvoiceTestData.Debtor(), InvoiceTestData.Debtor()).Should().BeTrue("verglichen wird der Inhalt, nicht der Verweis der Liste");
        comparer.Equals(InvoiceTestData.Debtor(), InvoiceTestData.Debtor() with { City = "Thun" }).Should().BeFalse();
        payment.GetValueConverter()!.ConvertFromProvider(payment.GetValueConverter()!.ConvertToProvider(InvoiceTestData.Payment()))
            .Should().BeEquivalentTo(InvoiceTestData.Payment());
    }
}
#endif
