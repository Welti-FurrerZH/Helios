#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Invoice.Tests.Uebernahme;

/// <summary>
/// uebernahme/B1: «order-links» gibt Auftragspositionen frei, die an einem nicht übernommenen Entwurf
/// (vor dem Stichjahr, gescheitert), an einer gelöschten oder einer fehlenden Rechnung mit Status 35
/// hängen, wie das Löschen des Entwurfs im Original (<c>usp_INVO_DeleteInvoice.sql:110-118</c>);
/// «order-report-links» und «order-links» setzen die Rückmeldungen solcher Entwürfe von 35 auf 30
/// (<c>:121-130</c>). Alle Schlüssel sind frei erfunden.
/// </summary>
public sealed class OrderInvoiceLinksTests : IDisposable
{
    private const int Reserved = 35;
    private const int Reported = 30;
    private const int Invoiced = 45;

    private static readonly Guid _imported = Guid.Parse("0193b000-0000-7000-8000-000000000101");

    private static readonly Dictionary<int, Guid> _invoices = new() { [2001] = _imported, [2002] = Guid.NewGuid() };

    private static readonly Dictionary<int, LegacyInvoiceState> _states = new()
    {
        [1901] = new LegacyInvoiceState(IsDeleted: false, IsDraft: true), // Entwurf vor dem Stichjahr
        [1902] = new LegacyInvoiceState(IsDeleted: false, IsDraft: false), // definitive Rechnung vor dem Stichjahr
        [1903] = new LegacyInvoiceState(IsDeleted: true, IsDraft: false), // im Altsystem gelöscht
        [2001] = new LegacyInvoiceState(IsDeleted: false, IsDraft: true), // übernommener Entwurf
        [2002] = new LegacyInvoiceState(IsDeleted: false, IsDraft: false), // übernommene definitive Rechnung
        [2003] = new LegacyInvoiceState(IsDeleted: false, IsDraft: true), // Entwurf ab dem Stichjahr, Übernahme gescheitert
    };

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-inv-b1-" + Guid.NewGuid().ToString("N"));

    public OrderInvoiceLinksTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(1901, OrderInvoiceLinks.ReleasedDraft)]
    [InlineData(2003, OrderInvoiceLinks.ReleasedDraft)]
    [InlineData(1903, OrderInvoiceLinks.ReleasedDeleted)]
    [InlineData(1999, OrderInvoiceLinks.ReleasedMissing)]
    public void B1_Eine_Position_im_Status_35_eines_nicht_uebernommenen_Entwurfs_wird_auf_30_freigegeben(int legacyInvoiceId, string finding)
    {
        var decision = OrderInvoiceLinks.Decide(Reserved, legacyInvoiceId, _invoices, _states);

        decision.Action.Should().Be(OrderInvoiceLinkAction.Release);
        decision.Status.Should().Be(Reported, "wie beim Löschen des Entwurfs im Altsystem; ab 30 ist die Position wieder fakturierbar");
        decision.InvoiceId.Should().BeNull();
        decision.Finding.Should().Be(finding);
    }

    [Fact]
    public void B1_Positionen_definitiver_Rechnungen_vor_dem_Stichjahr_bleiben_wie_sie_sind()
    {
        var invoiced = OrderInvoiceLinks.Decide(Invoiced, 1902, _invoices, _states);
        var inconsistent = OrderInvoiceLinks.Decide(Reserved, 1902, _invoices, _states);

        invoiced.Action.Should().Be(OrderInvoiceLinkAction.Keep);
        invoiced.Status.Should().Be(Invoiced);
        invoiced.Finding.Should().Be(OrderInvoiceLinks.NotImported, "nicht mehr «ein späterer Lauf trägt sie nach»: die Rechnung bleibt im Altsystem");
        inconsistent.Action.Should().Be(OrderInvoiceLinkAction.Keep, "eine definitive Rechnung gibt ihre Positionen nie frei");
        inconsistent.Status.Should().Be(Reserved);
    }

    [Fact]
    public void B1_Eine_bereits_fakturierte_Position_einer_geloeschten_Rechnung_bleibt()
    {
        var decision = OrderInvoiceLinks.Decide(Invoiced, 1903, _invoices, _states);

        decision.Action.Should().Be(OrderInvoiceLinkAction.Keep);
        decision.Finding.Should().Be(OrderInvoiceLinks.Deleted);
    }

    [Fact]
    public void B1_Eine_uebernommene_Rechnung_erhaelt_den_Bezug_und_ein_frueher_freigegebener_Entwurf_besetzt_wieder_mit_35()
    {
        var reserved = OrderInvoiceLinks.Decide(Reserved, 2001, _invoices, _states);
        var releasedBefore = OrderInvoiceLinks.Decide(Reported, 2001, _invoices, _states);
        var final = OrderInvoiceLinks.Decide(Invoiced, 2002, _invoices, _states);

        reserved.Should().Be(new OrderInvoiceLinkDecision(OrderInvoiceLinkAction.Link, _imported, Reserved, null));
        releasedBefore.Should().Be(new OrderInvoiceLinkDecision(OrderInvoiceLinkAction.Link, _imported, Reserved, null));
        final.Action.Should().Be(OrderInvoiceLinkAction.Link);
        final.Status.Should().Be(Invoiced);
    }

    [Fact]
    public void B1_Ohne_Export_der_Rechnungen_wird_nichts_freigegeben()
    {
        var decision = OrderInvoiceLinks.Decide(Reserved, 1901, _invoices, states: null);

        decision.Action.Should().Be(OrderInvoiceLinkAction.Keep);
        decision.Status.Should().Be(Reserved);
        decision.Finding.Should().Be(OrderInvoiceLinks.Unknown);
    }

    [Fact]
    public async Task B1_Der_Stand_der_Rechnungen_kommt_aus_tblInvoice_json()
    {
        var rows = new List<Dictionary<string, object?>>
        {
            Row(1901, number: 0, status: 35),
            Row(1902, number: 1_100_002, status: 45),
            Row(1903, number: 1_100_003, status: 45, dbStatus: "D"),
            Row(1904, number: 0, status: null), // Status unbekannt, ohne Nummer: Entwurf wie im Befehl «invoices»
            Row(1905, number: 1_100_005, status: 40, company: 2),
        };
        await File.WriteAllTextAsync(Path.Combine(_directory, InvoiceImport.InvoiceFile), JsonSerializer.Serialize(rows));
        var report = new OrderImportReport { Command = OrderLinkImport.Command };

        var states = await OrderInvoiceLinks.ReadStatesAsync(_directory, report, CancellationToken.None);

        states.Should().NotBeNull();
        states![1901].Should().Be(new LegacyInvoiceState(false, true));
        states[1902].Should().Be(new LegacyInvoiceState(false, false));
        states[1903].Should().Be(new LegacyInvoiceState(true, false));
        states[1904].IsDraft.Should().BeTrue();
        states[1905].IsDraft.Should().BeFalse("der Stand aller Firmen zählt; übernommen sind nur die eigenen");
        report.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task B1_Fehlt_tblInvoice_json_nennt_der_Bericht_es()
    {
        var report = new OrderImportReport { Command = OrderLinkImport.Command };

        var states = await OrderInvoiceLinks.ReadStatesAsync(_directory, report, CancellationToken.None);

        states.Should().BeNull();
        report.Issues.Should().ContainSingle().Which.Should().Contain(InvoiceImport.InvoiceFile);
    }

    [Theory]
    [InlineData(1901, true)] // Entwurf vor dem Stichjahr
    [InlineData(2003, true)] // Entwurf, Übernahme gescheitert
    [InlineData(1903, true)] // im Altsystem gelöscht
    [InlineData(1999, true)] // fehlt im Export
    [InlineData(1902, false)] // definitive Rechnung vor dem Stichjahr
    [InlineData(2001, false)] // übernommen
    [InlineData(0, false)]
    public void B1_Nur_was_an_einem_nicht_uebernommenen_Entwurf_haengt_wird_frei(int legacyInvoiceId, bool expected)
    {
        OrderInvoiceLinks.IsUnimportedDraft(legacyInvoiceId, _invoices, _states).Should().Be(expected);
        OrderInvoiceLinks.IsUnimportedDraft(legacyInvoiceId, _invoices, states: null).Should().BeFalse("ohne Export der Rechnungen wird nichts freigegeben");
    }

    [Fact]
    public void B1_Eine_Rueckmeldung_im_Status_35_ohne_Ist_Zeile_an_einer_Rechnung_faellt_auf_30()
    {
        var open = Report(Reserved, null, null);
        var linked = Report(Reserved, null, _imported);
        var final = Report(Invoiced, (Guid?)null);
        var empty = Report(Reserved);

        OrderInvoiceLinks.CanReleaseReport(open).Should().BeTrue("ihr Status stammt vom nicht übernommenen Entwurf; sonst blieben die 16 Stunden gesperrt und verborgen");
        OrderInvoiceLinks.CanReleaseReport(linked).Should().BeFalse("eine Ist-Zeile hängt an einer übernommenen Rechnung, die sie im Nachbau freigibt");
        OrderInvoiceLinks.CanReleaseReport(final).Should().BeFalse("verrechnet im Altsystem: bleibt");
        OrderInvoiceLinks.CanReleaseReport(empty).Should().BeTrue();

        open.ResetToReported();
        open.Status.Should().Be(Reported);
        open.IsLocked.Should().BeFalse();
    }

    [Fact]
    public void B1_Order_links_gibt_nur_Rueckmeldungen_ohne_Ist_Zeilen_frei_und_nur_ohne_besetzten_Entwurf()
    {
        var empty = Report(Reserved);
        var withRows = Report(Reserved, (Guid?)null);
        var held = Report(Reserved);

        OrderInvoiceLinks.CanReleaseReportWithoutRows(empty, new HashSet<OrderTaskId>()).Should().BeTrue();
        OrderInvoiceLinks.CanReleaseReportWithoutRows(withRows, new HashSet<OrderTaskId>()).Should().BeFalse("das entscheidet «order-report-links» nach dem Bezug der Ist-Zeilen");
        OrderInvoiceLinks.CanReleaseReportWithoutRows(held, new HashSet<OrderTaskId> { held.TaskId }).Should().BeFalse("die Etappe hat eine Position an einem übernommenen Entwurf");
    }

    [Fact]
    public void B1_Der_Bericht_nennt_die_Zeilen_je_Rechnung_und_keine_falsche_Folge()
    {
        OrderInvoiceLinks.PerInvoice(OrderInvoiceLinks.ReleasedDraft, 1901).Should().Be(OrderInvoiceLinks.ReleasedDraft + " (Rechnung intInvoiceID 1901)");
        OrderInvoiceLinks.Consequence(1902, _states).Should().Be(OrderInvoiceLinks.NotImported);
        OrderInvoiceLinks.Consequence(1903, _states).Should().Be(OrderInvoiceLinks.Deleted);
        OrderInvoiceLinks.Consequence(1999, _states).Should().Be(OrderInvoiceLinks.Missing);
        OrderInvoiceLinks.Consequence(1901, states: null).Should().Be(OrderInvoiceLinks.Unknown);
        new[] { OrderInvoiceLinks.NotImported, OrderInvoiceLinks.Deleted, OrderInvoiceLinks.Missing, OrderInvoiceLinks.ReportReleased }
            .Should().NotContain(text => text.Contains("ein späterer Lauf", StringComparison.Ordinal));
    }

    /// <summary>Übernommene Rückmeldung mit je einer Ist-Zeile (8 Std.) je genanntem Rechnungsbezug.</summary>
    private static OrderTaskReport Report(int status, params Guid?[] invoiceIds)
    {
        var date = new DateOnly(2019, 11, 4);
        var report = OrderTaskReport.CreateImported(
            OrderTaskReportId.New(), OrderTaskId.New(), OrderEntryId.New(), status, false, null, date, null, null, null, 4711);
        var day = 0;
        foreach (var invoiceId in invoiceIds)
        {
            var data = new TaskReportResourceData
            {
                ResourceKind = OrderResourceKinds.Employee,
                ResourceId = Guid.NewGuid(),
                DateFrom = date.AddDays(day++),
                HoursWorked = 8m,
            };
            report.AttachImported(OrderTaskReportResource.CreateImported(
                OrderTaskReportResourceId.New(), report.Id, report.TaskId, data, 0m, invoiceId, false, null, null));
        }

        return report;
    }

    private static Dictionary<string, object?> Row(int id, int number, int? status, string dbStatus = "U", int company = 1) => new()
    {
        ["intInvoiceID"] = id,
        ["intInvoiceNo"] = number,
        ["intStatus"] = status,
        ["intCompanyID"] = company,
        ["dbStatus"] = dbStatus,
        ["strHeader"] = "Text, der nicht gelesen wird",
    };
}
#endif
