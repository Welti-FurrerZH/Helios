using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Series;

/// <summary>
/// Nachbesserung nach der Nachprüfung des Pakets D-serie: stabile Teile des Sammeldrucks (serie/B6),
/// feste Reihenfolge der Auftragspositionen (serie/B1) und die Rechte der Rechnung für Sammeldruck und
/// Sammelmail. Jeder Test scheitert ohne seine Berichtigung.
/// </summary>
public sealed class SeriesReviewFollowUpTests
{
    private readonly SeriesTestWorld _world = new();

    private GetSeriesPdfHandler PdfHandler() => new(_world.Runs, _world.Actions, _world.User);

    private RecordSeriesPrintedHandler RecordHandler() => new(_world.Runs, _world.Actions, _world.User);

    /// <summary>Ein Lauf mit <paramref name="count"/> definitiven Rechnungen, nach Nummer aufsteigend.</summary>
    private (InvoiceSeriesRun Run, List<Guid> Ids) RunWithFinals(int count)
    {
        var run = InvoiceSeriesRun.Create(InvoiceSeriesRunId.New(), _world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, _world.UserId);
        var ids = new List<Guid>();
        for (var index = 0; index < count; index++)
        {
            var id = _world.Actions.AddFinal(1_300_000 + index, $"Testkunde {index:000}");
            ids.Add(id);
            run.SetItem(Guid.NewGuid(), id, InvoiceSeriesItemState.Finalized, string.Empty);
        }

        _world.StoredRun = run;
        return (run, ids);
    }

    // ---- serie/B6: Teile des Sammeldrucks bleiben stabil ---------------------------------------------

    /// <summary>
    /// «Nur Papier», Teil 1 gedruckt, dann «Rechnungen mailen» im selben Dialog: Die Auswahl schrumpft, die
    /// Grenzen der Teile verschieben sich. Teil 2 mit dem Stand von Teil 1 wird abgelehnt, statt die
    /// Rechnung an der Grenze zu überspringen; neu ab Teil 1 schliesst Teil 2 lückenlos an.
    /// </summary>
    [Fact]
    public async Task Aendert_sich_die_Auswahl_zwischen_zwei_Teilen_wird_der_naechste_Teil_abgelehnt()
    {
        var (run, ids) = RunWithFinals((2 * InvoicePrintLimits.MaxBatch) + 1);
        var handler = PdfHandler();

        var first = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.PaperOnly, SeriesPrintSort.Number), CancellationToken.None);
        first.Value.Should().BeEquivalentTo(new { Part = 1, PartCount = 3, InvoiceCount = 401 });
        first.Value.InvoiceIds.Should().Equal(ids.Take(200));
        first.Value.Stamp.Should().NotBeNullOrEmpty();

        // Unverändert: Teil 2 mit demselben Stand wird geliefert.
        var unchanged = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.PaperOnly, SeriesPrintSort.Number, 2, first.Value.Stamp), CancellationToken.None);
        unchanged.IsSuccess.Should().BeTrue();
        unchanged.Value.Stamp.Should().Be(first.Value.Stamp);

        // Die Sammelmail dazwischen nimmt eine Rechnung aus Teil 1 aus dem Papierversand.
        _world.Actions.Mailed.Add(ids[5]);
        var pdfCalls = _world.Actions.PdfCalls.Count;
        var shifted = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.PaperOnly, SeriesPrintSort.Number, 2, first.Value.Stamp), CancellationToken.None);

        shifted.IsFailed.Should().BeTrue();
        shifted.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(SeriesErrors.PrintChangedCode);
        _world.Actions.PdfCalls.Should().HaveCount(pdfCalls, "ein verschobener Teil wird gar nicht erst erstellt");

        var restart = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.PaperOnly, SeriesPrintSort.Number), CancellationToken.None);
        var next = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.PaperOnly, SeriesPrintSort.Number, 2, restart.Value.Stamp), CancellationToken.None);

        restart.Value.Stamp.Should().NotBe(first.Value.Stamp);
        restart.Value.InvoiceCount.Should().Be(400);
        next.IsSuccess.Should().BeTrue();
        next.Value.InvoiceIds.Should().Equal(ids.Where(id => id != ids[5]).Skip(200).Take(200), "Teil 2 schliesst an Teil 1 an, ohne Lücke");
    }

    /// <summary>
    /// Das Journal vermerkt genau die Rechnungen des ausgegebenen PDF, auch wenn sich die Auswahl zwischen
    /// PDF und Vermerk geändert hat; fremde Rechnungen (nicht aus diesem Lauf) erhalten keinen Eintrag.
    /// </summary>
    [Fact]
    public async Task Das_Journal_vermerkt_genau_die_Rechnungen_des_ausgegebenen_PDF()
    {
        var (run, ids) = RunWithFinals(InvoicePrintLimits.MaxBatch + 1);
        var pdf = await PdfHandler().Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.PaperOnly, SeriesPrintSort.Number), CancellationToken.None);
        var foreign = _world.Actions.AddFinal(1_399_999, "Fremde Rechnung");

        // Zwischen PDF und Vermerk wird eine Rechnung gemailt: Neu geschnitten stünde ids[200] in Teil 1.
        _world.Actions.Mailed.Add(ids[0]);
        var recorded = await RecordHandler().Handle(
            new RecordSeriesPrinted(run.Id.Value, SeriesPrintKind.PaperOnly, SeriesPrintSort.Number, 1, [.. pdf.Value.InvoiceIds, foreign]),
            CancellationToken.None);

        recorded.Value.Should().Be(200);
        _world.Actions.PrintedCalls.Select(call => call.Id).Should().Equal(ids.Take(200));
    }

    /// <summary>Der Stand hängt an Ausgabe, Reihenfolge und jeder Rechnung in der Reihenfolge des Drucks.</summary>
    [Fact]
    public void Der_Stand_des_Sammeldrucks_erkennt_jede_Aenderung_der_Auswahl()
    {
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var stamp = SeriesRules.PrintStamp(SeriesPrintKind.PaperOnly, SeriesPrintSort.Number, ids);

        SeriesRules.PrintStamp(SeriesPrintKind.PaperOnly, SeriesPrintSort.Number, [.. ids]).Should().Be(stamp);
        SeriesRules.PrintStamp(SeriesPrintKind.PaperOnly, SeriesPrintSort.Number, [ids[1], ids[0], ids[2]]).Should().NotBe(stamp);
        SeriesRules.PrintStamp(SeriesPrintKind.PaperOnly, SeriesPrintSort.Number, [ids[0], ids[1]]).Should().NotBe(stamp);
        SeriesRules.PrintStamp(SeriesPrintKind.Invoices, SeriesPrintSort.Number, ids).Should().NotBe(stamp);
        SeriesRules.PrintStamp(SeriesPrintKind.PaperOnly, SeriesPrintSort.Customer, ids).Should().NotBe(stamp);
    }

    // ---- serie/B1: feste Reihenfolge der Auftragspositionen ------------------------------------------

    /// <summary>
    /// Führt eine Etappe den Mietartikel zweimal, zählt die erste Position mit Preis in der Reihenfolge der
    /// Etappe, nicht in der zufälligen Reihenfolge des Adapters (das Original nimmt <c>TOP 1</c> ohne Ordnung).
    /// </summary>
    [Fact]
    public async Task Je_Etappe_und_Artikel_zaehlt_die_erste_Position_in_der_Reihenfolge_der_Etappe()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var order = _world.AddOrder(30001, customer);
        var item = _world.AddItem("M-100");
        var taskId = Guid.NewGuid();
        _world.AddPeriod(order, item, taskId: taskId);
        _world.OrderPositions.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new SeriesOrderPositions(
                [new SeriesOrderTask(taskId, order.OrderId, 3)],
                [
                    new SeriesOrderPosition(Guid.NewGuid(), order.OrderId, taskId, item.Id, item.Kind, 2m, 3.00m, 3.00m, 0m, Sequence: 20),
                    new SeriesOrderPosition(Guid.NewGuid(), order.OrderId, taskId, item.Id, item.Kind, 2m, 2.50m, 2.50m, 5m, Sequence: 10),
                ])));

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var line = result.Value.Invoices.Should().ContainSingle().Subject.SelectedLines.Should().ContainSingle().Subject;
        line.UnitPrice.Should().Be(2.50m, "die Position mit der kleineren Reihenfolge zählt");
        line.DiscountPercent.Should().Be(5m);
    }

    // ---- Rechte der Rechnung für Sammeldruck und Sammelmail ------------------------------------------

    /// <summary>
    /// Die Sammelmail sendet Rechnungen wie der Dialog «Mailen» der Rechnung und verlangt darum
    /// «Rechnung bearbeiten»; ohne das Recht wird nichts gemailt.
    /// </summary>
    [Fact]
    public async Task Ohne_Recht_der_Rechnung_mailt_die_Serie_nichts()
    {
        var (run, ids) = RunWithFinals(2);
        _world.Settings = InvoiceSettings.Default with { MailDeliveryTypeNumbers = [2] };
        _world.Actions.MailAddresses[ids[0]] = "rechnung@example.ch";
        _world.User.HasPermission(InvoicePermissions.Edit).Returns(false);
        var handler = new SendSeriesMailsHandler(_world.Runs, _world.Actions, _world.Checkpoint, _world.Orders, _world.Settings, _world.User, NullLogger<SendSeriesMailsHandler>.Instance);

        var result = await handler.Handle(new SendSeriesMails(run.Id.Value, true), CancellationToken.None);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(InvoicePermissions.Edit);
        _world.Actions.MailCalls.Should().BeEmpty();
    }

    /// <summary>
    /// Der Sammeldruck gibt Rechnungen aus und vermerkt den Druck über den Befehl der Rechnung, der ihr
    /// Leserecht verlangt. Ohne das Recht scheitern PDF und Vermerk offen, statt dass das Journal still leer bleibt.
    /// </summary>
    [Fact]
    public async Task Ohne_Leserecht_der_Rechnung_gibt_es_keinen_Sammeldruck_und_keinen_stillen_Vermerk()
    {
        var (run, _) = RunWithFinals(2);
        _world.User.HasPermission(InvoicePermissions.View).Returns(false);

        var pdf = await PdfHandler().Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.Invoices, SeriesPrintSort.Number), CancellationToken.None);
        var recorded = await RecordHandler().Handle(new RecordSeriesPrinted(run.Id.Value, SeriesPrintKind.Invoices), CancellationToken.None);

        pdf.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(InvoicePermissions.View);
        recorded.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Actions.PdfCalls.Should().BeEmpty();
        _world.Actions.PrintedCalls.Should().BeEmpty();
    }
}
