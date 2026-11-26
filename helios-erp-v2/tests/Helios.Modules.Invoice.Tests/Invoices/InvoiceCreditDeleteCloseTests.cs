using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>Gutschrift, Löschen, «Aufträge schliessen» (Entwurf 5.6; R-76, R-78, W-9).</summary>
public sealed class InvoiceCreditDeleteCloseTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private static string Rule(IResultBase result) => (string)result.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey];

    private GetCreditNoteProposalHandler CreditHandler() =>
        new(_world.Repository, _world.Composer, _world.Factory, _world.Settings, _world.User, _world.Clock);

    private DeleteInvoiceHandler DeleteHandler() => new(_world.Repository, _world.Orders, _world.User, _world.Clock);

    private CloseTasksWithoutInvoiceHandler CloseHandler() => new(_world.Repository, _world.Orders, _world.User, _world.Clock);

    private async Task<(InvoiceDocument Source, Guid Position)> FinalInvoiceAsync()
    {
        var position = Guid.NewGuid();
        var source = await _world.SaveAndFinalizeAsync(
            null,
            _world.OrderLine(position, _world.SalesItemId, 3m, 12.35m),
            _world.ManualLine(_world.ServiceItemId, 2m, 95m, factor: 3.5m, discount: 10m));
        return (source, position);
    }

    [Fact]
    public async Task F09_Neue_Kopie_ist_ein_Vorschlag_gespeichert_wird_erst_mit_Speichern()
    {
        var (source, position) = await FinalInvoiceAsync();
        var storedBefore = _world.Repository.Stored.Count;

        var result = await CreditHandler().Handle(new GetCreditNoteProposal(source.Id.Value), None);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        var dto = result.Value;
        dto.IsProposal.Should().BeTrue();
        dto.Id.Should().BeNull();
        dto.Header.Kind.Should().Be(InvoiceKind.CreditNote);
        dto.Header.SourceInvoiceId.Should().Be(source.Id.Value);
        dto.Header.PaymentTermNumber.Should().Be(8, "Zahlungskondition der Gutschrift ist eine Einstellung (R-76; F-14)");
        dto.Header.ValueDate.Should().Be(InvoiceWorld.Today);
        dto.Header.PaymentSlipKind.Should().Be(PaymentSlipKind.None);
        dto.Names.SourceInvoiceNumber.Should().Be(source.Number);

        // Positionen mit Konto, Satz und Beträgen unverändert und positiv, als Abschrift.
        dto.Lines.Should().HaveCount(2);
        dto.Lines.Should().OnlyContain(line => line.Id != null && line.GrossAmount > 0m && line.LedgerAccountNumber == "3400" && line.VatRatePercent == 8.1m);
        dto.Lines.Single(line => line.OrderPositionId == position).Origin.Should().Be(InvoiceLineOrigin.Copy);
        dto.Totals.GrossAmount.Should().Be(source.GrossAmount);

        _world.Repository.Stored.Should().HaveCount(storedBefore, "der Vorschlag wird nicht gespeichert; bricht der Benutzer ab, bleibt kein Entwurf zurück");
        _world.Orders.SyncCalls.Should().HaveCount(1, "nur das Speichern der ursprünglichen Rechnung hat den Auftrag berührt");
    }

    [Fact]
    public async Task F25_Gutschrift_besetzt_keine_Auftragsposition_und_ihr_Loeschen_gibt_keine_frei()
    {
        var (source, position) = await FinalInvoiceAsync();
        var proposal = (await CreditHandler().Handle(new GetCreditNoteProposal(source.Id.Value), None)).Value;
        var syncsBefore = _world.Orders.SyncCalls.Count;

        var saved = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, proposal.Header, proposal.Lines, []), None);

        saved.IsSuccess.Should().BeTrue(string.Join("; ", saved.Errors.Select(error => error.Message)));
        var credit = _world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)];
        credit.Kind.Should().Be(InvoiceKind.CreditNote);
        credit.SourceInvoiceId.Should().Be(source.Id.Value);
        credit.ReservedOrderPositionIds.Should().BeEmpty("der Bezug der Auftragsposition bleibt bei der ursprünglichen Rechnung");
        credit.Lines.Should().Contain(line => line.OrderPositionId == position && line.Origin == InvoiceLineOrigin.Copy);
        credit.GrossAmount.Should().Be(source.GrossAmount);
        _world.Orders.SyncCalls.Should().HaveCount(syncsBefore, "das Speichern der Gutschrift ändert den Auftrag nicht (R-76)");
        source.Journal.Should().Contain(entry => entry.Kind == InvoiceJournalKind.CreditNoteCreated);
        source.Status.Should().Be(InvoiceStatus.Final);

        // Löschen des Gutschrift-Entwurfs: Freigegeben wird nach Rechnung, also nichts von der ursprünglichen.
        var deleted = await DeleteHandler().Handle(new DeleteInvoice(credit.Id.Value, credit.Version), None);

        deleted.IsSuccess.Should().BeTrue();
        _world.Orders.ReleaseCalls.Should().Equal(credit.Id.Value);
        _world.Orders.SyncCalls.Should().HaveCount(syncsBefore);
    }

    [Fact]
    public async Task Definitive_Storno_Gutschrift_gibt_genau_die_Positionen_der_stornierten_Rechnung_frei()
    {
        // Reg. C-065 (vorläufig): Die Storno-Gutschrift macht die Auftragspositionen wieder fakturierbar.
        var (source, position) = await FinalInvoiceAsync();
        var proposal = (await CreditHandler().Handle(new GetCreditNoteProposal(source.Id.Value), None)).Value;
        var saved = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, proposal.Header, proposal.Lines, []), None);
        _world.Orders.SyncCalls.Clear();
        _world.Orders.MarkCalls.Clear();

        var finalized = await _world.Finalizer.FinalizeAsync(saved.Value.Id, 0, None);

        finalized.IsSuccess.Should().BeTrue(string.Join("; ", finalized.Errors.Select(error => error.Message)));
        var credit = _world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)];
        credit.PaymentReferenceType.Should().Be(PaymentReferenceType.None, "eine Gutschrift erhält keinen Zahlteil");
        credit.Number.Should().Be(source.Number + 1);
        _world.Orders.MarkCalls.Should().BeEmpty("die Gutschrift meldet keine Position als fakturiert");
        _world.Orders.SyncCalls.Should().ContainSingle();
        _world.Orders.SyncCalls[0].InvoiceId.Should().Be(source.Id.Value, "freigegeben wird, was an der stornierten Rechnung hängt");
        _world.Orders.SyncCalls[0].Reserve.Should().BeEmpty();
        _world.Orders.SyncCalls[0].Release.Should().BeEquivalentTo([position]);
    }

    [Fact]
    public async Task Gutschrift_nur_aus_definitiver_Rechnung_mit_Nummer()
    {
        var draft = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        var fromDraft = await CreditHandler().Handle(new GetCreditNoteProposal(draft.Id), None);
        var unknown = await CreditHandler().Handle(new GetCreditNoteProposal(Guid.NewGuid()), None);
        var savedWithDraftSource = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(null, null, _world.Header() with { Kind = InvoiceKind.CreditNote, SourceInvoiceId = draft.Id }, [], []),
            None);

        Rule(fromDraft).Should().Be(InvoiceRuleNames.CreditNoteSource);
        unknown.Errors[0].Should().BeOfType<NotFoundError>();
        Rule(savedWithDraftSource).Should().Be(InvoiceRuleNames.CreditNoteSource);
    }

    [Fact]
    public async Task Abschrift_ohne_Gutschrift_besetzt_die_Auftragsposition_wie_jede_Rechnung()
    {
        // Eine Rechnung kann sich nicht über «Abschrift» an der Vergabe der Auftragspositionen vorbeimogeln.
        var position = Guid.NewGuid();

        var saved = await _world.SaveAsync(null, _world.OrderLine(position, _world.SalesItemId, 1m, 10m) with { Origin = InvoiceLineOrigin.Copy });

        _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].ReservedOrderPositionIds.Should().Equal(position);
        _world.Orders.SyncCalls.Should().ContainSingle().Which.Reserve.Should().Equal(position);
    }

    [Fact]
    public async Task F11_Loeschen_gibt_genau_die_Positionen_dieser_Rechnung_frei()
    {
        var saved = await _world.SaveAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));
        var other = await _world.SaveAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));
        var invoice = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)];

        var result = await DeleteHandler().Handle(new DeleteInvoice(saved.Id, 0), None);

        result.IsSuccess.Should().BeTrue();
        _world.Orders.ReleaseCalls.Should().Equal(saved.Id);
        _world.Repository.Removed.Should().Equal(invoice.Id);
        _world.Repository.Stored.Should().ContainKey(InvoiceDocumentId.From(other.Id), "die andere Rechnung desselben Auftrags bleibt unberührt");
        invoice.Journal.Should().Contain(entry => entry.Kind == InvoiceJournalKind.Deleted);
    }

    [Fact]
    public async Task F10_Eine_definitive_Rechnung_laesst_sich_nicht_loeschen()
    {
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));

        var result = await DeleteHandler().Handle(new DeleteInvoice(invoice.Id.Value, invoice.Version), None);

        result.IsFailed.Should().BeTrue();
        Rule(result).Should().Be(InvoiceRuleNames.NotDeletable);
        _world.Orders.ReleaseCalls.Should().BeEmpty("die Auftragspositionen einer definitiven Rechnung bleiben fakturiert");
        _world.Repository.Stored.Should().ContainKey(invoice.Id);
    }

    [Fact]
    public async Task Loeschen_verlangt_Recht_und_Versionsmarke_und_bleibt_bestehen_wenn_der_Auftrag_ablehnt()
    {
        var saved = await _world.SaveAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));

        (await DeleteHandler().Handle(new DeleteInvoice(saved.Id, 3), None)).Errors[0].Should().BeOfType<ConflictError>();
        (await DeleteHandler().Handle(new DeleteInvoice(Guid.NewGuid(), 0), None)).Errors[0].Should().BeOfType<NotFoundError>();

        // Nachprüfung A-ablauf, offen 3: zuerst löschen und festschreiben, dann freigeben (Nachmeldung);
        // eine gescheiterte Freigabe holt der Abgleich (5.10 b) nach.
        _world.Orders.ReleaseResult = Result.Fail("Der Auftrag antwortet nicht.");
        (await DeleteHandler().Handle(new DeleteInvoice(saved.Id, 0), None)).IsSuccess.Should().BeTrue();
        _world.Repository.Removed.Should().Equal(InvoiceDocumentId.From(saved.Id));

        _world.User.Granted.Remove(InvoicePermissions.Delete);
        (await DeleteHandler().Handle(new DeleteInvoice(saved.Id, 0), None)).Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Auftraege_schliessen_markiert_die_Etappen_des_Dossiers_und_schreibt_das_Journal()
    {
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        _world.Orders.Tasks.Add(new BillableTask(_world.TaskId, _world.OrderId, 30000001, 1, InvoiceWorld.Today, [PriceLineKind.Sales], false));

        var foreign = await CloseHandler().Handle(new CloseTasksWithoutInvoice(invoice.Id.Value, [Guid.NewGuid()]), None);
        var empty = await CloseHandler().Handle(new CloseTasksWithoutInvoice(invoice.Id.Value, []), None);
        var closed = await CloseHandler().Handle(new CloseTasksWithoutInvoice(invoice.Id.Value, [_world.TaskId]), None);

        Rule(foreign).Should().Be(InvoiceRuleNames.CloseTasksOtherDossier);
        empty.IsFailed.Should().BeTrue();
        closed.IsSuccess.Should().BeTrue();
        _world.Orders.CloseCalls.Should().ContainSingle();
        _world.Orders.CloseCalls[0].InvoiceId.Should().Be(invoice.Id.Value);
        _world.Orders.CloseCalls[0].TaskIds.Should().Equal(_world.TaskId);
        invoice.Journal.Should().Contain(entry => entry.Kind == InvoiceJournalKind.ClosedTasks);
        invoice.Status.Should().Be(InvoiceStatus.Final);
    }
}
