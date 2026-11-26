using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Ablauf;

/// <summary>
/// Nachbesserung des Pakets A-ablauf nach der Nachprüfung (offen 1 bis 5): Heilen nach einem in Paketen
/// gescheiterten Besetzen, Schonfrist im Abgleich der Entwürfe, Löschen vor dem Freigeben, Meldungen mit
/// den Positionen der Rechnung, fremd belegte Ist-Zeilen. Jeder Test scheitert ohne seine Berichtigung.
/// </summary>
public sealed class AblaufNachbesserungTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid Packer = Guid.Parse("0193a5c0-0000-7000-8000-00000000b0f1");
    private static readonly Guid Driver = Guid.Parse("0193a5c0-0000-7000-8000-00000000b0f2");
    private static readonly Guid DriverItem = Guid.Parse("0193a5c0-0000-7000-8000-00000000b0e2");
    private static readonly Guid OtherInvoice = Guid.Parse("0193a5c0-0000-7000-8000-00000000b7a2");

    private readonly InvoiceWorld _world = new();

    public AblaufNachbesserungTests()
    {
        _world.Items.Items.Add(new InvoiceItem(DriverItem, "1001", "Chauffeur", 1, PriceLineKind.Service, _world.AccountId, true, false, false, false, true));
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, _world.ServiceItemId, 8m, 3m, FeedbackLineKind.Service));
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, DriverItem, 8m, 1m, FeedbackLineKind.Service));
        _world.Feedback.FunctionItems.Add(new FeedbackFunctionItem(_world.TaskId, Packer, _world.ServiceItemId));
        _world.Feedback.FunctionItems.Add(new FeedbackFunctionItem(_world.TaskId, Driver, DriverItem));
    }

    private FeedbackFunction PackerHours => new(_world.TaskId, Packer);

    private FeedbackFunction DriverHours => new(_world.TaskId, Driver);

    // ---- offen 1: Besetzen in Paketen --------------------------------------------------------------

    [Fact]
    public async Task Offen1_Scheitert_ein_spaeteres_Paket_bleibt_an_der_neuen_Rechnung_nichts_besetzt()
    {
        var orders = new FirstPackageOnlyOrders(_world.Orders);

        var result = await Writer(orders).SaveAsync(
            new InvoiceDraftRequest(null, null, _world.Header(), [_world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m), _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m)], []),
            None);

        result.IsFailed.Should().BeTrue();
        orders.PartialWrites.Should().Be(1, "das erste Paket ist festgeschrieben, bevor das zweite scheitert");
        _world.Orders.Links.Should().BeEmpty("die Rechnung wurde nie gespeichert; ihre Id darf keine Position besetzt halten");
        _world.Repository.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task Offen1_Scheitert_ein_spaeteres_Paket_eines_Entwurfs_gilt_wieder_der_gespeicherte_Stand()
    {
        var kept = Guid.NewGuid();
        var saved = await _world.SaveAsync(null, _world.OrderLine(kept, _world.SalesItemId, 1m, 10m));
        var orders = new FirstPackageOnlyOrders(_world.Orders);

        var result = await Writer(orders).SaveAsync(
            new InvoiceDraftRequest(
                saved.Id,
                0,
                _world.Header(),
                [_world.OrderLine(kept, _world.SalesItemId, 1m, 10m), _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m), _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m)],
                []),
            None);

        result.IsFailed.Should().BeTrue();
        _world.Orders.Links.Keys.Should().Equal(kept);
    }

    // ---- offen 2: Schonfrist im Abgleich der Entwürfe ----------------------------------------------

    [Fact]
    public async Task Offen2_Abgleich_gibt_eben_besetzte_Positionen_und_Ist_Zeilen_eines_Entwurfs_nicht_frei()
    {
        var kept = Guid.NewGuid();
        var fresh = Guid.NewGuid();
        var stray = Guid.NewGuid();
        var draft = await _world.SaveAsync(null, _world.OrderLine(kept, _world.SalesItemId, 1m, 10m), HoursLine(_world.ServiceItemId));

        // Ein zweites Speichern läuft: Schritt 2 hat die Position und den Chauffeur besetzt, Schritt 3 ist offen.
        _world.Orders.Links[fresh] = (draft.Id, InvoiceStatus.Draft);
        _world.Orders.PositionModifiedAt[fresh] = _world.Clock.UtcNow.AddMinutes(-1);
        _world.Feedback.Invoiced[DriverHours] = (draft.Id, InvoiceStatus.Draft);
        _world.Feedback.ModifiedAt[DriverHours] = _world.Clock.UtcNow.AddMinutes(-1);

        // Ein alter Rest eines gescheiterten Speicherns wird weiterhin freigegeben.
        _world.Orders.Links[stray] = (draft.Id, InvoiceStatus.Draft);
        _world.Orders.PositionModifiedAt[stray] = _world.Clock.UtcNow.AddHours(-3);
        _world.Orders.SyncCalls.Clear();

        await ReconcileAsync();

        _world.Orders.SyncCalls.Should().ContainSingle().Which.Should().BeEquivalentTo(new SyncCall(draft.Id, [kept], [stray], InvoiceStatus.Draft));
        _world.Orders.Links.Keys.Should().BeEquivalentTo([kept, fresh]);
        _world.Feedback.Invoiced.Keys.Should().BeEquivalentTo([PackerHours, DriverHours]);
        _world.Feedback.InvoicedCutoffs.Should().Equal(_world.Clock.UtcNow - ReconcileInvoiceLinksHandler.OrphanGracePeriod);
    }

    // ---- offen 3: Löschen schreibt zuerst fest --------------------------------------------------------

    [Fact]
    public async Task Offen3_Scheitert_das_Loeschen_an_einem_gleichzeitigen_Speichern_bleibt_alles_besetzt()
    {
        var position = Guid.NewGuid();
        var saved = await _world.SaveAsync(null, _world.OrderLine(position, _world.SalesItemId, 1m, 10m), HoursLine(_world.ServiceItemId));

        var deleted = await DeleteHandler(new ConflictTransaction()).Handle(new DeleteInvoice(saved.Id, 0), None);

        deleted.IsFailed.Should().BeTrue();
        deleted.Errors[0].Should().BeOfType<ConflictError>();
        _world.Orders.ReleaseCalls.Should().BeEmpty("nichts wird freigegeben, solange der Entwurf besteht");
        _world.Feedback.ReleaseCalls.Should().BeEmpty();
        _world.Orders.Links.Keys.Should().Equal(position);
        _world.Feedback.Invoiced.Keys.Should().Equal(PackerHours);
    }

    [Fact]
    public async Task Offen3_Loeschen_schreibt_fest_bevor_es_freigibt()
    {
        var position = Guid.NewGuid();
        var saved = await _world.SaveAsync(null, _world.OrderLine(position, _world.SalesItemId, 1m, 10m), HoursLine(_world.ServiceItemId));
        var transaction = new WatchingTransaction(_world);

        var deleted = await DeleteHandler(transaction).Handle(new DeleteInvoice(saved.Id, 0), None);

        deleted.IsSuccess.Should().BeTrue();
        transaction.ReleasesBeforeCommit.Should().Be(0);
        _world.Repository.Removed.Should().Equal(InvoiceDocumentId.From(saved.Id));
        _world.Orders.Links.Should().BeEmpty();
        _world.Feedback.Invoiced.Should().BeEmpty();
    }

    [Fact]
    public async Task Offen3_Scheitert_die_Freigabe_nach_dem_Loeschen_bleibt_die_Rechnung_geloescht()
    {
        var saved = await _world.SaveAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));
        _world.Orders.ReleaseResult = Result.Fail("Der Auftrag antwortet nicht.");

        var deleted = await DeleteHandler(_world.Transaction).Handle(new DeleteInvoice(saved.Id, 0), None);

        deleted.IsSuccess.Should().BeTrue("die Freigabe ist eine Nachmeldung; den Rest räumt der Abgleich (5.10 b)");
        _world.Repository.Removed.Should().Equal(InvoiceDocumentId.From(saved.Id));
    }

    // ---- offen 4: Meldungen nennen die Positionen der Rechnung ------------------------------------------

    [Fact]
    public async Task Offen4_Abschliessen_nennt_die_Position_mit_geloeschter_Auftragsposition_und_gibt_sie_als_Metadaten_mit()
    {
        var kept = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        var saved = await _world.SaveAsync(null, _world.OrderLine(kept, _world.SalesItemId, 1m, 10m), _world.OrderLine(deleted, _world.SalesItemId, 1m, 10m));
        var sequence = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].Lines.Single(line => line.OrderPositionId == deleted).Sequence;
        _world.Orders.Links.Remove(deleted);

        var result = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        result.IsFailed.Should().BeTrue();
        var error = result.Errors[0];
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceLinks.PositionsChangedRule);
        error.Message.Should().StartWith($"Position {sequence}:").And.Contain("entfernen").And.NotContain("neu laden");
        error.Metadata[InvoiceLinks.LineSequencesMetadataKey].Should().BeEquivalentTo(new[] { sequence });
        error.Metadata[InvoiceLinks.PositionIdsMetadataKey].Should().BeEquivalentTo(new[] { deleted });
    }

    [Fact]
    public async Task Offen4_Speichern_nennt_die_Position_ausserhalb_des_Dossiers()
    {
        var foreign = Guid.NewGuid();
        _world.Orders.ForeignIds.Add(foreign);

        var result = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(null, null, _world.Header(), [_world.OrderLine(foreign, _world.SalesItemId, 1m, 10m)], []),
            None);

        var error = result.Errors.Should().ContainSingle().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceLinks.ScopeRule);
        error.Message.Should().StartWith("Position 1:").And.Contain("entfernen");
        error.Metadata[InvoiceLinks.LineSequencesMetadataKey].Should().BeEquivalentTo(new[] { 1 });
        error.Metadata[InvoiceLinks.PositionIdsMetadataKey].Should().BeEquivalentTo(new[] { foreign });
    }

    // ---- offen 5: fremd belegte Ist-Zeilen --------------------------------------------------------------

    [Fact]
    public async Task Offen5_Speichern_lehnt_Stunden_ab_die_ein_anderer_Entwurf_haelt()
    {
        var other = await _world.SaveAsync(null, HoursLine(_world.ServiceItemId));
        _world.Feedback.MarkCalls.Clear();

        var result = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, _world.Header(), [HoursLine(_world.ServiceItemId)], []), None);

        var error = result.Errors.Should().ContainSingle().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceLinks.HoursTakenRule);
        error.Message.Should().StartWith("Position 1:").And.Contain("anderen Rechnung");
        _world.Repository.Stored.Should().ContainSingle("nur der erste Entwurf ist gespeichert");
        _world.Feedback.MarkCalls.Should().BeEmpty();
        _world.Feedback.Invoiced[PackerHours].InvoiceId.Should().Be(other.Id);
    }

    [Fact]
    public async Task Offen5_Geaenderter_Artikel_der_Funktion_bleibt_geduldet()
    {
        var saved = await _world.SaveAsync(null, HoursLine(_world.ServiceItemId));

        // Die Funktion «Packer» wird inzwischen mit dem Artikel des Chauffeurs verrechnet.
        _world.Feedback.FunctionItems.RemoveAll(item => item.FunctionId == Packer);
        _world.Feedback.FunctionItems.Add(new FeedbackFunctionItem(_world.TaskId, Packer, DriverItem));
        var again = await _world.Writer.SaveAsync(new InvoiceDraftRequest(saved.Id, 0, _world.Header(), [HoursLine(_world.ServiceItemId)], []), None);

        again.IsSuccess.Should().BeTrue(string.Join("; ", again.Errors.Select(error => error.Message)));
        _world.Feedback.Invoiced[PackerHours].InvoiceId.Should().Be(saved.Id, "auf der Etappe wird nichts freigegeben");
    }

    [Fact]
    public async Task Offen5_Nimmt_eine_gleichzeitig_gespeicherte_Rechnung_die_Stunden_auf_wird_abgelehnt_und_nichts_bleibt_besetzt()
    {
        var feedback = new RacingFeedback(_world.Feedback, PackerHours, OtherInvoice);
        var writer = new InvoiceDraftWriter(_world.Repository, _world.Transaction, _world.Dossiers, _world.Finance, _world.Organisation, _world.Orders, _world.Composer, _world.User, _world.Clock, feedback);

        var result = await writer.SaveAsync(new InvoiceDraftRequest(null, null, _world.Header(), [HoursLine(_world.ServiceItemId), HoursLine(DriverItem)], []), None);

        var error = result.Errors.Should().ContainSingle().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceLinks.HoursTakenRule);
        _world.Repository.Stored.Should().BeEmpty();
        _world.Feedback.Invoiced.Should().ContainSingle().Which.Should().Be(
            new KeyValuePair<FeedbackFunction, (Guid, int)>(PackerHours, (OtherInvoice, InvoiceStatus.Draft)),
            "der Chauffeur ist wieder frei, die Packer gehören der anderen Rechnung");
    }

    // ---- Hilfen ---------------------------------------------------------------------------------------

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

    private InvoiceDraftWriter Writer(IInvoiceOrderGateway orders) =>
        new(_world.Repository, _world.Transaction, _world.Dossiers, _world.Finance, _world.Organisation, orders, _world.Composer, _world.User, _world.Clock, _world.Feedback);

    private DeleteInvoiceHandler DeleteHandler(IInvoiceFinalizeTransaction transaction) =>
        new(_world.Repository, _world.Orders, _world.User, _world.Clock, _world.Feedback, transaction: transaction);

    private async Task ReconcileAsync()
    {
        _world.User.Granted.Add(InvoicePermissions.Administrator);
        var handler = new ReconcileInvoiceLinksHandler(_world.Repository, _world.ReadStore, _world.Orders, _world.Rent, _world.User, _world.Clock, _world.Feedback);
        var result = await handler.Handle(new ReconcileInvoiceLinks(), None);
        result.IsSuccess.Should().BeTrue();
    }

    /// <summary>
    /// Wie der Adapter mit Paketen zu 200 Ids: Bei mehr als einer aufzunehmenden Position schreibt er das
    /// erste Paket (hier: die erste Position) fest, dann scheitert das zweite an einer fremden Rechnung.
    /// </summary>
    private sealed class FirstPackageOnlyOrders(FakeOrders inner) : IInvoiceOrderGateway
    {
        public int PartialWrites { get; private set; }

        public bool IsAvailable => inner.IsAvailable;

        public async Task<Result> SyncAsync(Guid invoiceId, IReadOnlyCollection<Guid> reserve, IReadOnlyCollection<Guid> release, int status, CancellationToken cancellationToken)
        {
            var newOnes = reserve.Where(id => !(inner.Links.TryGetValue(id, out var link) && link.InvoiceId == invoiceId)).ToList();
            if (newOnes.Count < 2)
            {
                return await inner.SyncAsync(invoiceId, reserve, release, status, cancellationToken);
            }

            PartialWrites++;
            await inner.SyncAsync(invoiceId, [.. reserve.Except(newOnes.Skip(1))], [], status, cancellationToken);
            return Result.Fail("Eine Position ist bereits verrechnet oder gehört zu einer anderen Rechnung.");
        }

        public Task<Result<IReadOnlyList<BillableTask>>> ListBillableTasksAsync(Guid dossierId, Guid? orderId, Guid? forInvoiceId, CancellationToken cancellationToken) =>
            inner.ListBillableTasksAsync(dossierId, orderId, forInvoiceId, cancellationToken);

        public Task<Result<IReadOnlyList<BillablePosition>>> GetBillablePositionsAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken) =>
            inner.GetBillablePositionsAsync(taskIds, forInvoiceId, cancellationToken);

        public Task<IReadOnlyList<InvoicingOrderHeader>> GetOrderHeadersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
            inner.GetOrderHeadersAsync(orderIds, cancellationToken);

        public Task<Result> MarkInvoicedAsync(IReadOnlyCollection<Guid> positionIds, Guid invoiceId, int status, CancellationToken cancellationToken) =>
            inner.MarkInvoicedAsync(positionIds, invoiceId, status, cancellationToken);

        public Task<Result> ReleaseAsync(Guid invoiceId, CancellationToken cancellationToken) => inner.ReleaseAsync(invoiceId, cancellationToken);

        public Task<Result> ReleaseCreditedAsync(Guid sourceInvoiceId, IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken) =>
            inner.ReleaseCreditedAsync(sourceInvoiceId, positionIds, cancellationToken);

        public Task<Result<IReadOnlyList<InvoicePositionLink>>> ListInvoicePositionsAsync(Guid invoiceId, CancellationToken cancellationToken) =>
            inner.ListInvoicePositionsAsync(invoiceId, cancellationToken);

        public Task<Result<InvoiceOrderScope>> CheckScopeAsync(Guid dossierId, IReadOnlyCollection<Guid> taskIds, IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken) =>
            inner.CheckScopeAsync(dossierId, taskIds, positionIds, cancellationToken);

        public Task<Result> MarkClosedAsync(IReadOnlyCollection<Guid> taskIds, Guid invoiceId, CancellationToken cancellationToken) =>
            inner.MarkClosedAsync(taskIds, invoiceId, cancellationToken);

        public Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(CancellationToken cancellationToken) => inner.ListDraftInvoiceReferencesAsync(cancellationToken);

        public Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(DateTimeOffset modifiedBefore, CancellationToken cancellationToken) =>
            inner.ListDraftInvoiceReferencesAsync(modifiedBefore, cancellationToken);

        public Task<IReadOnlyList<Guid>> FindDossierIdsAsync(InvoiceOrderCriteria criteria, int limit, CancellationToken cancellationToken) =>
            inner.FindDossierIdsAsync(criteria, limit, cancellationToken);
    }

    /// <summary>
    /// Rückmeldung, in der eine gleichzeitig gespeicherte Rechnung die Ist-Zeilen einer Funktion aufnimmt,
    /// nachdem dieses Speichern sie als frei gelesen hat.
    /// </summary>
    private sealed class RacingFeedback(FakeFeedback inner, FeedbackFunction contested, Guid otherInvoiceId) : IInvoiceFeedbackSource
    {
        public bool IsAvailable => inner.IsAvailable;

        public Task<IReadOnlyList<FeedbackLine>> GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken) =>
            inner.GetServiceLinesAsync(taskIds, forInvoiceId, cancellationToken);

        public async Task<IReadOnlyList<FeedbackFunctionItem>> ListFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken)
        {
            var items = await inner.ListFunctionItemsAsync(taskIds, forInvoiceId, cancellationToken);
            inner.Invoiced[contested] = (otherInvoiceId, InvoiceStatus.Draft);
            return items;
        }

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

    /// <summary>Ein gleichzeitiges Speichern hat die Versionsmarke geändert: nichts gespeichert, alles verworfen.</summary>
    private sealed class ConflictTransaction : IInvoiceFinalizeTransaction
    {
        public Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken ct) =>
            Task.FromResult(Result.Fail<T>(new ConflictError("Die Rechnung wurde inzwischen von jemand anderem geändert.")));
    }

    /// <summary>Hält fest, wie viele Freigaben vor dem Festschreiben geschahen.</summary>
    private sealed class WatchingTransaction(InvoiceWorld world) : IInvoiceFinalizeTransaction
    {
        public int ReleasesBeforeCommit { get; private set; } = -1;

        public async Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken ct)
        {
            var result = await world.Transaction.ExecuteAsync(work, ct);
            ReleasesBeforeCommit = world.Orders.ReleaseCalls.Count + world.Feedback.ReleaseCalls.Count;
            return result;
        }
    }
}
