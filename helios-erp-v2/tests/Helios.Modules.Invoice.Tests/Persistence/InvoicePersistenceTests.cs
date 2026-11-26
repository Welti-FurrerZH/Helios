#if HELIOS_INVOICE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence.Series;
using Helios.Modules.Invoice.Tests.Domain;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Persistence;

/// <summary>
/// Nummernvergabe, Löschschutz und Registrierung ohne Datenbank (Entwurf 4.10, 4.12, 8.3). Das
/// Verhalten der Sperre unter gleichzeitigen Aufrufen und die Rücknahme der Transaktion prüft erst
/// ein Lauf gegen PostgreSQL bei der Zusammenführung.
/// </summary>
public sealed class InvoicePersistenceTests
{
    private static readonly Guid Tenant = Guid.Parse("7e000000-0000-0000-0000-000000000001");

    private static (ICurrentUser User, IDateTimeProvider Clock, ITenantContext TenantContext) Environment()
    {
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("tester");
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(InvoiceTestData.Now);
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(Tenant));
        return (user, clock, tenantContext);
    }

    [Fact]
    public async Task Ohne_Mandant_wird_keine_Rechnungsnummer_vergeben()
    {
        await using var context = InvoiceModelTests.CreateContext();
        var allocator = new InvoiceNumberAllocator(context);

        var act = () => allocator.NextAsync();

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("Mandant");
    }

    [Fact]
    public async Task F18_R60_Ausserhalb_der_Transaktion_des_Abschliessens_wird_keine_Nummer_gezogen()
    {
        await using var context = InvoiceModelTests.CreateContext(Tenant);
        var allocator = new InvoiceNumberAllocator(context);

        var act = () => allocator.NextAsync();

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("Transaktion des Abschliessens");
    }

    [Fact]
    public void R60_Die_Anweisung_sperrt_den_Zaehler_und_nimmt_nie_MAX_plus_1_allein()
    {
        var sql = InvoiceNumberAllocator.Sql;

        sql.Should().StartWith("INSERT INTO invoice.invoice_number_counters AS c (tenant_id, \"key\", last_number)");
        sql.Should().Contain("SELECT MAX(i.number) FROM invoice.invoices i WHERE i.tenant_id = {0}", "die höchste vergebene Nummer, auch übernommener und gelöschter Rechnungen");
        sql.Should().NotContain("is_deleted").And.NotContain("is_legacy");
        sql.Should().Contain("ON CONFLICT (tenant_id, \"key\") DO UPDATE");
        sql.Should().Contain("GREATEST(c.last_number + 1, EXCLUDED.last_number)", "der Zähler + 1 geht vor, wenn er höher ist");
        sql.Should().EndWith("RETURNING c.last_number AS \"Value\"");
        InvoiceNumberCounter.InvoiceNumberKey.Should().Be("INVOICE_NO");
    }

    [Fact]
    public async Task F10_Das_Repository_loescht_nur_Entwuerfe_und_nur_logisch()
    {
        await using var context = InvoiceModelTests.CreateContext(Tenant);
        var (user, clock, _) = Environment();
        var repository = new InvoiceRepository(context, user, clock);
        var draft = InvoiceTestData.Draft(InvoiceTestData.Line());
        var final = InvoiceTestData.FinalizeDraft(InvoiceTestData.Draft(InvoiceTestData.Line()));

        repository.Remove(draft);
        var act = () => repository.Remove(final);

        draft.IsDeleted.Should().BeTrue();
        draft.DeletedBy.Should().Be("tester");
        draft.DeletedAt.Should().Be(InvoiceTestData.Now);
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(InvoiceRules.NotDeletable);
        final.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task F10_Auch_das_Entfernen_ueber_den_Kontext_loescht_keine_definitive_Rechnung()
    {
        var (user, clock, tenantContext) = Environment();
        await using var context = InvoiceModelTests.CreateContext(Tenant, new AuditingInterceptor(user, clock, tenantContext));
        var final = InvoiceTestData.FinalizeDraft(InvoiceTestData.Draft(InvoiceTestData.Line()));
        final.SetTenant(Tenant);
        context.Attach(final);
        context.Remove(final);

        // Der Löschstempel läuft vor jeder Anweisung an die Datenbank: Es wird keine Verbindung geöffnet.
        var act = () => context.SaveChangesAsync();

        (await act.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be(InvoiceRules.NotDeletable);
        final.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Der_Kern_traegt_Repositories_Lesesicht_Nummernvergabe_und_Klammer_ein()
    {
        var services = new ServiceCollection().AddInvoiceCore();

        var expected = new[]
        {
            (typeof(IInvoiceRepository), typeof(InvoiceRepository)),
            (typeof(IInvoiceReadStore), typeof(InvoiceReadStore)),
            (typeof(IInvoiceNumberAllocator), typeof(InvoiceNumberAllocator)),
            (typeof(IInvoiceFinalizeTransaction), typeof(InvoiceFinalizeTransaction)),
            (typeof(IInvoiceSeriesRunRepository), typeof(InvoiceSeriesRunRepository)),
        };

        foreach (var (service, implementation) in expected)
        {
            services.Should().ContainSingle(
                descriptor => descriptor.ServiceType == service
                    && descriptor.ImplementationType == implementation
                    && descriptor.Lifetime == ServiceLifetime.Scoped,
                service.Name);
        }

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<InvoiceSettings>().Should().BeSameAs(InvoiceSettings.Default);
        provider.GetRequiredService<InvoiceMailSettings>().Should().Be(InvoiceMailSettings.Default);
    }

    [Fact]
    public void Einstellungen_des_Hosts_bleiben_bestehen()
    {
        var fromHost = new InvoiceSettings { SalesBillableFromStatus = 15, RentBillableFromStatus = 15, SalesUseDeliveredQuantity = false };

        using var provider = new ServiceCollection().AddSingleton(fromHost).AddInvoiceCore().BuildServiceProvider();

        provider.GetRequiredService<InvoiceSettings>().Should().BeSameAs(fromHost);
    }
}

/// <summary>
/// Die Abfragen der Lesesicht und der Repositories lassen sich nach SQL übersetzen und tragen die
/// Filter für Mandant und Löschkennzeichen. Es wird nur das SQL erzeugt, keine Verbindung geöffnet.
/// </summary>
public sealed class InvoiceQueryTranslationTests
{
    private static readonly Guid Tenant = Guid.Parse("7e000000-0000-0000-0000-000000000002");

    [Fact]
    public void Suche_filtert_ordnet_und_blaettert_auf_dem_Server()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);
        var store = new InvoiceReadStore(context);
        var filter = new InvoiceSearchFilter
        {
            DepartmentId = Guid.NewGuid(),
            NumberFrom = 1000,
            InvoiceDateFrom = new DateOnly(2026, 1, 1),
            InvoiceDateTo = new DateOnly(2026, 12, 31),
            Status = InvoiceStatus.Final,
            Kind = InvoiceKind.Invoice,
            AmountFrom = 10m,
            CustomerIds = [Guid.NewGuid(), Guid.NewGuid()],
            DossierIds = [Guid.NewGuid()],
            IsSeries = false,
            Text = "125",
        };

        var sql = store.SearchQuery(filter, 50, 25).ToQueryString();

        sql.Should().Contain("FROM invoice.invoices AS i");
        sql.Should().Contain("i.is_deleted").And.Contain("i.tenant_id =");
        sql.Should().Contain("i.number >= 1250").And.Contain("i.number <= 1259", "die Schnellsuche deutet Ziffern als Anfang der Nummer");
        sql.Should().Contain("ORDER BY").And.Contain("LIMIT").And.Contain("OFFSET");
        sql.Should().NotContain("invoice_lines", "die Liste liest nur die Kopftabelle");
    }

    [Fact]
    public void Schnellsuche_deutet_Ziffern_als_Anfang_der_Rechnungsnummer()
    {
        InvoiceReadStore.NumberPrefixRanges("125").Take(3).Should().Equal((125L, 125L), (1250L, 1259L), (12500L, 12599L));
        InvoiceReadStore.NumberPrefixRanges(" 0125 ").First().Should().Be((125L, 125L));
        InvoiceReadStore.NumberPrefixRanges("125").Should().HaveCount(10);
        InvoiceReadStore.NumberPrefixRanges("999999999999").Should().Equal((999999999999L, 999999999999L));
        InvoiceReadStore.NumberPrefixRanges("12a").Should().BeEmpty();
        InvoiceReadStore.NumberPrefixRanges("0").Should().BeEmpty();
        InvoiceReadStore.NumberPrefixRanges("1234567890123").Should().BeEmpty();
        InvoiceReadStore.NumberPrefixRanges(null).Should().BeEmpty();
    }

    [Fact]
    public void Die_uebrigen_Abfragen_der_Lesesicht_sind_uebersetzbar_und_gefiltert()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);
        var store = new InvoiceReadStore(context);
        var except = InvoiceDocumentId.New();

        var queries = new Dictionary<string, string>
        {
            ["Auftrag"] = InvoiceReadStore.Summaries(store.ByOrder(Guid.NewGuid())).ToQueryString(),
            ["Ids"] = InvoiceReadStore.Summaries(store.ByIds([Guid.NewGuid(), Guid.NewGuid()])).ToQueryString(),
            ["Dossier"] = store.DossierFactsQuery(Guid.NewGuid()).ToQueryString(),
            ["Nummern"] = store.DossierIdsByNumberQuery(100, 200, 50).ToQueryString(),
            ["Akonto"] = store.AdvanceInvoicesQuery(Guid.NewGuid(), Guid.NewGuid(), except).ToQueryString(),
            ["Abzüge"] = store.AdvanceDeductedQuery([InvoiceDocumentId.New(), InvoiceDocumentId.New()], except).ToQueryString(),
            ["MwSt"] = store.LinesWithVatCode(Guid.NewGuid()).ToQueryString(),
            ["Übergabe"] = store.LedgerExportsQuery(LedgerExportState.Pending, 0, 20).ToQueryString(),
        };

        foreach (var (name, sql) in queries)
        {
            sql.Should().Contain("is_deleted", name).And.Contain("tenant_id", name);
        }

        queries["Auftrag"].Should().Contain("invoice.invoice_lines").And.Contain("order_id");
        queries["Dossier"].Should().Contain("count(").And.Contain("max(");
        queries["Akonto"].Should().Contain("is_advance").And.Contain("i.status >= 40");
        queries["Abzüge"].Should().Contain("invoice.invoice_advance_deductions").And.Contain("sum(").And.Contain("GROUP BY");
        queries["Übergabe"].Should().Contain("invoice.invoice_ledger_exports").And.Contain("queued_at");
    }

    [Fact]
    public void Die_Abfragen_der_Repositories_sind_uebersetzbar()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);
        var id = InvoiceDocumentId.New();

        var withLines = InvoiceRepository.WithLines(context.Set<InvoiceDocument>()).Where(invoice => invoice.Id == id).ToQueryString();
        var head = context.Set<InvoiceDocument>().Where(invoice => invoice.Id == id).ToQueryString();
        var openRun = context.Set<InvoiceSeriesRun>()
            .Where(run => run.DossierId == Guid.Empty && run.State == InvoiceSeriesRunState.Open)
            .ToQueryString();

        withLines.Should().Contain("invoice.invoices").And.Contain("invoice.invoice_ledger_exports");
        withLines.Should().NotContain("invoice.invoice_journal", "das Journal wird nie mit der Rechnung geladen");
        head.Should().Contain("invoice.invoice_ledger_exports", "der Übergabesatz wird mit dem Kopf geladen")
            .And.NotContain("invoice.invoice_lines", "Zeilen nur auf Verlangen");
        openRun.Should().Contain("invoice.invoice_series_run_items", "die Zeilen des Laufs werden immer mitgeladen");
    }

    [Fact]
    public void Die_Uebernahme_findet_auch_geloeschte_Rechnungen_aber_nie_entfernte_Unterzeilen()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);
        var repository = new InvoiceRepository(context, Substitute.For<ICurrentUser>(), Substitute.For<IDateTimeProvider>());

        // Als eine Anweisung, damit alle Bedingungen im SQL stehen (geladen wird in getrennten Abfragen).
        var sql = repository.LegacyQuery(Tenant, 4711).AsSingleQuery().ToQueryString();

        sql.Should().Contain("legacy_id").And.Contain("tenant_id");
        foreach (var table in new[] { "invoice_lines", "invoice_line_periods", "invoice_vat_totals", "invoice_advance_deductions", "invoice_ledger_exports" })
        {
            sql.Should().Contain("invoice." + table, table);
        }

        sql.Should().NotContain("invoice.invoice_journal");
        System.Text.RegularExpressions.Regex.Matches(sql, @"NOT \(\w+\.is_deleted\)").Count
            .Should().Be(4, "nur Zeilen, Perioden, MwSt.-Summen und Abzüge sind auf nicht gelöscht beschränkt – die Rechnung selbst nicht");
    }
}
#endif
