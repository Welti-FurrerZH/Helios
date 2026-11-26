using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Ablauf;

/// <summary>
/// Berichtigungen aus der Prüfung des Ablaufs der Rechnung (Paket A-ablauf): Ist-Zeilen der Rückmeldung
/// (betraege B1), Besetzen und Freigeben von Auftragspositionen (ablauf B1 bis B7), Valutadatum beim
/// Anlegen (R-77) und Dossier der Etappen und Positionen. Jeder Test scheitert ohne seine Berichtigung.
/// </summary>
public sealed class AblaufBefundeTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid Packer = Guid.Parse("0193a5c0-0000-7000-8000-00000000a0f1");
    private static readonly Guid Driver = Guid.Parse("0193a5c0-0000-7000-8000-00000000a0f2");
    private static readonly Guid DriverItem = Guid.Parse("0193a5c0-0000-7000-8000-00000000a0e2");

    private readonly InvoiceWorld _world = new();

    public AblaufBefundeTests()
    {
        _world.Items.Items.Add(new InvoiceItem(DriverItem, "1001", "Chauffeur", 1, PriceLineKind.Service, _world.AccountId, true, false, false, false, true));

        // Rückmeldung der Etappe: 3 Packer × 8 h und 1 Chauffeur × 8 h.
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, _world.ServiceItemId, 8m, 3m, FeedbackLineKind.Service));
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, DriverItem, 8m, 1m, FeedbackLineKind.Service));
        _world.Feedback.FunctionItems.Add(new FeedbackFunctionItem(_world.TaskId, Packer, _world.ServiceItemId));
        _world.Feedback.FunctionItems.Add(new FeedbackFunctionItem(_world.TaskId, Driver, DriverItem));
    }

    private FeedbackFunction PackerHours => new(_world.TaskId, Packer);

    // ---- betraege B1: Ist-Zeilen der Rückmeldung -----------------------------------------------

    [Fact]
    public async Task Betraege_B1_Speichern_verrechnet_nur_die_Ist_Zeilen_der_Funktion_der_Position()
    {
        var saved = await _world.SaveAsync(null, HoursLine(_world.ServiceItemId));

        var call = _world.Feedback.MarkCalls.Should().ContainSingle().Subject;
        call.InvoiceId.Should().Be(saved.Id);
        call.Functions.Should().Equal(PackerHours);
        call.Status.Should().Be(InvoiceStatus.Draft, "Speichern setzt den Bezug wie usp_INVO_SaveInvoice.sql:858-883");
        _world.Feedback.Invoiced.Keys.Should().Equal([PackerHours], "der Chauffeur steht nicht auf der Rechnung und bleibt frei");
    }

    [Fact]
    public async Task Betraege_B1_Entfernte_Position_gibt_ihre_Ist_Zeilen_frei()
    {
        var saved = await _world.SaveAsync(null, HoursLine(_world.ServiceItemId));

        var again = await SaveAsync(saved.Id, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        again.IsSuccess.Should().BeTrue(Messages(again));
        _world.Feedback.Invoiced.Should().BeEmpty();
        _world.Feedback.ReleaseCalls.Should().ContainSingle().Which.Functions.Should().Equal(PackerHours);
    }

    [Fact]
    public async Task Betraege_B1_Abschliessen_bestaetigt_die_Ist_Zeilen_mit_45()
    {
        var invoice = await _world.SaveAndFinalizeAsync(null, HoursLine(_world.ServiceItemId));

        _world.Feedback.MarkCalls.Should().HaveCount(2);
        _world.Feedback.MarkCalls[1].Should().BeEquivalentTo((invoice.Id.Value, new[] { PackerHours }, InvoiceStatus.Final));
        _world.Feedback.Invoiced[PackerHours].Should().Be((invoice.Id.Value, InvoiceStatus.Final));
    }

    [Fact]
    public async Task Betraege_B1_Teilrechnung_nimmt_bereits_verrechnete_Stunden_nicht_erneut_auf()
    {
        var first = await _world.SaveAndFinalizeAsync(null, HoursLine(_world.ServiceItemId));
        _world.Feedback.MarkCalls.Clear();

        // Nachprüfung A-ablauf, offen 5: Eine Zeile mit den Stunden der Packer, die die erste Rechnung hält, wird abgelehnt.
        var rejected = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, _world.Header(), [HoursLine(_world.ServiceItemId), HoursLine(DriverItem)], []), None);
        RuleOf(rejected).Should().Be(InvoiceLinks.HoursTakenRule);
        _world.Feedback.MarkCalls.Should().BeEmpty();

        var second = await _world.SaveAsync(null, HoursLine(DriverItem));

        _world.Feedback.MarkCalls.Should().ContainSingle().Which.Functions.Should().Equal(new FeedbackFunction(_world.TaskId, Driver));
        _world.Feedback.Invoiced[PackerHours].InvoiceId.Should().Be(first.Id.Value, "die Stunden der Packer sind schon verrechnet");
        _world.Feedback.Invoiced[new FeedbackFunction(_world.TaskId, Driver)].InvoiceId.Should().Be(second.Id);
    }

    [Fact]
    public async Task Betraege_B1_Loeschen_gibt_die_Ist_Zeilen_frei()
    {
        var saved = await _world.SaveAsync(null, HoursLine(_world.ServiceItemId));

        var deleted = await new DeleteInvoiceHandler(_world.Repository, _world.Orders, _world.User, _world.Clock, _world.Feedback, transaction: _world.Transaction)
            .Handle(new DeleteInvoice(saved.Id, 0), None);

        deleted.IsSuccess.Should().BeTrue(Messages(deleted));
        _world.Feedback.ReleaseCalls.Should().ContainSingle().Which.Should().Be((saved.Id, (IReadOnlyCollection<FeedbackFunction>?)null));
        _world.Feedback.Invoiced.Should().BeEmpty();
    }

    [Fact]
    public async Task Betraege_B1_Storno_Gutschrift_gibt_die_Ist_Zeilen_der_Rechnung_frei_und_die_Wiederholung_sperrt_sie_nicht_erneut()
    {
        var source = await _world.SaveAndFinalizeAsync(null, HoursLine(_world.ServiceItemId));
        var credit = await CreditNoteAsync(source);

        _world.Feedback.ReleaseCalls.Should().ContainSingle().Which.Should().BeEquivalentTo((source.Id.Value, new[] { PackerHours }));
        _world.Feedback.Invoiced.Should().BeEmpty("Reg. C-065: die Storno-Gutschrift gibt die Ist-Zeilen frei wie die Auftragspositionen");

        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(credit.Id.Value, _world.DossierId, InvoiceStatus.Final, credit.Number) with { Kind = InvoiceKind.CreditNote });
        _world.Feedback.MarkCalls.Clear();
        (await _world.Finalizer.FinalizeAsync(source.Id.Value, 99, None)).IsSuccess.Should().BeTrue();

        _world.Feedback.MarkCalls.Should().BeEmpty();
        _world.Feedback.Invoiced.Should().BeEmpty();
    }

    [Fact]
    public async Task Betraege_B1_Gescheiterte_Nachmeldung_der_Ist_Zeilen_holt_der_Abgleich_nach()
    {
        var saved = await _world.SaveAsync(null, HoursLine(_world.ServiceItemId));
        _world.Feedback.MarkResult = Result.Fail("Die Rückmeldung antwortet nicht.");
        var finalized = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);
        finalized.Value.Warnings.Should().Equal(InvoiceFinalizer.OrderFollowUpWarning);
        _world.Feedback.MarkResult = Result.Ok();
        _world.Feedback.MarkCalls.Clear();

        await ReconcileAsync();

        _world.Feedback.MarkCalls.Should().ContainSingle().Which.Should().BeEquivalentTo((saved.Id, new[] { PackerHours }, InvoiceStatus.Final));
        _world.Feedback.Invoiced[PackerHours].Status.Should().Be(InvoiceStatus.Final);
    }

    // ---- ablauf B1: Regeln des Aggregats vor dem Besetzen, Ausgleich nach Schritt 3 -------------

    [Fact]
    public async Task Ablauf_B1_Regelverletzung_des_Aggregats_besetzt_vorher_keine_Auftragsposition()
    {
        var position = Guid.NewGuid();

        var result = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(null, null, _world.Header() with { DiscountPercent = 150m }, [_world.OrderLine(position, _world.SalesItemId, 1m, 10m)], []),
            None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Should().BeOfType<BusinessRuleError>();
        _world.Orders.SyncCalls.Should().BeEmpty("die Prüfung des Aggregats läuft vor dem fremden Schreibaufruf");
        _world.Orders.Links.Should().BeEmpty();
        _world.Feedback.MarkCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ablauf_B1_Scheitert_Schritt_3_einer_neuen_Rechnung_werden_Positionen_und_Ist_Zeilen_wieder_frei()
    {
        var position = Guid.NewGuid();

        var result = await FailingWriter().SaveAsync(
            new InvoiceDraftRequest(null, null, _world.Header(), [_world.OrderLine(position, _world.SalesItemId, 1m, 10m), HoursLine(_world.ServiceItemId)], []),
            None);

        result.IsFailed.Should().BeTrue();
        _world.Orders.ReleaseCalls.Should().ContainSingle();
        _world.Orders.Links.Should().BeEmpty("die Rechnung wurde nie gespeichert; ein zweiter Versuch mit neuer Id muss die Position aufnehmen können");
        _world.Feedback.Invoiced.Should().BeEmpty();
    }

    [Fact]
    public async Task Ablauf_B1_Scheitert_Schritt_3_eines_Entwurfs_gilt_wieder_der_gespeicherte_Stand()
    {
        var kept = Guid.NewGuid();
        var added = Guid.NewGuid();
        var saved = await _world.SaveAsync(null, _world.OrderLine(kept, _world.SalesItemId, 1m, 10m));

        var result = await FailingWriter().SaveAsync(
            new InvoiceDraftRequest(saved.Id, 0, _world.Header(), [_world.OrderLine(kept, _world.SalesItemId, 1m, 10m), _world.OrderLine(added, _world.SalesItemId, 1m, 10m)], []),
            None);

        result.IsFailed.Should().BeTrue();
        _world.Orders.SyncCalls[^1].Should().BeEquivalentTo(new SyncCall(saved.Id, [kept], [added], InvoiceStatus.Draft));
        _world.Orders.Links.Keys.Should().Equal(kept);
    }

    // ---- ablauf B2: Freigabe nach dem Stand des Auftrags --------------------------------------

    [Fact]
    public async Task Ablauf_B2_Speichern_gibt_frei_was_nach_dem_Stand_des_Auftrags_noch_an_der_Rechnung_haengt()
    {
        var kept = Guid.NewGuid();
        var leftover = Guid.NewGuid();
        var saved = await _world.SaveAsync(null, _world.OrderLine(kept, _world.SalesItemId, 1m, 10m));
        _world.Orders.Links[leftover] = (saved.Id, InvoiceStatus.Draft);

        var again = await SaveAsync(saved.Id, _world.OrderLine(kept, _world.SalesItemId, 1m, 10m));

        again.IsSuccess.Should().BeTrue(Messages(again));
        _world.Orders.SyncCalls[^1].Release.Should().Equal(leftover);
        _world.Orders.Links.Keys.Should().Equal(kept);
    }

    [Fact]
    public async Task Ablauf_B2_Abgleich_gibt_Reste_an_Entwurf_und_definitiver_Rechnung_frei()
    {
        var draftPosition = Guid.NewGuid();
        var draftLeftover = Guid.NewGuid();
        var finalPosition = Guid.NewGuid();
        var finalLeftover = Guid.NewGuid();
        var draft = await _world.SaveAsync(null, _world.OrderLine(draftPosition, _world.SalesItemId, 1m, 10m));
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.OrderLine(finalPosition, _world.SalesItemId, 1m, 10m));
        _world.Orders.Links[draftLeftover] = (draft.Id, InvoiceStatus.Draft);
        _world.Orders.Links[finalLeftover] = (invoice.Id.Value, InvoiceStatus.Draft);
        _world.Orders.SyncCalls.Clear();

        var result = await ReconcileAsync();

        result.Should().Be(new ReconcileInvoiceLinksResult(2, 1, 0));
        _world.Orders.SyncCalls.Should().ContainEquivalentOf(new SyncCall(draft.Id, [draftPosition], [draftLeftover], InvoiceStatus.Draft));
        _world.Orders.SyncCalls.Should().ContainEquivalentOf(new SyncCall(invoice.Id.Value, [], [finalLeftover], InvoiceStatus.Draft));
        _world.Orders.Links.Keys.Should().BeEquivalentTo([draftPosition, finalPosition]);
    }

    // ---- ablauf B3: Wiederholung nach einer Storno-Gutschrift ---------------------------------

    [Fact]
    public async Task Ablauf_B3_Wiederholtes_Abschliessen_meldet_storniertes_nicht_erneut_als_fakturiert()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var source = await _world.SaveAndFinalizeAsync(null, _world.OrderLine(first, _world.SalesItemId, 1m, 10m), _world.OrderLine(second, _world.SalesItemId, 1m, 10m));
        var credit = await CreditNoteAsync(source);
        _world.Orders.CreditReleaseCalls.Should().ContainSingle().Which.PositionIds.Should().BeEquivalentTo([first, second]);
        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(credit.Id.Value, _world.DossierId, InvoiceStatus.Final, credit.Number) with { Kind = InvoiceKind.CreditNote });
        _world.Orders.MarkCalls.Clear();

        // Ein zweiter Reiter zeigt die Rechnung noch als Entwurf und schliesst sie «ab».
        var again = await _world.Finalizer.FinalizeAsync(source.Id.Value, 0, None);

        again.IsSuccess.Should().BeTrue();
        _world.Orders.MarkCalls.Should().BeEmpty("die Positionen sind durch die Gutschrift wieder fakturierbar");
        _world.Orders.Links.Should().BeEmpty();
    }

    [Fact]
    public async Task Ablauf_B3_Abgleich_findet_auch_aeltere_Gutschriften_einer_spaeten_Rechnung()
    {
        var credited = Guid.NewGuid();
        var kept = Guid.NewGuid();
        var source = await _world.SaveAndFinalizeAsync(null, _world.OrderLine(credited, _world.SalesItemId, 1m, 10m), _world.OrderLine(kept, _world.SalesItemId, 1m, 10m));
        var credit = await CreditNoteAsync(source, credited);
        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(source.Id.Value, _world.DossierId, InvoiceStatus.Final, source.Number));
        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(credit.Id.Value, _world.DossierId, InvoiceStatus.Final, credit.Number) with { Kind = InvoiceKind.CreditNote });
        _world.Orders.DraftReferences.Add(source.Id.Value);
        _world.Orders.MarkCalls.Clear();

        // 40 Tage später liegen Rechnung und Gutschrift ausserhalb des Zeitraums der Nachmeldung.
        _world.Clock.UtcNow = _world.Clock.UtcNow.AddDays(40);
        await ReconcileAsync();

        _world.Orders.MarkCalls.Should().ContainSingle().Which.Should().BeEquivalentTo(new MarkCall(source.Id.Value, [kept], InvoiceStatus.Final));
    }

    // ---- ablauf B4: Storno-Freigabe als eigener Aufruf ----------------------------------------

    [Fact]
    public async Task Ablauf_B4_Nur_die_Storno_Gutschrift_gibt_abgeschlossene_Positionen_frei()
    {
        var position = Guid.NewGuid();
        var source = await _world.SaveAndFinalizeAsync(null, _world.OrderLine(position, _world.SalesItemId, 1m, 10m));
        _world.Orders.Links[position].Should().Be((source.Id.Value, InvoiceStatus.Final));

        await CreditNoteAsync(source);

        _world.Orders.CreditReleaseCalls.Should().ContainSingle().Which.Should().BeEquivalentTo((source.Id.Value, new[] { position }));
        _world.Orders.Links.Should().BeEmpty();
    }

    // ---- ablauf B5: Ausnahmen der Nachmeldungen sind Warnungen --------------------------------

    [Fact]
    public async Task Ablauf_B5_Versionskonflikt_der_Nachmeldung_ist_eine_Warnung_die_Rechnung_bleibt_definitiv()
    {
        var saved = await _world.SaveAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));
        _world.Orders.MarkException = new ConcurrencyConflictException("OrderEntry", Guid.NewGuid());

        var result = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        result.IsSuccess.Should().BeTrue("die Nummer ist vergeben; die Nachmeldung holt der Abgleich nach");
        result.Value.Warnings.Should().Equal(InvoiceFinalizer.OrderFollowUpWarning);
        _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].Status.Should().Be(InvoiceStatus.Final);
    }

    [Fact]
    public async Task Ablauf_B5_Abgleich_zaehlt_eine_Ausnahme_als_gescheitert_und_laeuft_weiter()
    {
        await _world.SaveAndFinalizeAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));
        await _world.SaveAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));
        _world.Orders.MarkException = new ConcurrencyConflictException("OrderPosition", Guid.NewGuid());

        var result = await ReconcileAsync();

        result.Should().Be(new ReconcileInvoiceLinksResult(1, 0, 1), "der Entwurf wird trotz der Ausnahme abgeglichen");
    }

    // ---- ablauf B6: Abschliessen prüft die besetzten Positionen -------------------------------

    [Fact]
    public async Task Ablauf_B6_Abschliessen_lehnt_ab_wenn_eine_besetzte_Position_nicht_mehr_zur_Rechnung_gehoert()
    {
        var kept = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        var saved = await _world.SaveAsync(null, _world.OrderLine(kept, _world.SalesItemId, 1m, 10m), _world.OrderLine(deleted, _world.SalesItemId, 1m, 10m));
        _world.Orders.Links.Remove(deleted);

        var result = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be(InvoiceLinks.PositionsChangedRule);
        _world.Numbers.Committed.Should().Be(1256964, "keine Nummer verbraucht");
        _world.Orders.MarkCalls.Should().BeEmpty();
        _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].IsDraft.Should().BeTrue();
    }

    // ---- ablauf B7: Schonfrist im Abgleich ----------------------------------------------------

    [Fact]
    public async Task Ablauf_B7_Abgleich_gibt_Bezuege_erst_nach_der_Schonfrist_frei()
    {
        var fresh = Guid.NewGuid();
        var orphan = Guid.NewGuid();
        _world.Orders.DraftReferences.AddRange([fresh, orphan]);
        _world.Orders.FreshDraftReferences.Add(fresh);

        var result = await ReconcileAsync();

        result.Released.Should().Be(1);
        _world.Orders.ReleaseCalls.Should().Equal(orphan);
        _world.Orders.DraftReferenceCutoffs.Should().Equal(_world.Clock.UtcNow - ReconcileInvoiceLinksHandler.OrphanGracePeriod);
        ReconcileInvoiceLinksHandler.OrphanGracePeriod.Should().Be(TimeSpan.FromMinutes(10));
    }

    // ---- R-77 beim Anlegen, Dossier der Etappen und Positionen --------------------------------

    [Fact]
    public async Task R77_Anlegen_mit_Valutadatum_ohne_Recht_wird_abgelehnt()
    {
        var header = _world.Header() with { ValueDate = InvoiceWorld.Today.AddDays(10) };

        var denied = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, header, [_world.ManualLine(_world.SalesItemId, 1m, 10m)], []), None);
        _world.Organisation.CurrentUser = new InvoiceUser(_world.UserId, _world.DepartmentId, false, true);
        var allowed = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, header, [_world.ManualLine(_world.SalesItemId, 1m, 10m)], []), None);

        RuleOf(denied).Should().Be(InvoiceRuleNames.ValueDateLocked);
        _world.Repository.Added.Should().ContainSingle("nur der zweite Versuch mit Recht legt an");
        allowed.IsSuccess.Should().BeTrue(Messages(allowed));
    }

    [Fact]
    public async Task R77_Anlegen_ohne_Valutadatum_und_Gutschrift_mit_heutigem_Valutadatum_bleiben_erlaubt()
    {
        var source = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        var credit = await CreditNoteAsync(source);

        credit.ValueDate.Should().Be(InvoiceWorld.Today, "R-76");
        InvoiceDraftWriter.ChangesValueDate(null, _world.Header(), InvoiceWorld.Today).Should().BeFalse();
    }

    [Fact]
    public async Task Speichern_lehnt_Etappen_und_Positionen_eines_anderen_Dossiers_ab()
    {
        var foreign = Guid.NewGuid();
        _world.Orders.ForeignIds.Add(foreign);

        var result = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(null, null, _world.Header(), [_world.OrderLine(foreign, _world.SalesItemId, 1m, 10m)], []),
            None);

        RuleOf(result).Should().Be(InvoiceLinks.ScopeRule);
        _world.Orders.SyncCalls.Should().BeEmpty();
        _world.Orders.Links.Should().BeEmpty();
    }

    // ---- Hilfen ---------------------------------------------------------------------------------

    private InvoiceLineInput HoursLine(Guid itemId) => _world.ManualLine(itemId, 3m, 95m, factor: 8m) with
    {
        Origin = InvoiceLineOrigin.Feedback,
        OrderId = _world.OrderId,
        OrderNumber = 30000001,
        OrderTaskId = _world.TaskId,
        DocumentNumber = 1,
        Kind = PriceLineKind.Service,
        ServiceDate = InvoiceWorld.Today,
    };

    private Task<Result<InvoiceSavedDto>> SaveAsync(Guid id, params InvoiceLineInput[] lines) =>
        _world.Writer.SaveAsync(new InvoiceDraftRequest(id, 0, _world.Header(), lines, []), None);

    private InvoiceDraftWriter FailingWriter() =>
        new(_world.Repository, new FailingTransaction(), _world.Dossiers, _world.Finance, _world.Organisation, _world.Orders, _world.Composer, _world.User, _world.Clock, _world.Feedback);

    /// <summary>Storno-Gutschrift zur Rechnung, gespeichert und abgeschlossen; ohne Angabe mit allen Positionen.</summary>
    private async Task<InvoiceDocument> CreditNoteAsync(InvoiceDocument source, params Guid[] onlyPositions)
    {
        var (header, lines) = InvoiceProposalSupport.CreditNoteOf(source, _world.Settings, InvoiceWorld.Today);
        IReadOnlyList<InvoiceLineInput> chosen = onlyPositions.Length == 0
            ? lines
            : [.. lines.Where(line => line.OrderPositionId is { } position && onlyPositions.Contains(position))];
        var saved = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, header, chosen, []), None);
        saved.IsSuccess.Should().BeTrue(Messages(saved));
        var finalized = await _world.Finalizer.FinalizeAsync(saved.Value.Id, 0, None);
        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        return _world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)];
    }

    private async Task<ReconcileInvoiceLinksResult> ReconcileAsync()
    {
        _world.User.Granted.Add(InvoicePermissions.Administrator);
        var handler = new ReconcileInvoiceLinksHandler(_world.Repository, _world.ReadStore, _world.Orders, _world.Rent, _world.User, _world.Clock, _world.Feedback);
        var result = await handler.Handle(new ReconcileInvoiceLinks(), None);
        result.IsSuccess.Should().BeTrue(Messages(result));
        return result.Value;
    }

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Count > 0 && result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;

    private static string Messages(IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));

    /// <summary>Schritt 3 scheitert wie an einem Versionskonflikt: nichts gespeichert, alles verworfen.</summary>
    private sealed class FailingTransaction : IInvoiceFinalizeTransaction
    {
        public Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken ct) =>
            Task.FromResult(Result.Fail<T>(new ConflictError("Die Rechnung wurde inzwischen von jemand anderem geändert.")));
    }
}
