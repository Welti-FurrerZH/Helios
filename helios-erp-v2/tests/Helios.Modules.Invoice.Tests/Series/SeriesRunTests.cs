using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Application.Printing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Series;

/// <summary>
/// Lauf der Serienfakturierung (Entwurf 4.15 R-84 bis R-86, 5.9): Speichern und Abschliessen je
/// Rechnung für sich, Fortsetzen ohne Doppelte, Sammeldruck, Sammelmail, Suche; dazu der Fehler F-26
/// des Originals (ein Status für alle Rechnungen aus einem Häkchen, Fehler ohne Meldung).
/// </summary>
public sealed class SeriesRunTests
{
    private readonly SeriesTestWorld _world = new();
    private readonly InvoicingOrderHeader _first;
    private readonly InvoicingOrderHeader _second;
    private readonly InvoicingOrderHeader _third;

    public SeriesRunTests()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var item = _world.AddItem("M-100");
        _first = _world.AddOrder(30001, customer, deliveryType: 2);
        _second = _world.AddOrder(30002, customer, deliveryType: 1);
        _third = _world.AddOrder(30003, customer, deliveryType: 2);
        _world.AddPeriod(_first, item);
        _world.AddPeriod(_second, item);
        _world.AddPeriod(_third, item);
    }

    private SaveSeriesRunHandler SaveHandler(IInvoiceRentSource? rent = null) =>
        new(_world.Runs, _world.Builder(), _world.Actions, _world.Checkpoint, rent ?? _world.Rent, _world.User, NullLogger<SaveSeriesRunHandler>.Instance);

    private FinalizeSeriesRunHandler FinalizeHandler() =>
        new(_world.Runs, _world.Actions, _world.Checkpoint, _world.Clock, _world.User, NullLogger<FinalizeSeriesRunHandler>.Instance);

    private SaveSeriesRun SaveAll(Guid? runId = null) =>
        new(runId, null, _world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, null,
            [SeriesTestWorld.Selected(_first.OrderId), SeriesTestWorld.Selected(_second.OrderId), SeriesTestWorld.Selected(_third.OrderId)]);

    private static string? Rule(IResultBase result) =>
        result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;

    // ---- Vorbedingungen -----------------------------------------------------------------------

    [Fact]
    public async Task Ohne_Mietkonto_meldet_der_Lauf_nicht_verfuegbar()
    {
        var result = await SaveHandler(new UnavailableInvoiceRentSource()).Handle(SaveAll(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        Rule(result).Should().Be("integration.invoice_rent_source.unavailable");
        _world.Actions.SaveCalls.Should().BeEmpty();
        _world.StoredRun.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Recht_wird_nichts_gespeichert()
    {
        _world.User.HasPermission(InvoicePermissions.SeriesEdit).Returns(false);

        var result = await SaveHandler().Handle(SaveAll(), CancellationToken.None);

        result.Errors[0].Should().BeOfType<ForbiddenError>();
        _world.Actions.SaveCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_angekreuzte_Rechnung_wird_abgelehnt()
    {
        var command = SaveAll() with { Invoices = [SeriesTestWorld.Selected(_first.OrderId) with { IsSelected = false }] };

        var result = await SaveHandler().Handle(command, CancellationToken.None);

        Rule(result).Should().Be(SeriesErrors.NothingSelectedRule);
    }

    [Fact]
    public async Task Gesperrtes_Dossier_nimmt_keinen_Lauf_an()
    {
        _world.DossierList[0] = _world.DossierList[0] with { IsLocked = true };

        var result = await SaveHandler().Handle(SaveAll(), CancellationToken.None);

        Rule(result).Should().Be(SeriesErrors.DossierLockedRule);
        _world.Actions.SaveCalls.Should().BeEmpty();
    }

    // ---- Speichern (R-84) -----------------------------------------------------------------------

    [Fact]
    public async Task Nur_angekreuzte_Rechnungen_werden_gespeichert_als_Serienrechnung_des_Laufs()
    {
        var command = SaveAll() with { Invoices = [SeriesTestWorld.Selected(_first.OrderId), SeriesTestWorld.Selected(_second.OrderId) with { IsSelected = false }] };

        var result = await SaveHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var run = _world.StoredRun!;
        result.Value.RunId.Should().Be(run.Id.Value);
        result.Value.Items.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { OrderId = _first.OrderId, OrderNumber = 30001, State = SeriesRules.ItemState.Saved, Succeeded = true, Message = SaveSeriesRunHandler.SavedMessage });
        var draft = _world.Actions.SaveCalls.Should().ContainSingle().Subject;
        draft.SeriesRunId.Should().Be(run.Id.Value);
        draft.Header.DossierId.Should().Be(_world.DossierId);
        draft.Lines.Should().ContainSingle();
        run.Items.Should().ContainSingle().Which.InvoiceId.Should().Be(draft.InvoiceId, "die Id der Rechnung steht in der Zeile des Laufs");
        run.ResponsibleUserId.Should().Be(_world.UserId);
    }

    /// <summary>F-26: Im Original blieb ein Fehler beim Speichern der Serie ohne Meldung; es gab einen Aufruf für alle.</summary>
    [Fact]
    public async Task Jede_Rechnung_fuer_sich_ein_Fehler_bricht_den_Lauf_nicht_ab()
    {
        _world.Actions.SaveFailures[_second.OrderId] = "Kein gültiges oder aktives Gutschrifts-Dossier!";

        var result = await SaveHandler().Handle(SaveAll(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue("der Lauf als Ganzes gelingt; das Ergebnis steht je Rechnung");
        result.Value.Items.Select(item => (item.OrderNumber, item.Succeeded)).Should().Equal((30001, true), (30002, false), (30003, true));
        result.Value.Items[1].Message.Should().Be("Kein gültiges oder aktives Gutschrifts-Dossier!");
        result.Value.Items[1].State.Should().Be(SeriesRules.ItemState.Failed);
        _world.Actions.Stored.Should().HaveCount(2);
        var run = _world.StoredRun!;
        run.Items.Single(item => item.OrderId == _second.OrderId).Should().BeEquivalentTo(
            new { State = InvoiceSeriesItemState.Failed, Message = "Kein gültiges oder aktives Gutschrifts-Dossier!" });
        run.Items.Count(item => item.State == InvoiceSeriesItemState.Saved).Should().Be(2);

        // Der Stand steht nach jeder Rechnung fest: Lauf angelegt, je Rechnung Vormerkung und Ergebnis.
        await _world.Checkpoint.Received(7).CommitAsync(Arg.Any<CancellationToken>());

        // Nach der gescheiterten Rechnung wird der Lauf neu gelesen: Die Transaktion der Rechnung verwirft bei einem
        // Fehler alles, was der Datenbankkontext verfolgt, auch den Lauf.
        await _world.Runs.Received(1).GetByIdAsync(run.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Eine_blockierte_Rechnung_wird_mit_Grund_gemeldet_und_nicht_gespeichert()
    {
        var blocked = _world.AddOrder(30004, _world.AddCustomer(20009, "Testkunde Gesperrt", isBlocked: true));
        _world.AddPeriod(blocked, _world.ItemList[0]);
        var command = SaveAll() with { Invoices = [SeriesTestWorld.Selected(blocked.OrderId), SeriesTestWorld.Selected(_first.OrderId)] };

        var result = await SaveHandler().Handle(command, CancellationToken.None);

        result.Value.Items[0].Succeeded.Should().BeFalse();
        result.Value.Items[0].Message.Should().Contain("gesperrt");
        result.Value.Items[1].Succeeded.Should().BeTrue();
        _world.Actions.SaveCalls.Should().ContainSingle("die blockierte Rechnung erreicht den Speicherdienst nicht");
    }

    [Fact]
    public async Task Ein_Auftrag_ohne_offene_Mietposition_wird_gemeldet()
    {
        _world.OpenPeriods.RemoveAll(period => period.OrderId == _second.OrderId);

        var result = await SaveHandler().Handle(SaveAll(), CancellationToken.None);

        result.Value.Items.Single(item => item.OrderId == _second.OrderId).Message.Should().Be(SeriesErrors.NoOpenRentItemsMessage);
        _world.Actions.Stored.Should().HaveCount(2);
    }

    [Fact]
    public async Task Erneutes_Speichern_erzeugt_nichts_doppelt()
    {
        await SaveHandler().Handle(SaveAll(), CancellationToken.None);

        var again = await SaveHandler().Handle(SaveAll(_world.StoredRun!.Id.Value), CancellationToken.None);

        again.Value.Items.Should().OnlyContain(item => item.Succeeded && item.Message == SaveSeriesRunHandler.AlreadySavedMessage);
        _world.Actions.SaveCalls.Should().HaveCount(3);
        _world.Actions.Stored.Should().HaveCount(3);
    }

    /// <summary>
    /// Der Lauf bricht ab, nachdem die zweite Rechnung gespeichert ist, aber bevor ihre Zeile den Vermerk
    /// «gespeichert» trägt. Die Fortsetzung findet die Rechnung unter der vorgemerkten Id.
    /// </summary>
    [Fact]
    public async Task Ein_abgebrochener_Lauf_wird_fortgesetzt_ohne_etwas_doppelt_zu_erzeugen()
    {
        _world.Actions.AbortAfterSavingOrder = _second.OrderId;

        var aborted = () => SaveHandler().Handle(SaveAll(), CancellationToken.None);
        await aborted.Should().ThrowAsync<OperationCanceledException>();

        var run = _world.StoredRun!;
        run.Items.Should().HaveCount(2, "der dritte Auftrag kam nicht mehr an die Reihe");
        run.Items.Single(item => item.OrderId == _second.OrderId).State.Should().Be(InvoiceSeriesItemState.Proposed);
        _world.Actions.Stored.Should().HaveCount(2);

        var resumed = await SaveHandler().Handle(SaveAll(), CancellationToken.None);

        resumed.IsSuccess.Should().BeTrue();
        resumed.Value.RunId.Should().Be(run.Id.Value, "die Fortsetzung arbeitet im selben Lauf");
        resumed.Value.Items.Select(item => item.Message).Should().Equal(
            SaveSeriesRunHandler.AlreadySavedMessage,
            SaveSeriesRunHandler.AlreadySavedMessage,
            SaveSeriesRunHandler.SavedMessage);
        _world.Actions.Stored.Should().HaveCount(3, "je Auftrag genau eine Rechnung");
        _world.Actions.SaveCalls.Should().HaveCount(3);
        _world.Actions.SaveCalls.Select(call => call.InvoiceId).Should().OnlyHaveUniqueItems();
        run.Items.Should().HaveCount(3).And.OnlyContain(item => item.State == InvoiceSeriesItemState.Saved);
        run.Items.Select(item => item.InvoiceId!.Value).Should().BeEquivalentTo(_world.Actions.Stored.Keys);
    }

    [Fact]
    public async Task Laesst_sich_der_Stand_nicht_festschreiben_haelt_der_Lauf_an_und_meldet_den_Rest()
    {
        var commits = 0;
        _world.Checkpoint.CommitAsync(Arg.Any<CancellationToken>())
            .Returns(_ => ++commits == 3 ? Result.Fail(SeriesErrors.CheckpointFailed()) : Result.Ok());

        var result = await SaveHandler().Handle(SaveAll(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Items[0].Succeeded.Should().BeFalse();
        result.Value.Items.Skip(1).Should().OnlyContain(item => !item.Succeeded && item.Message == SaveSeriesRunHandler.NotProcessedMessage);
        _world.Actions.SaveCalls.Should().ContainSingle("nach dem Fehler wird keine weitere Rechnung angelegt");
    }

    [Fact]
    public async Task Ein_abgeschlossener_Lauf_und_eine_veraltete_Versionsmarke_werden_abgelehnt()
    {
        await SaveHandler().Handle(SaveAll(), CancellationToken.None);
        var run = _world.StoredRun!;

        var outdated = await SaveHandler().Handle(SaveAll(run.Id.Value) with { ExpectedVersion = run.Version + 1 }, CancellationToken.None);
        outdated.Errors[0].Should().BeOfType<ConflictError>();

        var mismatch = await SaveHandler().Handle(SaveAll(run.Id.Value) with { PeriodEndDate = new DateOnly(2027, 3, 31) }, CancellationToken.None);
        Rule(mismatch).Should().Be(SeriesErrors.RunMismatchRule);

        await FinalizeHandler().Handle(new FinalizeSeriesRun(run.Id.Value, null), CancellationToken.None);
        var closed = await SaveHandler().Handle(SaveAll(run.Id.Value), CancellationToken.None);
        Rule(closed).Should().Be(SeriesErrors.RunFinalizedRule);
    }

    // ---- Abschliessen (R-85) --------------------------------------------------------------------

    /// <summary>
    /// F-26: Im Original erhielten alle Rechnungen eines Aufrufs denselben Status aus dem Häkchen des
    /// Dossiers. Hier wird jede Rechnung einzeln abgeschlossen; der Lauf ist erst abgeschlossen, wenn
    /// keine seiner Rechnungen mehr Entwurf ist.
    /// </summary>
    [Fact]
    public async Task Jede_Rechnung_wird_einzeln_abgeschlossen_und_der_Lauf_bleibt_offen_solange_eine_Entwurf_ist()
    {
        await SaveHandler().Handle(SaveAll(), CancellationToken.None);
        var run = _world.StoredRun!;
        var failing = run.Items.Single(item => item.OrderId == _second.OrderId).InvoiceId!.Value;
        _world.Actions.FinalizeFailures[failing] = "Eine Position hat keinen MwSt.-Satz.";

        var result = await FinalizeHandler().Handle(new FinalizeSeriesRun(run.Id.Value, run.Version), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.State.Should().Be(SeriesRules.RunState.Open);
        var items = result.Value.Items.ToDictionary(item => item.OrderId);
        items[_first.OrderId].Should().BeEquivalentTo(new { Succeeded = true, State = SeriesRules.ItemState.Finalized, Message = FinalizeSeriesRunHandler.FinalizedMessage });
        items[_first.OrderId].InvoiceNumber.Should().NotBeNull();
        items[_second.OrderId].Should().BeEquivalentTo(new { Succeeded = false, State = SeriesRules.ItemState.Failed, Message = "Eine Position hat keinen MwSt.-Satz." });
        items[_third.OrderId].Succeeded.Should().BeTrue();
        _world.Actions.Stored.Values.Count(invoice => invoice.Status == InvoiceStatus.Final).Should().Be(2);
        run.State.Should().Be(InvoiceSeriesRunState.Open);

        // Wiederholbar: Das zweite Abschliessen nimmt nur die noch offene Rechnung.
        _world.Actions.FinalizeFailures.Clear();
        _world.Actions.FinalizeCalls.Clear();
        var second = await FinalizeHandler().Handle(new FinalizeSeriesRun(run.Id.Value, null), CancellationToken.None);

        _world.Actions.FinalizeCalls.Should().Equal(failing);
        second.Value.State.Should().Be(SeriesRules.RunState.Finalized);
        second.Value.Items.Should().OnlyContain(item => item.Succeeded);
        second.Value.Items.Count(item => item.Message == SaveSeriesRunHandler.AlreadyFinalMessage).Should().Be(2);
        run.State.Should().Be(InvoiceSeriesRunState.Finalized);
        run.FinalizedAt.Should().NotBeNull();

        // Auch ein drittes Mal schadet nicht und schliesst nichts erneut ab.
        var third = await FinalizeHandler().Handle(new FinalizeSeriesRun(run.Id.Value, null), CancellationToken.None);
        third.IsSuccess.Should().BeTrue();
        _world.Actions.FinalizeCalls.Should().Equal(failing);
    }

    [Fact]
    public async Task Ohne_gespeicherte_Rechnung_laesst_sich_der_Lauf_nicht_abschliessen()
    {
        _world.Actions.SaveFailures[_first.OrderId] = "Fehler";
        await SaveHandler().Handle(SaveAll() with { Invoices = [SeriesTestWorld.Selected(_first.OrderId)] }, CancellationToken.None);

        var result = await FinalizeHandler().Handle(new FinalizeSeriesRun(_world.StoredRun!.Id.Value, null), CancellationToken.None);

        Rule(result).Should().Be(SeriesErrors.NothingSavedRule);
    }

    // ---- Stand eines Laufs (R-86) ---------------------------------------------------------------

    [Fact]
    public async Task Ein_zweiter_Vorschlag_zeigt_die_gespeicherten_Rechnungen_und_was_noch_fehlt()
    {
        _world.Actions.SaveFailures[_third.OrderId] = "Kunde fehlt.";
        await SaveHandler().Handle(SaveAll() with { Invoices = [SeriesTestWorld.Selected(_first.OrderId), SeriesTestWorld.Selected(_third.OrderId)] }, CancellationToken.None);
        var handler = new GetSeriesProposalHandler(_world.Reader(), _world.Runs, _world.Rent, _world.User);

        var result = await handler.Handle(new GetSeriesProposal(_world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.RunId.Should().Be(_world.StoredRun!.Id.Value);
        var invoices = result.Value.Invoices;
        invoices.Select(invoice => invoice.OrderNumber).Should().Equal(30001, 30002, 30003);
        invoices[0].Should().BeEquivalentTo(new { Status = InvoiceStatus.Draft, ItemState = SeriesRules.ItemState.Saved, IsEditable = false, DeliveryTypeName = "Mail" });
        invoices[0].InvoiceId.Should().NotBeNull();
        invoices[0].Lines.Should().ContainSingle();
        invoices[1].Should().BeEquivalentTo(new { Status = SeriesInvoiceStatus.Proposal, ItemState = SeriesRules.ItemState.Proposed, IsEditable = true });
        invoices[2].Should().BeEquivalentTo(new { Status = SeriesInvoiceStatus.Proposal, ItemState = SeriesRules.ItemState.Failed, Message = "Kunde fehlt." });
    }

    [Fact]
    public async Task Ohne_Mietkonto_gibt_es_keinen_Vorschlag_aber_die_Maske_weiss_es()
    {
        var unavailable = new UnavailableInvoiceRentSource();
        var proposal = await new GetSeriesProposalHandler(_world.Reader(), _world.Runs, unavailable, _world.User)
            .Handle(new GetSeriesProposal(_world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, null), CancellationToken.None);
        var capabilities = await new GetSeriesCapabilitiesHandler(unavailable, _world.Orders, _world.Dossiers, _world.Settings, _world.User)
            .Handle(new GetSeriesCapabilities(), CancellationToken.None);

        Rule(proposal).Should().Be("integration.invoice_rent_source.unavailable");
        capabilities.Value.Should().Be(new SeriesCapabilitiesDto(RentAccount: false, Orders: true, Dossiers: true, Mail: false));
    }

    // ---- Sammeldruck und Sammelmail (Entwurf 5.9) -----------------------------------------------

    private InvoiceSeriesRun RunWithFinals(out Guid beta, out Guid alpha, out Guid gamma)
    {
        var run = InvoiceSeriesRun.Create(InvoiceSeriesRunId.New(), _world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, _world.UserId);
        beta = _world.Actions.AddFinal(1_256_001, "Testkunde Beta");
        alpha = _world.Actions.AddFinal(1_256_002, "Testkunde Alpha");
        gamma = _world.Actions.AddFinal(1_256_003, "Testkunde Gamma");
        run.SetItem(_first.OrderId, beta, InvoiceSeriesItemState.Finalized, string.Empty);
        run.SetItem(_second.OrderId, alpha, InvoiceSeriesItemState.Finalized, string.Empty);
        run.SetItem(_third.OrderId, gamma, InvoiceSeriesItemState.Finalized, string.Empty);
        _world.StoredRun = run;
        return run;
    }

    [Fact]
    public async Task Sammeldruck_nimmt_die_definitiven_Rechnungen_in_der_gewaehlten_Reihenfolge()
    {
        var run = RunWithFinals(out var beta, out var alpha, out var gamma);
        var handler = new GetSeriesPdfHandler(_world.Runs, _world.Actions, _world.User);

        var byNumber = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.Invoices, SeriesPrintSort.Number), CancellationToken.None);
        var byCustomer = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.Copies, SeriesPrintSort.Customer), CancellationToken.None);
        _world.Actions.Mailed.Add(alpha);
        var paperOnly = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.PaperOnly, SeriesPrintSort.Number), CancellationToken.None);

        byNumber.IsSuccess.Should().BeTrue();
        byCustomer.IsSuccess.Should().BeTrue();
        paperOnly.IsSuccess.Should().BeTrue();
        _world.Actions.PdfCalls[0].Ids.Should().Equal(beta, alpha, gamma);
        _world.Actions.PdfCalls[0].AsCopy.Should().BeFalse();
        _world.Actions.PdfCalls[1].Ids.Should().Equal(alpha, beta, gamma);
        _world.Actions.PdfCalls[1].AsCopy.Should().BeTrue();
        _world.Actions.PdfCalls[2].Ids.Should().Equal(beta, gamma);
    }

    /// <summary>Entwurf 5.9: Nach dem Sammeldruck steht im Journal jeder gedruckten Rechnung «gedruckt»; Entwürfe werden nicht gedruckt.</summary>
    [Fact]
    public async Task Nach_dem_Sammeldruck_haelt_das_Journal_jeder_gedruckten_Rechnung_den_Druck_fest()
    {
        var run = RunWithFinals(out var beta, out var alpha, out var gamma);
        var draft = Guid.NewGuid();
        _world.Actions.Stored[draft] = new InvoiceDto { Id = draft, Version = 1, Status = InvoiceStatus.Draft, IsSeries = true };
        run.SetItem(Guid.NewGuid(), draft, InvoiceSeriesItemState.Saved, string.Empty);
        var handler = new RecordSeriesPrintedHandler(_world.Runs, _world.Actions, _world.User);

        var all = await handler.Handle(new RecordSeriesPrinted(run.Id.Value, SeriesPrintKind.Invoices), CancellationToken.None);

        all.Value.Should().Be(3);
        _world.Actions.PrintedCalls.Select(call => call.Id).Should().Equal(beta, alpha, gamma);
        _world.Actions.PrintedCalls.Should().OnlyContain(call => !call.AsCopy);

        // «Nur Papierversand» lässt die gemailten aus, «Kopien» trägt den Vermerk der Kopie.
        _world.Actions.PrintedCalls.Clear();
        _world.Actions.Mailed.Add(alpha);
        var paper = await handler.Handle(new RecordSeriesPrinted(run.Id.Value, SeriesPrintKind.PaperOnly), CancellationToken.None);
        paper.Value.Should().Be(2);
        _world.Actions.PrintedCalls.Select(call => call.Id).Should().Equal(beta, gamma);

        _world.Actions.PrintedCalls.Clear();
        await handler.Handle(new RecordSeriesPrinted(run.Id.Value, SeriesPrintKind.Copies), CancellationToken.None);
        _world.Actions.PrintedCalls.Should().HaveCount(3).And.OnlyContain(call => call.AsCopy);

        // Ohne Recht der Maske kein Eintrag.
        _world.User.HasPermission(InvoicePermissions.SeriesView).Returns(false);
        _world.User.HasPermission(InvoicePermissions.SeriesEdit).Returns(false);
        var denied = await handler.Handle(new RecordSeriesPrinted(run.Id.Value, SeriesPrintKind.Invoices), CancellationToken.None);
        denied.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Sammeldruck_ohne_definitive_Rechnung_wird_abgelehnt()
    {
        await SaveHandler().Handle(SaveAll(), CancellationToken.None);

        var result = await new GetSeriesPdfHandler(_world.Runs, _world.Actions, _world.User)
            .Handle(new GetSeriesPdf(_world.StoredRun!.Id.Value, SeriesPrintKind.Invoices, SeriesPrintSort.Number), CancellationToken.None);

        Rule(result).Should().Be(SeriesErrors.NothingToPrintRule);
        _world.Actions.PdfCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Sammelmail_sendet_je_Rechnung_und_nennt_je_Rechnung_den_Ausgang()
    {
        var run = RunWithFinals(out var beta, out var alpha, out var gamma);
        _world.Settings = InvoiceSettings.Default with { MailDeliveryTypeNumbers = [2] };
        _world.Actions.MailAddresses[beta] = "rechnung@example.ch";
        SendSeriesMailsHandler Handler() =>
            new(_world.Runs, _world.Actions, _world.Checkpoint, _world.Orders, _world.Settings, _world.User, NullLogger<SendSeriesMailsHandler>.Instance);

        var result = await Handler().Handle(new SendSeriesMails(run.Id.Value, false), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var items = result.Value.Items.ToDictionary(item => item.InvoiceId);
        items[beta].Should().BeEquivalentTo(new { Outcome = SeriesMailOutcome.Sent, Recipients = new[] { "rechnung@example.ch" } });
        items[alpha].Outcome.Should().Be(SeriesMailOutcome.NotMailDelivery, "der Auftrag trägt die Versandart «Post»");
        items[gamma].Outcome.Should().Be(SeriesMailOutcome.NoAddress);
        (result.Value.Sent, result.Value.Skipped, result.Value.Failed).Should().Be((1, 2, 0));
        _world.Actions.MailCalls.Should().Equal(beta, gamma);

        // Zweiter Lauf: bereits gemailte werden übersprungen; ein technischer Fehler hält die anderen nicht auf.
        _world.Actions.MailAddresses[gamma] = "buchhaltung@example.ch";
        _world.Actions.MailCrashes.Add(gamma);
        var second = await Handler().Handle(new SendSeriesMails(run.Id.Value, false), CancellationToken.None);

        second.Value.Items.Single(item => item.InvoiceId == beta).Outcome.Should().Be(SeriesMailOutcome.AlreadyMailed);
        second.Value.Items.Single(item => item.InvoiceId == gamma).Should().BeEquivalentTo(
            new { Outcome = SeriesMailOutcome.Failed, Message = SendSeriesMailsHandler.TechnicalMessage });

        // Mit «erneut senden» geht auch die bereits gemailte Rechnung noch einmal hinaus.
        _world.Actions.MailCrashes.Clear();
        var forced = await Handler().Handle(new SendSeriesMails(run.Id.Value, true), CancellationToken.None);
        forced.Value.Sent.Should().Be(2);
    }

    // ---- Suche (Entwurf 8.2) ----------------------------------------------------------------------

    [Fact]
    public async Task Die_Suche_findet_Serienrechnungen_auch_uebernommene_ohne_Lauf_im_Bereich_des_Benutzers()
    {
        var customer = _world.CustomerList[0];
        var legacy = new InvoiceListRow(Guid.NewGuid(), 1_100_123, InvoiceKind.Invoice, InvoiceStatus.Final, new DateOnly(2024, 3, 31), _world.DossierId, _world.DepartmentId, null,
            customer.Id, _world.UserId, _world.BaseCurrencyId, 540.50m, 540.50m, true, true, LedgerExportState.LegacyAssumed);
        InvoiceSearchFilter? used = null;
        _world.ReadStore.SearchAsync(Arg.Do<InvoiceSearchFilter>(filter => used = filter), 1, 50, Arg.Any<CancellationToken>())
            .Returns(PagedResult<InvoiceListRow>.Create([legacy], 1, 50, 1));
        _world.ReadStore.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);
        _world.Customers.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([customer]);
        var handler = new SearchSeriesRunsHandler(_world.ReadStore, _world.Runs, _world.Orders, _world.Dossiers, _world.Customers, _world.Finance, _world.Organisation, _world.User);

        var result = await handler.Handle(new SearchSeriesRuns(new SeriesSearchCriteria(InvoiceNumberFrom: 1_100_000), 1, 50), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        used!.IsSeries.Should().BeTrue();
        used.DepartmentId.Should().Be(_world.DepartmentId, "wer nicht Administrator ist, sucht im Bereich seines Benutzers");
        used.NumberFrom.Should().Be(1_100_000);
        result.Value.TotalCount.Should().Be(1);
        result.Value.Items.Single().Should().BeEquivalentTo(new
        {
            InvoiceId = legacy.Id,
            Number = 1_100_123L,
            DossierNumber = 1_500_001L,
            CustomerNumber = 20001,
            CustomerName = "Testkunde Alpha",
            GrossAmount = 540.50m,
            CurrencyIsoCode = "CHF",
            RunId = (Guid?)null,
            IsLegacy = true,
        });
    }

    // ---- Liste «Vorschlag Serienfakturierung» -----------------------------------------------------

    [Fact]
    public async Task Die_Vorschlagsliste_nennt_je_Rechnung_die_Positionen_und_die_Summe_des_Laufs()
    {
        var built = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var document = SeriesProposalDocument.Compose(built.Value, SeriesTestWorld.PeriodEnd, SeriesTestWorld.Today);

        document.Title.Should().Be("Vorschlag Serienfakturierung");
        document.Blocks.OfType<PrintTable>().Should().HaveCount(3, "je Rechnung eine Tabelle");
        document.Blocks.OfType<PrintTable>().First().Rows.Last().Should().BeEquivalentTo(
            new { Style = PrintRowStyle.Total, Cells = new[] { "Gesamtbetrag CHF", "", "", "", "", "", "648.60" } });
        var totals = document.Blocks.OfType<PrintKeyValues>().Single().Lines;
        totals.Select(line => line.Value).Should().Equal("3", "1'800.00", "145.80", "1'945.80");
    }
}
