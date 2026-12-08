using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Invoice.Tests.Nachzug;

/// <summary>
/// Nachzug N1 «Rechnung Kern»: Valutadatum heute ohne Kennzeichen (B-rechnen offen 1), Momentaufnahmen
/// der Übernahme und Parteien der Übergabe (E-uebernahme), Strasse und Hausnummer getrennt
/// (C-zahlteil fixup 3), Vermerk der geschätzten Anrechnung (E fixup B3), Abgleich (b) für Rechnungen nur
/// mit Stunden (A fixup offen 3) und Sperre mit Prüfung der Mietperioden beim Speichern (D fixup offen 1).
/// Jeder Test scheitert ohne seine Berichtigung. Alle Namen und Beträge sind erfunden.
/// </summary>
public sealed class RechnungKernNachzugTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid Packer = Guid.Parse("0193a5c0-0000-7000-8000-00000000c0f1");

    private readonly InvoiceWorld _world = new();

    // ---- Punkt 1: Valutadatum heute ohne Kennzeichen -------------------------------------------------

    [Theory]
    [InlineData(InvoiceKind.Invoice)]
    [InlineData(InvoiceKind.CreditNote)]
    public async Task Punkt1_Vorschlag_ohne_Auftrag_ohne_Kennzeichen_laesst_sich_mit_dem_Tagesdatum_speichern(InvoiceKind kind)
    {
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
        var proposal = await handler.Handle(new GetInvoiceProposalWithoutOrder(_world.DepartmentId, _world.BranchId, _world.CustomerId, kind, null), None);
        proposal.IsSuccess.Should().BeTrue(Messages(proposal));
        proposal.Value.Header.ValueDate.Should().Be(InvoiceWorld.Today, "das gesperrte Feld übergibt das Tagesdatum (IM:195-199, XI:74)");

        // Die Maske sendet den Kopf des Vorschlags mit dem eingetragenen Gutschrifts-Dossier und MwSt.-Code zurück.
        var header = proposal.Value.Header with { DossierId = _world.DossierId, VatCodeId = _world.VatId };
        var saved = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, header, [_world.ManualLine(_world.SalesItemId, 1m, 10m)], []), None);

        saved.IsSuccess.Should().BeTrue(Messages(saved));
        _world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)].ValueDate.Should().Be(InvoiceWorld.Today);
    }

    [Fact]
    public async Task Punkt1_Ein_anderes_Valutadatum_bleibt_ohne_Kennzeichen_gesperrt()
    {
        // Der Vortag gilt seit der Nachbesserung N1 (offen 4) beim Anlegen als Vorgabe; zwei Tage nicht.
        var header = _world.Header() with { ValueDate = InvoiceWorld.Today.AddDays(-2) };

        var denied = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, header, [_world.ManualLine(_world.SalesItemId, 1m, 10m)], []), None);

        RuleOf(denied).Should().Be(InvoiceRuleNames.ValueDateLocked);
        InvoiceDraftWriter.ChangesValueDate(null, _world.Header() with { ValueDate = InvoiceWorld.Today }, InvoiceWorld.Today).Should().BeFalse();
        InvoiceDraftWriter.ChangesValueDate(null, _world.Header(), InvoiceWorld.Today).Should().BeFalse("R-08: leer");
    }

    // ---- Punkt 2: Übernahme der Momentaufnahmen, Parteien der Übergabe ---------------------------------

    [Fact]
    public void Punkt2_Die_Uebernahme_behaelt_die_Momentaufnahmen_einer_definitiven_Rechnung_nicht_eines_Entwurfs()
    {
        var debtor = new InvoiceDebtorSnapshot { CustomerNumber = 20000001, CustomerName = "Muster AG", Street = "Beispielweg", HouseNumber = "1" };
        var payment = new InvoicePaymentSnapshot { CreditorName = "Muster Transporte AG", CurrencyIsoCode = "CHF" };

        var final = InvoiceDocument.ImportLegacy(new InvoiceLegacyData { LegacyId = 7001, Number = 1200001, Status = InvoiceStatus.Final, DebtorSnapshot = debtor, PaymentSnapshot = payment });
        var draft = InvoiceDocument.ImportLegacy(new InvoiceLegacyData { LegacyId = 7002, Number = null, Status = InvoiceStatus.Draft, DebtorSnapshot = debtor, PaymentSnapshot = payment });

        final.DebtorSnapshot.Should().Be(debtor);
        final.PaymentSnapshot.Should().Be(payment);
        draft.DebtorSnapshot.Should().BeNull("ein Entwurf erhält die Momentaufnahmen erst beim Abschliessen");
        draft.PaymentSnapshot.Should().BeNull();
    }

    [Fact]
    public async Task Punkt2_Abschliessen_nennt_den_Ersteller_des_Entwurfs_und_den_abschliessenden_Benutzer()
    {
        var finisherId = Guid.NewGuid();
        _world.Organisation.Users.Add(new InvoiceUserContact(finisherId, "Abschluss Muster", "Buchhaltung", "000 000 00 01", "ab@example.test", false, 88));
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        var finisher = new FakeUser(finisherId, InvoicePermissions.View, InvoicePermissions.Edit);

        var finalized = await FinalizerAs(finisher).FinalizeAsync(saved.Id, 0, None);

        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        var debtor = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].DebtorSnapshot!;
        debtor.CreatorLedgerNumber.Should().Be(77, "CreatedBy ist der Ersteller des Entwurfs (Journal «angelegt», intCreatedBy)");
        debtor.FinalizerLedgerNumber.Should().Be(88, "ModifiedBy ist der abschliessende Benutzer (intUpdatedBy)");
    }

    // ---- Punkt 3: Strasse und Hausnummer getrennt ----------------------------------------------------

    [Fact]
    public async Task Punkt3_Abschliessen_nimmt_Strasse_und_Hausnummer_aus_den_Feldern_der_Adresse()
    {
        _world.Addresses.Items.Clear();
        _world.Addresses.Items.Add(new InvoiceAddress(
            _world.AddressId, 4711, "Muster AG", ["Muster AG", "Rue du Lac 3 bis", "9999 Musterhausen"], "Rue du Lac 3 bis", "9999", "Musterhausen", "CH", "de", "rechnung@example.test", true, false, [])
        {
            Street = "Rue du Lac",
            HouseNumber = "3 bis",
        });

        var invoice = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        invoice.DebtorSnapshot!.Street.Should().Be("Rue du Lac", "das Abtrennen hielte «3 bis» für einen Teil der Strasse");
        invoice.DebtorSnapshot.HouseNumber.Should().Be("3 bis");
    }

    [Fact]
    public void Punkt3_Nur_ohne_getrennte_Felder_wird_die_Hausnummer_abgetrennt()
    {
        var oneLine = new InvoiceAddress(Guid.NewGuid(), 1, "A", [], "Beispielweg 12a", "9999", "Musterhausen", "CH", "de", string.Empty, true, false, []);

        InvoiceFinalizer.StreetOf(oneLine).Should().Be(("Beispielweg", "12a"));
        InvoiceFinalizer.StreetOf(oneLine with { Street = "Route 66", HouseNumber = string.Empty }).Should().Be(("Route 66", string.Empty));
        InvoiceFinalizer.StreetOf(null).Should().Be((string.Empty, string.Empty));
    }

    // ---- Punkt 5: Vermerk der geschätzten Anrechnung -------------------------------------------------

    [Fact]
    public async Task Punkt5_Der_Dialog_Akonto_erfaehrt_welche_Anrechnung_im_Altsystem_geschaetzt_ist()
    {
        var legacy = Guid.NewGuid();
        var own = Guid.NewGuid();
        _world.ReadStore.Advances.Add(new AdvanceInvoiceRow(legacy, 1100001, InvoiceWorld.Today.AddYears(-1), _world.ChfId, 500m, 500m, 200m, 200m, IsLegacy: true));
        _world.ReadStore.Advances.Add(new AdvanceInvoiceRow(own, 1256001, InvoiceWorld.Today.AddDays(-20), _world.ChfId, 500m, 500m, 0m, 0m));

        var rows = await new ListAdvanceInvoicesHandler(_world.ReadStore, _world.User).Handle(new ListAdvanceInvoices(_world.DossierId, _world.CustomerId, null), None);

        rows.IsSuccess.Should().BeTrue(Messages(rows));
        rows.Value.Single(row => row.InvoiceId == legacy).IsLegacy.Should().BeTrue();
        rows.Value.Single(row => row.InvoiceId == own).IsLegacy.Should().BeFalse();
    }

    // ---- Punkt 6: Abgleich (b) für Rechnungen nur mit Stunden ----------------------------------------

    [Fact]
    public async Task Punkt6_Abgleich_gibt_die_Ist_Zeilen_eines_geloeschten_Entwurfs_nur_mit_Stunden_frei()
    {
        var deleted = Guid.NewGuid();
        var packerHours = new FeedbackFunction(_world.TaskId, Packer);
        _world.Feedback.Invoiced[packerHours] = (deleted, InvoiceStatus.Draft);
        var repository = new DeletedDraftsRepository(_world.Repository);
        repository.Deleted.Add(InvoiceDocumentId.From(deleted));

        var result = await ReconcileAsync(repository);

        _world.Orders.DraftReferences.Should().BeEmpty("die Rechnung hatte keine Auftragsposition; (b) fand sie bisher nicht");
        _world.Feedback.ReleaseCalls.Should().ContainSingle().Which.InvoiceId.Should().Be(deleted);
        _world.Feedback.Invoiced.Should().BeEmpty();
        result.Released.Should().Be(1);
        repository.Calls.Should().ContainSingle().Which.Should().Be((
            _world.Clock.UtcNow - ReconcileInvoiceLinksHandler.FollowUpWindow,
            _world.Clock.UtcNow - ReconcileInvoiceLinksHandler.OrphanGracePeriod,
            0,
            ReconcileInvoiceLinksHandler.DeletedDraftPageSize));
    }

    [Fact]
    public async Task Punkt6_Ohne_Ist_Zeilen_oder_in_der_Schonfrist_gibt_der_Abgleich_nichts_frei()
    {
        var clean = Guid.NewGuid();
        var fresh = Guid.NewGuid();
        var packerHours = new FeedbackFunction(_world.TaskId, Packer);
        _world.Feedback.Invoiced[packerHours] = (fresh, InvoiceStatus.Draft);
        _world.Feedback.ModifiedAt[packerHours] = _world.Clock.UtcNow.AddMinutes(-1);
        var repository = new DeletedDraftsRepository(_world.Repository);
        repository.Deleted.AddRange([InvoiceDocumentId.From(clean), InvoiceDocumentId.From(fresh)]);

        var result = await ReconcileAsync(repository);

        _world.Feedback.ReleaseCalls.Should().BeEmpty("ohne Ist-Zeilen kein Schreibaufruf; eben geänderte gehören womöglich zu einem laufenden Löschen");
        result.Released.Should().Be(0);
        result.Failed.Should().Be(0);
    }

    // ---- Punkt 7: Sperre je Auftrag und Prüfung der Mietperioden beim Speichern -----------------------

    [Fact]
    public async Task Punkt7_Speichern_lehnt_Mietperioden_einer_anderen_Rechnung_vor_dem_ersten_fremden_Schreibaufruf_ab()
    {
        var (rentItem, rentLine) = RentSetup();
        var guard = new FakeSaveGuard(_world.Repository);
        var first = await WriterWith(guard).SaveAsync(Request(RentLine(rentItem, rentLine, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31))), None);
        first.IsSuccess.Should().BeTrue(Messages(first));
        var syncsBefore = _world.Orders.SyncCalls.Count;

        var second = await WriterWith(guard).SaveAsync(Request(RentLine(rentItem, rentLine, new DateOnly(2026, 10, 15), new DateOnly(2026, 11, 14))), None);

        RuleOf(second).Should().Be(InvoiceLinks.RentPeriodBilledRule);
        second.Errors[0].Message.Should().StartWith("Position 1:").And.Contain("15.10.2026").And.Contain("Rechnungsentwurf");
        second.Errors[0].Metadata[InvoiceLinks.LineSequencesMetadataKey].Should().BeEquivalentTo(new[] { 1 });
        _world.Orders.SyncCalls.Should().HaveCount(syncsBefore, "abgelehnt wird vor dem Besetzen im Auftrag");
        _world.Repository.Added.Should().ContainSingle();
    }

    [Fact]
    public async Task Punkt7_Unter_der_Sperre_erkennt_das_Speichern_einen_gleichzeitig_gespeicherten_Lauf()
    {
        var (rentItem, rentLine) = RentSetup();
        var guard = new FakeSaveGuard(_world.Repository);
        var concurrent = Guid.NewGuid();

        // Der andere Lauf schreibt seine Rechnung fest, während dieses Speichern Schritt 2 ausführt: Die
        // Prüfung vor dem Besetzen sieht sie noch nicht, die Prüfung unter der Sperre schon.
        guard.VisibleFromCall = 2;
        guard.LateRows.Add(new BilledRentPeriodRow(concurrent, null, rentLine, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));

        var result = await WriterWith(guard).SaveAsync(Request(RentLine(rentItem, rentLine, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31))), None);

        RuleOf(result).Should().Be(InvoiceLinks.RentPeriodBilledRule);
        guard.Events.Should().Equal("list", "lock", "list");
        guard.Locks.Should().ContainSingle().Which.Should().BeEquivalentTo(new[] { _world.OrderId, rentLine });
        _world.Repository.Added.Should().BeEmpty("die Transaktion wird zurückgenommen");
        _world.Transaction.Rollbacks.Should().Be(1);
    }

    [Fact]
    public async Task Punkt7_Ein_Entwurf_mit_seinen_eigenen_Perioden_und_eine_Gutschrift_bleiben_speicherbar()
    {
        var (rentItem, rentLine) = RentSetup();
        var guard = new FakeSaveGuard(_world.Repository);
        var line = RentLine(rentItem, rentLine, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));
        var first = await WriterWith(guard).SaveAsync(Request(line), None);
        first.IsSuccess.Should().BeTrue(Messages(first));

        var again = await WriterWith(guard).SaveAsync(new InvoiceDraftRequest(first.Value.Id, first.Value.Version, _world.Header(), [line], []), None);

        again.IsSuccess.Should().BeTrue(Messages(again));
        guard.Locks.Should().HaveCount(2).And.AllSatisfy(ids => ids.Should().BeEquivalentTo(new[] { _world.OrderId, rentLine }));
        var stored = _world.Repository.Stored[InvoiceDocumentId.From(first.Value.Id)];
        InvoiceLinks.RentPeriods(InvoiceKind.CreditNote, [.. stored.Lines.Select(entry => entry.ToData())]).Should().BeEmpty("die Gutschrift trägt die Perioden ihrer Rechnung als Abschrift");
        InvoiceLinks.RentPeriods(InvoiceKind.Invoice, [.. stored.Lines.Select(entry => entry.ToData() with { Origin = InvoiceLineOrigin.Copy })]).Should().BeEmpty();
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

    private InvoiceDraftWriter WriterWith(IInvoiceSaveGuard guard) =>
        new(_world.Repository, _world.Transaction, _world.Dossiers, _world.Finance, _world.Organisation, _world.Orders, _world.Composer, _world.User, _world.Clock, _world.Feedback, null, guard);

    private (Guid Item, Guid RentLine) RentSetup()
    {
        var rentItem = Guid.NewGuid();
        _world.Items.Items.Add(new InvoiceItem(rentItem, "5000", "Miete Kiste", 1, PriceLineKind.Rent, _world.AccountId, true, false, false, false, true));
        return (rentItem, Guid.NewGuid());
    }

    private InvoiceLineInput RentLine(Guid rentItem, Guid rentLine, DateOnly from, DateOnly to) =>
        _world.ManualLine(rentItem, 10m, 2m, factor: 1m) with
        {
            Origin = InvoiceLineOrigin.RentAccount,
            DateFrom = from,
            DateTo = to,
            Periods = [new InvoiceLinePeriodInput(null, _world.OrderId, rentItem, rentLine, 1m, 10m, from, to, false)],
        };

    private InvoiceDraftRequest Request(InvoiceLineInput line) => new(null, null, _world.Header(), [line], []);

    private async Task<ReconcileInvoiceLinksResult> ReconcileAsync(IInvoiceRepository repository)
    {
        _world.User.Granted.Add(InvoicePermissions.Administrator);
        var handler = new ReconcileInvoiceLinksHandler(repository, _world.ReadStore, _world.Orders, _world.Rent, _world.User, _world.Clock, _world.Feedback);
        var result = await handler.Handle(new ReconcileInvoiceLinks(), None);
        result.IsSuccess.Should().BeTrue(Messages(result));
        return result.Value;
    }

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Count > 0 && result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;

    private static string Messages(IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}

/// <summary>Die Ablage der Welt, dazu gelöschte Entwürfe, wie sie die Datenbank ohne Löschfilter liefert.</summary>
internal sealed class DeletedDraftsRepository(FakeRepository inner) : IInvoiceRepository
{
    public List<InvoiceDocumentId> Deleted { get; } = [];

    public List<(DateTimeOffset From, DateTimeOffset Before, int Skip, int Limit)> Calls { get; } = [];

    public Task<IReadOnlyList<InvoiceDocumentId>> ListDeletedDraftIdsAsync(DateTimeOffset deletedFrom, DateTimeOffset deletedBefore, int skip, int limit, CancellationToken ct = default)
    {
        Calls.Add((deletedFrom, deletedBefore, skip, limit));
        return Task.FromResult<IReadOnlyList<InvoiceDocumentId>>([.. Deleted.Skip(skip).Take(limit)]);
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

/// <summary>
/// Schutz des Speicherns wie die Datenbank: Perioden der gespeicherten Rechnungen der Welt, die nach der
/// Regel der Umsetzung ihre Perioden halten (<see cref="InvoiceSaveGuard.HoldsRentPeriods"/>, auch
/// übernommene Entwürfe); dazu Perioden eines gleichzeitigen Laufs, die erst ab einem bestimmten Aufruf
/// sichtbar sind (festgeschrieben).
/// </summary>
internal sealed class FakeSaveGuard(FakeRepository repository) : IInvoiceSaveGuard
{
    private static readonly Func<InvoiceDocument, bool> HoldsRentPeriods = InvoiceSaveGuard.HoldsRentPeriods.Compile();

    private int _listCalls;

    public List<string> Events { get; } = [];

    public List<IReadOnlyCollection<Guid>> Locks { get; } = [];

    public List<BilledRentPeriodRow> LateRows { get; } = [];

    /// <summary>Ab diesem Aufruf (1 = erster) sind <see cref="LateRows"/> sichtbar.</summary>
    public int VisibleFromCall { get; set; } = 1;

    public Task LockOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
    {
        Events.Add("lock");
        Locks.Add(orderIds);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<BilledRentPeriodRow>> ListBilledRentPeriodsAsync(IReadOnlyCollection<Guid> rentAccountLineIds, Guid exceptInvoiceId, CancellationToken ct)
    {
        _listCalls++;
        Events.Add("list");
        var stored = repository.Stored.Values
            .Where(invoice => HoldsRentPeriods(invoice) && invoice.Id.Value != exceptInvoiceId)
            .SelectMany(invoice => invoice.Lines
                .SelectMany(line => line.Periods)
                .Where(period => period.RentAccountLineId is { } id && rentAccountLineIds.Contains(id))
                .Select(period => new BilledRentPeriodRow(invoice.Id.Value, invoice.Number, period.RentAccountLineId!.Value, period.DateFrom, period.DateTo)));
        IReadOnlyList<BilledRentPeriodRow> rows = _listCalls >= VisibleFromCall
            ? [.. stored, .. LateRows.Where(row => row.InvoiceId != exceptInvoiceId && rentAccountLineIds.Contains(row.RentAccountLineId))]
            : [.. stored];
        return Task.FromResult(rows);
    }
}
