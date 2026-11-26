using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Ledger;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Invoice.Tests.Nachzug;

/// <summary>
/// Nachbesserung N1 «Rechnung Kern» nach der Nachprüfung (offen 1 bis 6): Abgleich (b) über die Bezüge der
/// Ist-Zeilen, Ersteller eines übernommenen Entwurfs, lange Hausnummer im Zahlteil, Valutadatum über
/// Mitternacht, alle Seiten der gelöschten Entwürfe, Sperre je Mietkonto-Position. Jeder Test scheitert
/// ohne seine Berichtigung. Alle Namen und Beträge sind erfunden.
/// </summary>
public sealed class RechnungKernNachbesserungTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid Packer = Guid.Parse("0193a5c0-0000-7000-8000-00000000c0f2");

    private readonly InvoiceWorld _world = new();

    // ---- offen 1: Ist-Zeilen einer nie gespeicherten Rechnung nur mit Stunden -----------------------

    [Fact]
    public async Task Offen1_Abgleich_gibt_die_Ist_Zeilen_einer_nie_gespeicherten_Rechnung_nur_mit_Stunden_frei()
    {
        var ghost = Guid.NewGuid();
        var fresh = Guid.NewGuid();
        var draft = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        var ghostHours = new FeedbackFunction(_world.TaskId, Packer);
        var freshHours = new FeedbackFunction(Guid.NewGuid(), Packer);
        var draftHours = new FeedbackFunction(Guid.NewGuid(), Packer);
        _world.Feedback.Invoiced[ghostHours] = (ghost, InvoiceStatus.Draft);
        _world.Feedback.Invoiced[freshHours] = (fresh, InvoiceStatus.Draft);
        _world.Feedback.ModifiedAt[freshHours] = _world.Clock.UtcNow.AddMinutes(-1);
        _world.Feedback.Invoiced[draftHours] = (draft.Id, InvoiceStatus.Draft);
        var feedback = new HourReferencesFeedback(_world.Feedback);
        var repository = new DeletedDraftsRepository(_world.Repository);

        var result = await ReconcileAsync(repository, feedback);

        _world.Orders.DraftReferences.Should().BeEmpty("die Rechnung hatte keine Auftragsposition und wurde nie gespeichert");
        _world.Feedback.ReleaseCalls.Should().Contain(call => call.InvoiceId == ghost && call.Functions == null);
        _world.Feedback.ReleaseCalls.Select(call => call.InvoiceId).Should().NotContain(fresh, "in der Schonfrist gehört sie womöglich zu einem laufenden Speichern");
        _world.Feedback.Invoiced.Should().NotContainKey(ghostHours).And.ContainKey(freshHours);
        _world.Feedback.ReleaseCalls.Should().NotContain(call => call.InvoiceId == draft.Id && call.Functions == null, "ein Bezug auf einen gespeicherten Entwurf ist nicht verwaist; (c) gleicht ihn ab");
        feedback.Cutoffs.Should().ContainSingle().Which.Should().Be(_world.Clock.UtcNow - ReconcileInvoiceLinksHandler.OrphanGracePeriod);
        repository.Calls.Should().BeEmpty("nennt die Rückmeldung die Bezüge, entfällt die Suche über die gelöschten Entwürfe");
        result.Released.Should().BeGreaterThanOrEqualTo(1);
    }

    // ---- offen 2: Ersteller eines übernommenen Entwurfs -------------------------------------------

    [Fact]
    public async Task Offen2_Ein_uebernommener_Entwurf_ohne_Journal_angelegt_nennt_den_Abschliessenden_als_Ersteller()
    {
        var finisherId = Guid.NewGuid();
        _world.Organisation.Users.Add(new InvoiceUserContact(finisherId, "Abschluss Muster", "Buchhaltung", "000 000 00 01", "ab@example.test", false, 88));
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        var stored = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)];
        var legacy = InvoiceDocument.ImportLegacy(new InvoiceLegacyData
        {
            Id = InvoiceDocumentId.New(),
            LegacyId = 7003,
            Status = InvoiceStatus.Draft,
            Header = stored.ToHeaderData(),
            Lines = [.. stored.Lines.Select(line => new InvoiceLegacyLineData { Line = line.ToData() })],
        });
        _world.Repository.Stored.Remove(stored.Id);
        _world.Repository.Stored[legacy.Id] = legacy;
        legacy.Journal.Should().NotContain(entry => entry.Kind == InvoiceJournalKind.Created, "die Übernahme schreibt kein «angelegt»");
        var finisher = new FakeUser(finisherId, InvoicePermissions.View, InvoicePermissions.Edit);

        var finalized = await FinalizerAs(finisher).FinalizeAsync(legacy.Id.Value, null, None);

        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        var debtor = _world.Repository.Stored[legacy.Id].DebtorSnapshot!;
        debtor.CreatorLedgerNumber.Should().Be(88, "ohne Ersteller gilt der abschliessende Benutzer (bisher CreatedBy = 0 in der Übergabe)");
        debtor.FinalizerLedgerNumber.Should().Be(88);
    }

    [Fact]
    public async Task Offen2_Ein_bekannter_Ersteller_ohne_Abacus_Nummer_wird_nicht_ersetzt()
    {
        var parties = new InvoiceLedgerParties(null, 88, null, null);
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        var journal = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].Journal;
        journal.Should().Contain(entry => entry.Kind == InvoiceJournalKind.Created);

        InvoiceFinalizer.WithCreatorFallback(parties, journal).CreatorLedgerNumber.Should().BeNull("der Ersteller ist bekannt, nur ohne Nummer");
        InvoiceFinalizer.WithCreatorFallback(parties, []).CreatorLedgerNumber.Should().Be(88);
        InvoiceFinalizer.WithCreatorFallback(parties with { CreatorLedgerNumber = 77 }, []).CreatorLedgerNumber.Should().Be(77);
    }

    // ---- offen 3: Hausnummer über 16 Zeichen --------------------------------------------------------

    [Fact]
    public async Task Offen3_Eine_Hausnummer_ueber_16_Zeichen_steht_in_der_Strasse_und_das_Abschliessen_gelingt()
    {
        _world.Addresses.Items.Clear();
        _world.Addresses.Items.Add(new InvoiceAddress(
            _world.AddressId, 4711, "Muster AG", ["Muster AG", "Industriestrasse Halle 12 Eingang Süd", "9999 Musterhausen"], "Industriestrasse Halle 12 Eingang Süd", "9999", "Musterhausen", "CH", "de", "rechnung@example.test", true, false, [])
        {
            Street = "Industriestrasse",
            HouseNumber = "Halle 12 Eingang Süd",
        });

        var invoice = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        invoice.DebtorSnapshot!.Street.Should().Be("Industriestrasse Halle 12 Eingang Süd", "der Zahlteil erlaubt 16 Zeichen, das Adressmodul 30");
        invoice.DebtorSnapshot.HouseNumber.Should().BeEmpty();
        var sixteen = new InvoiceAddress(Guid.NewGuid(), 1, "A", [], string.Empty, "9999", "Musterhausen", "CH", "de", string.Empty, true, false, []) { Street = "Weg", HouseNumber = "1234567890123456" };
        InvoiceFinalizer.StreetOf(sixteen).Should().Be(("Weg", "1234567890123456"), "16 Zeichen bleiben im eigenen Feld");
    }

    // ---- offen 4: Valutadatum über Mitternacht -----------------------------------------------------

    [Fact]
    public async Task Offen4_Ein_Vorschlag_von_gestern_laesst_sich_heute_ohne_Kennzeichen_speichern()
    {
        _world.Clock.Today = InvoiceWorld.Today.AddDays(-1);
        var handler = new GetInvoiceProposalWithoutOrderHandler(
            _world.Customers,
            _world.Items,
            _world.Organisation,
            _world.Proposer,
            _world.Composer,
            _world.Factory,
            _world.Settings,
            _world.User,
            _world.Clock);
        var proposal = await handler.Handle(new GetInvoiceProposalWithoutOrder(_world.DepartmentId, _world.BranchId, _world.CustomerId, InvoiceKind.Invoice, null), None);
        proposal.IsSuccess.Should().BeTrue(Messages(proposal));
        _world.Clock.Today = InvoiceWorld.Today;

        var header = proposal.Value.Header with { DossierId = _world.DossierId, VatCodeId = _world.VatId };
        var saved = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, header, [_world.ManualLine(_world.SalesItemId, 1m, 10m)], []), None);

        saved.IsSuccess.Should().BeTrue(Messages(saved));
        var stored = _world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)];
        stored.ValueDate.Should().Be(InvoiceWorld.Today.AddDays(-1), "das gesperrte Feld zeigte das Datum des Vorschlags");

        // Am gespeicherten Entwurf gilt weiter der gespeicherte Stand: Ändern bleibt gesperrt.
        var changed = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(saved.Value.Id, saved.Value.Version, header with { ValueDate = InvoiceWorld.Today }, [_world.ManualLine(_world.SalesItemId, 1m, 10m)], []),
            None);
        RuleOf(changed).Should().Be(InvoiceRuleNames.ValueDateLocked);
    }

    // ---- offen 5: alle Seiten der gelöschten Entwürfe ----------------------------------------------

    [Fact]
    public async Task Offen5_Der_Abgleich_liest_alle_Seiten_der_geloeschten_Entwuerfe()
    {
        var repository = new DeletedDraftsRepository(_world.Repository);
        repository.Deleted.AddRange(Enumerable.Range(0, ReconcileInvoiceLinksHandler.DeletedDraftPageSize).Select(_ => InvoiceDocumentId.New()));
        var newest = Guid.NewGuid();
        repository.Deleted.Add(InvoiceDocumentId.From(newest));
        var hours = new FeedbackFunction(_world.TaskId, Packer);
        _world.Feedback.Invoiced[hours] = (newest, InvoiceStatus.Draft);

        var result = await ReconcileAsync(repository, _world.Feedback);

        repository.Calls.Select(call => call.Skip).Should().Equal(0, ReconcileInvoiceLinksHandler.DeletedDraftPageSize);
        _world.Feedback.ReleaseCalls.Should().ContainSingle().Which.InvoiceId.Should().Be(newest, "bisher las jeder Lauf nur die ältesten 1000");
        _world.Feedback.Invoiced.Should().BeEmpty();
        result.Released.Should().Be(1);
    }

    [Fact]
    public async Task Offen5_Eine_Seite_ohne_neue_Id_beendet_das_Lesen()
    {
        var repository = new RepeatingDeletedDraftsRepository(_world.Repository, ReconcileInvoiceLinksHandler.DeletedDraftPageSize);

        var result = await ReconcileAsync(repository, _world.Feedback);

        repository.Calls.Should().Be(2, "eine Umsetzung, die die Stelle übergeht, führt nicht zu einer Endlosschleife");
        result.Failed.Should().Be(0);
    }

    // ---- offen 6: Sperre je Mietkonto-Position ------------------------------------------------------

    [Fact]
    public void Offen6_Zwei_Anfragen_auf_dieselbe_Mietkonto_Position_mit_verschiedener_Auftrags_Id_sperren_gemeinsam()
    {
        var rentLine = Guid.NewGuid();
        var otherOrder = Guid.NewGuid();
        var period = new InvoiceLinePeriodData { OrderId = _world.OrderId, RentAccountLineId = rentLine, DateFrom = new DateOnly(2026, 10, 1), DateTo = new DateOnly(2026, 10, 31) };
        var withPeriodOrder = new InvoiceLineData { Sequence = 1, OrderId = _world.OrderId };
        var withLineOrder = new InvoiceLineData { Sequence = 1, OrderId = otherOrder };

        var first = InvoiceLinks.RentLockIds([(withPeriodOrder, period)]);
        var second = InvoiceLinks.RentLockIds([(withLineOrder, period with { OrderId = null })]);

        first.Should().BeEquivalentTo(new[] { _world.OrderId, rentLine });
        second.Should().BeEquivalentTo(new[] { otherOrder, rentLine });
        first.Intersect(second).Should().Equal(new[] { rentLine }, "geprüft wird je Mietkonto-Position; beide reihen sich an ihr");
        InvoiceLinks.RentLockIds([(new InvoiceLineData { Sequence = 1 }, period with { OrderId = null })]).Should().Equal(rentLine);
    }

    // ---- Hilfen ------------------------------------------------------------------------------------

    private InvoiceFinalizer FinalizerAs(FakeUser user) => new(
        _world.Repository,
        _world.Transaction,
        _world.Numbers,
        new InvoiceAccessGuard(user, _world.Dossiers, _world.Customers),
        _world.Dossiers,
        _world.Addresses,
        _world.Finance,
        _world.Organisation,
        _world.Orders,
        _world.Rent,
        _world.Composer,
        _world.Settings,
        user,
        _world.Clock,
        NullLogger<InvoiceFinalizer>.Instance,
        _world.PdfArchive,
        _world.Feedback,
        _world.ReadStore);

    private async Task<ReconcileInvoiceLinksResult> ReconcileAsync(IInvoiceRepository repository, IInvoiceFeedbackSource feedback)
    {
        _world.User.Granted.Add(InvoicePermissions.Administrator);
        var handler = new ReconcileInvoiceLinksHandler(repository, _world.ReadStore, _world.Orders, _world.Rent, _world.User, _world.Clock, feedback);
        var result = await handler.Handle(new ReconcileInvoiceLinks(), None);
        result.IsSuccess.Should().BeTrue(Messages(result));
        return result.Value;
    }

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Count > 0 && result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;

    private static string Messages(IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}

/// <summary>
/// Rückmeldung der Welt, die die Bezüge ihrer Ist-Zeilen im Status 35 nennt (wie die künftige Abfrage im
/// Modul Auftrag): je Rechnung, wenn alle ihre Ist-Zeilen vor der Schonfrist zuletzt geändert wurden.
/// </summary>
internal sealed class HourReferencesFeedback(FakeFeedback inner) : IInvoiceFeedbackSource
{
    public List<DateTimeOffset> Cutoffs { get; } = [];

    public bool IsAvailable => inner.IsAvailable;

    public Task<IReadOnlyList<Guid>?> ListDraftInvoiceReferencesAsync(DateTimeOffset modifiedBefore, CancellationToken cancellationToken)
    {
        Cutoffs.Add(modifiedBefore);
        IReadOnlyList<Guid> ids =
        [
            .. inner.Invoiced
                .Where(entry => entry.Value.Status == InvoiceStatus.Draft)
                .GroupBy(entry => entry.Value.InvoiceId)
                .Where(group => group.All(entry => !(inner.ModifiedAt.TryGetValue(entry.Key, out var at) && at >= modifiedBefore)))
                .Select(group => group.Key),
        ];
        return Task.FromResult<IReadOnlyList<Guid>?>(ids);
    }

    public Task<IReadOnlyList<FeedbackLine>> GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken) =>
        inner.GetServiceLinesAsync(taskIds, forInvoiceId, cancellationToken);

    public Task<IReadOnlyList<FeedbackFunctionItem>> ListFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken) =>
        inner.ListFunctionItemsAsync(taskIds, forInvoiceId, cancellationToken);

    public Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        inner.ListInvoicedFunctionsAsync(invoiceId, cancellationToken);

    public Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, DateTimeOffset modifiedBefore, CancellationToken cancellationToken) =>
        inner.ListInvoicedFunctionsAsync(invoiceId, modifiedBefore, cancellationToken);

    public Task<IReadOnlyList<FeedbackFunctionItem>> ListTakenFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? exceptInvoiceId, CancellationToken cancellationToken) =>
        inner.ListTakenFunctionItemsAsync(taskIds, exceptInvoiceId, cancellationToken);

    public Task<Result> MarkInvoicedAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction> functions, int status, CancellationToken cancellationToken) =>
        inner.MarkInvoicedAsync(invoiceId, functions, status, cancellationToken);

    public Task<Result> ReleaseAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction>? functions, CancellationToken cancellationToken) =>
        inner.ReleaseAsync(invoiceId, functions, cancellationToken);
}

/// <summary>Eine fehlerhafte Umsetzung, die die Stelle übergeht und immer dieselbe volle Seite liefert.</summary>
internal sealed class RepeatingDeletedDraftsRepository(FakeRepository inner, int pageSize) : IInvoiceRepository
{
    private readonly IReadOnlyList<InvoiceDocumentId> _page = [.. Enumerable.Range(0, pageSize).Select(_ => InvoiceDocumentId.New())];

    public int Calls { get; private set; }

    public Task<IReadOnlyList<InvoiceDocumentId>> ListDeletedDraftIdsAsync(DateTimeOffset deletedFrom, DateTimeOffset deletedBefore, int skip, int limit, CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult(_page);
    }

    public Task<InvoiceDocument?> GetByIdAsync(InvoiceDocumentId id, CancellationToken cancellationToken = default) => inner.GetByIdAsync(id, cancellationToken);

    public Task AddAsync(InvoiceDocument entity, CancellationToken cancellationToken = default) => inner.AddAsync(entity, cancellationToken);

    public void Update(InvoiceDocument entity) => inner.Update(entity);

    public void Remove(InvoiceDocument entity) => inner.Remove(entity);

    public Task<bool> ExistsAsync(InvoiceDocumentId id, CancellationToken cancellationToken = default) => inner.ExistsAsync(id, cancellationToken);

    public Task<InvoiceDocument?> GetWithLinesAsync(InvoiceDocumentId id, CancellationToken ct = default) => inner.GetWithLinesAsync(id, ct);

    public Task<IReadOnlyList<InvoiceDocument>> ListDraftsAsync(CancellationToken ct = default) => inner.ListDraftsAsync(ct);

    public Task<IReadOnlyList<InvoiceDocument>> ListFinalizedSinceAsync(DateTimeOffset since, CancellationToken ct = default) => inner.ListFinalizedSinceAsync(since, ct);

    public Task<IReadOnlyList<InvoiceDocument>> ListWithLinesAsync(IReadOnlyCollection<InvoiceDocumentId> ids, CancellationToken ct = default) => inner.ListWithLinesAsync(ids, ct);

    public Task<IReadOnlyList<InvoiceJournalEntry>> ListJournalAsync(InvoiceDocumentId id, CancellationToken ct = default) => inner.ListJournalAsync(id, ct);

    public Task<InvoiceDocument?> FindByLegacyIdAsync(int legacyId, CancellationToken ct = default) => inner.FindByLegacyIdAsync(legacyId, ct);
}
