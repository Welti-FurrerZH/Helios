#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Uebernahme;

/// <summary>
/// uebernahme/B4: Ein Neuaufbau («invoices --rebuild», im Altsystem neu gespeichert, Verweis neu
/// zuordenbar) behält das Journal übernommener Rechnungen (Druck, «Gutschrift angelegt», «Aufträge
/// geschlossen»), und eine im Altsystem gelöschte Rechnung, auf die eine Gutschrift oder eine
/// Auftragsposition des neuen Systems verweist, wird nicht entfernt. Ohne Datenbank; alle Namen,
/// Nummern und Beträge sind frei erfunden.
/// </summary>
public sealed class InvoiceImportJournalTests : IDisposable
{
    private static readonly Guid _tenant = Id(1);
    private static readonly DateTimeOffset _printedAt = new(2026, 11, 24, 15, 30, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-inv-b4-" + Guid.NewGuid().ToString("N"));

    public InvoiceImportJournalTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task B4_Ein_Neuaufbau_legt_das_Journal_mit_denselben_Ids_wieder_an()
    {
        var first = await RunAsync(dryRun: true);
        var invoice = first.Invoices.Should().ContainSingle().Subject;
        var printed = invoice.AddJournal(InvoiceJournalKind.Printed, _printedAt, Id(17), "Gedruckt (Kopie).");
        var closed = invoice.AddJournal(InvoiceJournalKind.ClosedTasks, _printedAt.AddMinutes(5), Id(17), "Aufträge geschlossen.");

        var second = await RunAsync(existing: first.Invoices, options: InvoiceImportOptions.Default with { Rebuild = true }, journal: [printed, closed]);

        second.Report.Updated.Should().Be(1);
        second.Persisted.Should().ContainSingle().Which.Should().Equal(invoice.Id.Value);
        second.JournalAtPersist.Select(entry => entry.Id).Should().BeEquivalentTo(new[] { printed.Id, closed.Id }, "dieselben Einträge, nicht neu erzeugte");
        second.JournalAtPersist.Should().OnlyContain(entry => entry.InvoiceId == invoice.Id);
        second.JournalAtPersist.Single(entry => entry.Id == printed.Id).At.Should().Be(_printedAt);
        second.Report.Counts[InvoiceImportFlow.JournalKept].Should().Be(2);
    }

    [Fact]
    public async Task B4_Ohne_Neuaufbau_wird_kein_Journal_geladen()
    {
        var first = await RunAsync(dryRun: true);
        var loaded = 0;

        var second = await RunAsync(existing: first.Invoices, journal: [], onJournal: () => loaded++);

        second.Report.Unchanged.Should().Be(1);
        loaded.Should().Be(0);
        second.Report.Counts.Should().NotContainKey(InvoiceImportFlow.JournalKept);
    }

    [Theory]
    [InlineData("Gutschrift")]
    [InlineData("Auftragspositionen")]
    [InlineData("Ist-Zeilen")]
    public async Task B4_Eine_im_Altsystem_geloeschte_aber_im_neuen_System_verwendete_Rechnung_bleibt_bestehen(string usedBy)
    {
        var first = await RunAsync(dryRun: true);
        var invoice = first.Invoices.Single();
        var asked = new List<Guid>();

        var second = await RunAsync(
            existing: first.Invoices,
            invoiceDbStatus: "D",
            usage: ids =>
            {
                asked.AddRange(ids);
                return new Dictionary<Guid, string> { [invoice.Id.Value] = usedBy };
            });

        asked.Should().Equal(invoice.Id.Value);
        second.Report.MarkedDeleted.Should().Be(0);
        second.Report.NotUpdatedChanged.Should().Be(1);
        second.Persisted.SelectMany(ids => ids).Should().BeEmpty("die Gutschrift bzw. die Auftragspositionen verweisen auf sie");
        second.Report.Issues.Should().Contain($"1 × im Altsystem inzwischen gelöscht, im neuen System aber verwendet ({usedBy}); bleibt bestehen (intInvoiceID: 2).");
    }

    [Fact]
    public async Task B4_Eine_im_Altsystem_geloeschte_unverwendete_Rechnung_wird_weiter_entfernt()
    {
        var first = await RunAsync(dryRun: true);
        var invoice = first.Invoices.Single();

        var second = await RunAsync(existing: first.Invoices, invoiceDbStatus: "D", usage: _ => []);

        second.Report.MarkedDeleted.Should().Be(1);
        second.Persisted.SelectMany(ids => ids).Should().Equal(invoice.Id.Value);
    }

    [Fact]
    public void B4_Die_Abfragen_fuer_Journal_Gutschriften_und_Auftragspositionen_sind_uebersetzbar()
    {
        using var context = CreateContext();
        using var orderContext = CreateOrderContext();
        var ids = new[] { Id(2), Id(3) };

        var journal = InvoiceImportStore.JournalQuery(context, _tenant, ids).ToQueryString();
        var credits = InvoiceImportStore.CreditNoteSourcesQuery(context, _tenant, ids).ToQueryString();
        var positions = InvoiceImportStore.PositionReferencesQuery(orderContext, _tenant, ids).ToQueryString();

        journal.Should().Contain("invoice.invoice_journal").And.Contain("invoice_id").And.Contain("tenant_id");
        credits.Should().Contain("source_invoice_id").And.Contain("is_deleted").And.Contain("tenant_id");
        positions.Should().Contain("invoice_id").And.Contain("is_deleted").And.Contain("tenant_id");
    }

    [Fact]
    public void B4_Ist_Zeilen_mit_Bezug_halten_eine_im_Altsystem_geloeschte_Rechnung()
    {
        using var orderContext = CreateOrderContext();
        var ids = new[] { Id(2), Id(3) };

        var sql = InvoiceImportStore.ReportRowReferencesQuery(orderContext, _tenant, ids).ToQueryString();
        var reasons = InvoiceImportStore.UsageReasons([Id(2), null], [Id(2)], [Id(2), Id(3), Id(3)]);

        sql.Should().Contain("order_task_report_resources").And.Contain("invoice_id").And.Contain("is_deleted").And.Contain("tenant_id");
        reasons.Should().HaveCount(2);
        reasons[Id(2)].Should().Be("Gutschrift, Auftragspositionen und Ist-Zeilen");
        reasons[Id(3)].Should().Be("Ist-Zeilen", "die Ist-Zeilen zeigten sonst ins Leere und gälten wegen InvoiceId nicht mehr als offen");
        InvoiceImportStore.UsageReasons([Id(4)], [Id(4)], []).Should().ContainSingle().Which.Value.Should().Be("Gutschrift und Auftragspositionen");
    }

    private async Task<FlowRun> RunAsync(
        IReadOnlyList<InvoiceDocument>? existing = null,
        bool dryRun = false,
        InvoiceImportOptions? options = null,
        string invoiceDbStatus = "U",
        IReadOnlyList<InvoiceJournalEntry>? journal = null,
        Action? onJournal = null,
        Func<IReadOnlyCollection<Guid>, Dictionary<Guid, string>>? usage = null)
    {
        var invoicePath = Write(InvoiceImport.InvoiceFile, [InvoiceRow(2, invoiceDbStatus)]);
        var linePath = Write(InvoiceImport.LineFile, [LineRow(21, 2)]);
        var periodPath = Write(InvoiceImport.PeriodFile, []);

        using var context = CreateContext();
        var created = new List<InvoiceDocument>();
        context.ChangeTracker.Tracked += (_, args) =>
        {
            if (args.Entry.State == EntityState.Added && args.Entry.Entity is InvoiceDocument invoice)
            {
                created.Add(invoice);
            }
        };

        var known = existing ?? [];
        var persisted = new List<IReadOnlyCollection<Guid>>();
        var journalAtPersist = new List<InvoiceJournalEntry>();
        var report = new OrderImportReport { Command = InvoiceImport.Command, DryRun = dryRun, LegacyCompanyId = 1 };
        var flow = new InvoiceImportFlow
        {
            Run = new OrderImportRun(_tenant, dryRun, legacyCompanyId: 1, report),
            Context = context,
            Targets = Targets(),
            Options = options ?? InvoiceImportOptions.Default,
            Today = new DateOnly(2026, 11, 26),
            Known = known.ToDictionary(invoice => invoice.LegacyId!.Value, invoice => invoice.Id.Value),
            LoadExisting = (ids, _) => Task.FromResult(known.Where(invoice => ids.Contains(invoice.LegacyId!.Value)).ToList()),
            LoadPositions = (_, _) => Task.FromResult(new Dictionary<int, OrderReportPositionTarget>()),
            LoadAdvanceUse = (_, _) => Task.FromResult(new HashSet<Guid>()),
            LoadJournal = (ids, _) =>
            {
                onJournal?.Invoke();
                return Task.FromResult((journal ?? Array.Empty<InvoiceJournalEntry>()).Where(entry => ids.Contains(entry.InvoiceId.Value)).ToList());
            },
            LoadUsage = (ids, _) => Task.FromResult(usage?.Invoke(ids) ?? new Dictionary<Guid, string>()),
            Persist = (removeIds, _) =>
            {
                persisted.Add([.. removeIds]);
                journalAtPersist.AddRange(context.ChangeTracker.Entries<InvoiceJournalEntry>()
                    .Where(entry => entry.State == EntityState.Added)
                    .Select(entry => entry.Entity));
                return Task.CompletedTask;
            },
        };

        await flow.RunAsync(invoicePath, linePath, periodPath, CancellationToken.None);

        context.ChangeTracker.Entries().Should().BeEmpty("nach jedem Block ist der Kontext leer");
        return new FlowRun(report, created, persisted, journalAtPersist);
    }

    private static InvoiceImportTargets Targets() => new()
    {
        Dossiers = new Dictionary<int, Guid> { [500] = Id(500) },
        Users = new Dictionary<int, Guid> { [12] = Id(12) },
        Customers = new Dictionary<int, InvoiceCustomerTarget> { [300] = new(Id(300), 20_000_001, null) },
        Currencies = new Dictionary<int, Guid> { [1] = Id(1001) },
        VatCodes = new Dictionary<int, InvoiceVatTarget>
        {
            [40] = new InvoiceVatTarget(Id(40), "V81", [new InvoiceVatRatePeriod(new DateOnly(2018, 1, 1), new DateOnly(2099, 12, 31), 7.7m)]),
        },
        Banks = new Dictionary<int, Guid> { [7] = Id(7) },
        Departments = new Dictionary<int, Guid> { [15] = Id(15) },
        Branches = new Dictionary<int, Guid> { [3] = Id(3) },
        Items = new Dictionary<int, InvoiceItemTarget>
        {
            [50] = new(Id(50), "A-50", "Umzugskarton", string.Empty, string.Empty, string.Empty, 1, PriceLineKind.Sales, false, true, false),
        },
    };

    private static Guid Id(int number) => new(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-7000-8000-{number:D12}"));

    private static InvoiceDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<InvoiceDbContext>().UseNpgsql("Host=localhost;Database=helios_model_only").Options;
        return new InvoiceDbContext(options, Tenant());
    }

    private static OrderDbContext CreateOrderContext()
    {
        var options = new DbContextOptionsBuilder<OrderDbContext>().UseNpgsql("Host=localhost;Database=helios_model_only").Options;
        return new OrderDbContext(options, Tenant());
    }

    private static ITenantContext Tenant()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(_tenant));
        return tenantContext;
    }

    private string Write(string fileName, List<Dictionary<string, object?>> rows)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllText(path, JsonSerializer.Serialize(rows));
        return path;
    }

    private sealed record FlowRun(
        OrderImportReport Report,
        List<InvoiceDocument> Invoices,
        List<IReadOnlyCollection<Guid>> Persisted,
        List<InvoiceJournalEntry> JournalAtPersist);

    // ----- Exporte, wie das Export-Script sie schreibt (Dezimalzahlen und Daten als Text) -----

    private static Dictionary<string, object?> InvoiceRow(int id, string dbStatus) => new()
    {
        ["intInvoiceID"] = id,
        ["intInvoiceNo"] = 1_200_000 + id,
        ["intProjectID"] = 500,
        ["intTargetProjectID"] = 0,
        ["intTargetCompDepID"] = 0,
        ["intTargetCompDepBraID"] = 0,
        ["dtmInvoiceDate"] = "2021-03-10 00:00:00",
        ["dtmValueDate"] = "1900-01-01 00:00:00",
        ["dtmPeriodEndDate"] = "2021-03-31 00:00:00",
        ["intInvoiceUserID"] = 12,
        ["intCustomerID"] = 300,
        ["intSesamID"] = 20_000_001,
        ["intConditionID"] = 3,
        ["intCurrencyID"] = 1,
        ["intInvoiceAddrID"] = 0,
        ["intInvoiceAddrDID"] = 0,
        ["strAddressText"] = null,
        ["decDiscount"] = "0.00",
        ["decDiscount2"] = "0.00",
        ["decDiscount3"] = "0.00",
        ["decDiscount4"] = "0.00",
        ["strHeader"] = null,
        ["strFooter"] = null,
        ["decNetAmount"] = "37.05",
        ["decDisAmount"] = "0.00",
        ["decVATAmount"] = "2.85",
        ["decGrossAmount"] = "39.90",
        ["decAkonto"] = "0.00",
        ["decRoundingDifference"] = "0.00",
        ["decNetAmountFC"] = "37.05",
        ["decDisAmountFC"] = "0.00",
        ["decVATAmountFC"] = "2.85",
        ["decGrossAmountFC"] = "39.90",
        ["decAkontoFC"] = "0.00",
        ["intPaymentType"] = 1,
        ["IsReadyForTransfer"] = 1,
        ["IsSesamTransferDateFilled"] = 0,
        ["IsPrintedDateFilled"] = 0,
        ["intStatus"] = 45,
        ["IsISR"] = 0,
        ["strISRNumber"] = null,
        ["IsCashInvoice"] = 0,
        ["intVATID"] = 40,
        ["intBankID"] = 7,
        ["intConversionRate"] = "1.0000",
        ["IsExport"] = 0,
        ["intAlternateCompanyID"] = 0,
        ["IsInvoiceSeries"] = 0,
        ["intCompDepID"] = 15,
        ["intCompDepBraID"] = 3,
        ["intCompanyID"] = 1,
        ["dbStatus"] = dbStatus,
        ["intCreatedBy"] = 12,
        ["strCreatedByName"] = "mstuder",
        ["dtmCreatedDate"] = "2021-03-10 09:00:00",
        ["intUpdatedBy"] = 17,
        ["strUpdatedByName"] = "dkeller",
        ["dtmUpdatedDate"] = "2021-03-11 10:00:00",
    };

    private static Dictionary<string, object?> LineRow(int id, int invoice) => new()
    {
        ["intInvoiceDID"] = id,
        ["intInvoiceID"] = invoice,
        ["IsInvoiceMissing"] = 0,
        ["IsInvoiceDeleted"] = 0,
        ["dtmHeadInvoiceDate"] = "2021-03-10 00:00:00",
        ["dtmHeadCreatedDate"] = "2021-03-10 09:00:00",
        ["intOrderID"] = 0,
        ["intOrderDID"] = 0,
        ["intPostOrderTaskID"] = 0,
        ["intPostTaskOrderTaskID"] = null,
        ["dtmPostTaskDateFrom"] = null,
        ["intDocumentNo"] = 0,
        ["intItemID"] = 50,
        ["strAccountNo"] = "3400",
        ["decHRPeriod"] = "0.00",
        ["strDummyItemDesc"] = null,
        ["strTextBlock"] = null,
        ["decQty"] = "3.00",
        ["decPrice"] = "12.35",
        ["decPriceFC"] = "12.35",
        ["decDiscount"] = "0.00",
        ["intVATID"] = 40,
        ["decTax"] = "7.70",
        ["decRate"] = "1.0000",
        ["decItemNetAmount"] = "37.05",
        ["decItemDiscAmount"] = "0.00",
        ["decItemDiscAmount2"] = "0.00",
        ["decItemDiscAmount3"] = "0.00",
        ["decItemDiscAmount4"] = "0.00",
        ["decItemVATAmount"] = "2.85",
        ["deItemGrossAmount"] = "39.90",
        ["decItemNetAmountFC"] = "37.05",
        ["decItemDiscAmountFC"] = "0.00",
        ["decItemDiscAmountFC2"] = "0.00",
        ["decItemDiscAmountFC3"] = "0.00",
        ["decItemDiscAmountFC4"] = "0.00",
        ["decItemVATAmountFC"] = "2.85",
        ["deItemGrossAmountFC"] = "39.90",
        ["dtmDateFrom"] = "1900-01-01 00:00:00",
        ["dtmDateTo"] = "1900-01-01 00:00:00",
        ["strReturnDeliveries"] = string.Empty,
        ["IsLastInvoice"] = 0,
        ["decKm"] = "0.00",
        ["intCompDepID"] = 15,
        ["intCompDepBraID"] = 3,
        ["intCompanyID"] = 1,
        ["dbStatus"] = "U",
        ["intCreatedBy"] = 12,
        ["strCreatedByName"] = "mstuder",
        ["dtmCreatedDate"] = "2021-03-10 09:05:00",
        ["intUpdatedBy"] = 17,
        ["strUpdatedByName"] = "dkeller",
        ["dtmUpdatedDate"] = "2021-03-11 10:00:00",
    };
}
#endif
