using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>Abgleich zwischen Rechnung und Auftrag (Entwurf 5.10; Vertrag S-2, S-5, S-6).</summary>
public sealed class ReconcileInvoiceLinksTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private ReconcileInvoiceLinksHandler Handler() => new(_world.Repository, _world.ReadStore, _world.Orders, _world.Rent, _world.User, _world.Clock);

    private async Task<ReconcileInvoiceLinksResult> RunAsync()
    {
        _world.User.Granted.Add(InvoicePermissions.Administrator);
        var result = await Handler().Handle(new ReconcileInvoiceLinks(), None);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    [Fact]
    public async Task Nachmeldung_der_definitiven_Rechnungen_wird_wiederholt()
    {
        var position = Guid.NewGuid();
        _world.Orders.MarkResult = Result.Fail("Der Auftrag antwortet nicht.");
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.OrderLine(position, _world.SalesItemId, 1m, 10m));
        _world.Orders.MarkResult = Result.Ok();
        _world.Orders.MarkCalls.Clear();
        _world.Orders.SyncCalls.Clear();

        var result = await RunAsync();

        result.Should().Be(new ReconcileInvoiceLinksResult(1, 0, 0));
        _world.Orders.MarkCalls.Should().ContainSingle().Which.Should().BeEquivalentTo(new MarkCall(invoice.Id.Value, [position], InvoiceStatus.Final));
        _world.Orders.SyncCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Bezuege_ohne_Rechnung_werden_freigegeben_Entwuerfe_werden_abgeglichen()
    {
        var position = Guid.NewGuid();
        var draft = await _world.SaveAsync(null, _world.OrderLine(position, _world.SalesItemId, 1m, 10m));
        var emptyDraft = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        var orphan = Guid.NewGuid();
        _world.Orders.DraftReferences.AddRange([draft.Id, orphan, orphan]);
        _world.Orders.SyncCalls.Clear();

        var result = await RunAsync();

        result.Should().Be(new ReconcileInvoiceLinksResult(1, 1, 0));
        _world.Orders.ReleaseCalls.Should().Equal(orphan);
        _world.Orders.SyncCalls.Should().ContainSingle().Which.Should().BeEquivalentTo(new SyncCall(draft.Id, [position], [], InvoiceStatus.Draft));
        _world.Repository.Stored.Should().ContainKey(InvoiceDocumentId.From(emptyDraft.Id));
    }

    [Fact]
    public async Task Bezug_auf_eine_aeltere_definitive_Rechnung_wird_nachgemeldet_nicht_freigegeben()
    {
        var position = Guid.NewGuid();
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.OrderLine(position, _world.SalesItemId, 1m, 10m));
        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(invoice.Id.Value, _world.DossierId, InvoiceStatus.Final, invoice.Number));
        _world.Orders.DraftReferences.Add(invoice.Id.Value);
        _world.Orders.MarkCalls.Clear();

        // 40 Tage später liegt die Rechnung ausserhalb des Zeitraums der Nachmeldung.
        _world.Clock.UtcNow = _world.Clock.UtcNow.AddDays(40);
        var result = await RunAsync();

        result.Should().Be(new ReconcileInvoiceLinksResult(1, 0, 0));
        _world.Orders.ReleaseCalls.Should().BeEmpty("die Positionen einer definitiven Rechnung bleiben fakturiert");
        _world.Orders.MarkCalls.Should().ContainSingle().Which.InvoiceId.Should().Be(invoice.Id.Value);
    }

    [Fact]
    public async Task Stornierte_Positionen_werden_der_Rechnung_nicht_erneut_als_fakturiert_gemeldet()
    {
        var position = Guid.NewGuid();
        var kept = Guid.NewGuid();
        var source = await _world.SaveAndFinalizeAsync(
            null,
            _world.OrderLine(position, _world.SalesItemId, 1m, 10m),
            _world.OrderLine(kept, _world.SalesItemId, 1m, 10m));
        var (header, lines) = InvoiceProposalSupport.CreditNoteOf(source, _world.Settings, InvoiceWorld.Today);
        var creditLines = lines.Where(line => line.OrderPositionId == position).ToArray();
        var credit = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, header, creditLines, []), None);
        (await _world.Finalizer.FinalizeAsync(credit.Value.Id, 0, None)).IsSuccess.Should().BeTrue();
        _world.Orders.MarkCalls.Clear();
        _world.Orders.SyncCalls.Clear();

        var result = await RunAsync();

        result.Should().Be(new ReconcileInvoiceLinksResult(2, 0, 0));
        _world.Orders.MarkCalls.Should().ContainSingle().Which.Should().BeEquivalentTo(new MarkCall(source.Id.Value, [kept], InvoiceStatus.Final));
        _world.Orders.SyncCalls.Should().ContainSingle().Which.Should().BeEquivalentTo(new SyncCall(source.Id.Value, [], [position], InvoiceStatus.Draft));
    }

    [Fact]
    public async Task Gescheiterte_Aufrufe_werden_gezaehlt_und_der_Lauf_geht_weiter()
    {
        await _world.SaveAndFinalizeAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));
        await _world.SaveAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));
        _world.Orders.MarkResult = Result.Fail("nein");

        var result = await RunAsync();

        result.Should().Be(new ReconcileInvoiceLinksResult(1, 0, 1));
    }

    [Fact]
    public async Task Gescheiterte_Nachmeldung_an_das_Mietkonto_holt_der_Abgleich_nach()
    {
        var rentItem = Guid.NewGuid();
        var rentLine = Guid.NewGuid();
        _world.Rent.IsAvailable = true;
        _world.Rent.ConfirmResult = Result.Fail("Das Mietkonto antwortet nicht.");
        _world.Items.Items.Add(new Helios.Modules.Invoice.Application.Common.Ports.InvoiceItem(
            rentItem, "5000", "Miete Kiste", 1, Helios.Shared.Domain.Pricing.PriceLineKind.Rent, _world.AccountId, true, false, false, false, true));
        var line = _world.ManualLine(rentItem, 10m, 2m, factor: 1m) with
        {
            Origin = InvoiceLineOrigin.RentAccount,
            Periods = [new Helios.Modules.Invoice.Application.Invoices.InvoiceLinePeriodInput(null, _world.OrderId, rentItem, rentLine, 1m, 10m, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), false)],
        };
        var saved = await _world.SaveAsync(null, line);
        var finalized = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);
        finalized.Value.Warnings.Should().Equal(InvoiceFinalizer.RentFollowUpWarning);

        _world.Rent.ConfirmResult = Result.Ok();
        _world.Orders.IsAvailable = false;
        var result = await RunAsync();

        result.Should().Be(new ReconcileInvoiceLinksResult(1, 0, 0), "die Warnung des Abschliessens verspricht, dass der Abgleich nachmeldet");
        _world.Rent.Confirmations.Should().HaveCount(2);
        _world.Rent.Confirmations[1].InvoiceId.Should().Be(saved.Id);
        _world.Rent.Confirmations[1].Periods.Should().ContainSingle().Which.RentAccountLineId.Should().Be(rentLine);
    }

    [Fact]
    public async Task Abgleich_ist_Administratoren_vorbehalten_und_ruht_ohne_Auftrag()
    {
        var denied = await Handler().Handle(new ReconcileInvoiceLinks(), None);
        denied.Errors[0].Should().BeOfType<ForbiddenError>();

        _world.Orders.IsAvailable = false;
        await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        (await RunAsync()).Should().Be(new ReconcileInvoiceLinksResult(0, 0, 0));
    }

    [Fact]
    public async Task Hintergrunddienst_laeuft_je_Mandant_mit_dem_Recht_des_Administrators()
    {
        var runner = new RecordingRunner();
        var worker = new InvoiceReconcileWorker(runner, NullLogger<InvoiceReconcileWorker>.Instance);

        var ok = await worker.RunOnceAsync(None);

        ok.Should().BeTrue();
        runner.JobName.Should().Be("invoice-reconcile");
        runner.Permissions.Should().Equal(InvoicePermissions.Administrator);
    }

    private sealed class RecordingRunner : IBackgroundRunner
    {
        public string? JobName { get; private set; }

        public IReadOnlyCollection<string> Permissions { get; private set; } = [];

        public Task RunForEachTenantAsync(
            string jobName,
            IReadOnlyCollection<string> permissions,
            Func<IServiceProvider, CancellationToken, Task> work,
            CancellationToken cancellationToken)
        {
            JobName = jobName;
            Permissions = permissions;
            return Task.CompletedTask;
        }
    }
}
