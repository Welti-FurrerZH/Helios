using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Domain;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Series;

/// <summary>
/// R-86 der Serienfakturierung nach derselben Regel wie die Sperre beim Speichern (<c>InvoiceSaveGuard</c>):
/// Eine definitive Storno-Gutschrift gibt die Perioden ihrer Rechnung frei (Reg. C-092), ein übernommener
/// Entwurf hält seine Perioden (Fehler C), eine übernommene definitive Rechnung nicht (sie deckt «fakturiert bis»).
/// Gilt für den Vorschlag und für die Prüfung unmittelbar vor dem Speichern.
/// </summary>
public sealed class SeriesHeldRentPeriodsTests
{
    private readonly SeriesTestWorld _world = new();

    [Fact]
    public async Task Eine_definitive_Storno_Gutschrift_gibt_die_Periode_fuer_die_Serie_wieder_frei()
    {
        var (order, period) = OrderWithPeriod();
        var invoice = InvoiceTestData.FinalizeDraft(RentInvoice(order, period));
        var credit = FinalCreditNote(invoice, order, period);
        Arrange(order, (invoice, false), (credit, false));

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.Value.Invoices.Should().ContainSingle().Which.Dto.Lines.Should().ContainSingle()
            .Which.Key.Should().Be(SeriesRules.RentLineKey(period.RentAccountLineId, period.DateFrom, period.DateTo));
        (await _world.Builder().IsAnyPeriodBilledAsync(order, [Input(period)], CancellationToken.None)).Should().BeFalse();
    }

    [Fact]
    public async Task Ein_Gutschrift_Entwurf_gibt_nichts_frei_und_zaehlt_selbst_nicht()
    {
        var (order, period) = OrderWithPeriod();
        var invoice = InvoiceTestData.FinalizeDraft(RentInvoice(order, period));
        var credit = CreditNote(invoice, order, period);
        Arrange(order, (invoice, false), (credit, false));

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.Value.Invoices.Should().BeEmpty("die Periode steht weiter auf der Rechnung");
        (await _world.Builder().IsAnyPeriodBilledAsync(order, [Input(period)], CancellationToken.None)).Should().BeTrue();
    }

    [Fact]
    public async Task Eine_Gutschrift_allein_haelt_keine_Periode()
    {
        var (order, period) = OrderWithPeriod();
        var invoice = InvoiceTestData.FinalizeDraft(RentInvoice(order, period));
        var credit = FinalCreditNote(invoice, order, period);
        Arrange(order, (credit, false));

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.Value.Invoices.Should().ContainSingle("die Abschrift trägt die Perioden ihrer Rechnung, hält sie aber nicht");
    }

    [Fact]
    public async Task Ein_uebernommener_Entwurf_haelt_seine_Periode_wie_die_Sperre()
    {
        var (order, period) = OrderWithPeriod();
        var draft = RentInvoice(order, period);
        Arrange(order, (draft, true));

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.Value.Invoices.Should().BeEmpty();
        (await _world.Builder().IsAnyPeriodBilledAsync(order, [Input(period)], CancellationToken.None)).Should().BeTrue();
    }

    [Fact]
    public async Task Eine_uebernommene_definitive_Rechnung_haelt_keine_Periode()
    {
        var (order, period) = OrderWithPeriod();
        var legacy = InvoiceTestData.FinalizeDraft(RentInvoice(order, period));
        Arrange(order, (legacy, true));

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.Value.Invoices.Should().ContainSingle("ihre Zeit deckt «fakturiert bis» am Mietkonto");
        (await _world.Builder().IsAnyPeriodBilledAsync(order, [Input(period)], CancellationToken.None)).Should().BeFalse();
    }

    private (Guid Order, RentPeriodLine Period) OrderWithPeriod()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var order = _world.AddOrder(30001, customer);
        return (order.OrderId, _world.AddPeriod(order, _world.AddItem("M-100")));
    }

    private void Arrange(Guid orderId, params (InvoiceDocument Document, bool IsLegacy)[] invoices)
    {
        _world.ReadStore.ListByOrderAsync(orderId, Arg.Any<CancellationToken>())
            .Returns([.. invoices.Select(entry => Row(entry.Document, entry.IsLegacy))]);
        var documents = invoices.Select(entry => entry.Document).ToList();
        _world.Documents.ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoiceDocument>)[.. documents.Where(document => call.Arg<IReadOnlyCollection<InvoiceDocumentId>>().Contains(document.Id))]);
    }

    private static InvoiceLineData RentLine(Guid orderId, RentPeriodLine period) =>
        InvoiceTestData.Line(kind: PriceLineKind.Rent, origin: InvoiceLineOrigin.RentAccount) with
        {
            OrderId = orderId,
            Periods =
            [
                new InvoiceLinePeriodData
                {
                    OrderId = orderId,
                    ItemId = InvoiceTestData.ItemId,
                    RentAccountLineId = period.RentAccountLineId,
                    Period = 3m,
                    Quantity = 2m,
                    DateFrom = period.DateFrom,
                    DateTo = period.DateTo,
                },
            ],
        };

    private static InvoiceDocument RentInvoice(Guid orderId, RentPeriodLine period) =>
        InvoiceTestData.Draft(RentLine(orderId, period));

    private static InvoiceDocument CreditNote(InvoiceDocument source, Guid orderId, RentPeriodLine period) =>
        InvoiceTestData.Draft(
            InvoiceTestData.Header(InvoiceKind.CreditNote) with { SourceInvoiceId = source.Id.Value },
            RentLine(orderId, period) with { Origin = InvoiceLineOrigin.Copy });

    /// <summary>Definitive Gutschrift: ohne Zahlteil und ohne Zahlungsreferenz.</summary>
    private static InvoiceDocument FinalCreditNote(InvoiceDocument source, Guid orderId, RentPeriodLine period)
    {
        var note = CreditNote(source, orderId, period);
        var amounts = InvoiceAmounts.Calculate(note.ToAmountsInput(roundTotalsToFiveCentimes: true), InvoiceTestData.Options);
        note.Finalize(1_256_966, InvoiceTestData.Today, PaymentReferenceType.None, string.Empty, InvoiceTestData.Debtor(),
            InvoiceTestData.Payment(string.Empty), amounts, InvoiceTestData.ClerkId, InvoiceTestData.Now, true);
        return note;
    }

    private static InvoiceLinePeriodInput Input(RentPeriodLine period) =>
        new(null, null, InvoiceTestData.ItemId, period.RentAccountLineId, 3m, 2m, period.DateFrom, period.DateTo, false);

    private InvoiceSummaryRow Row(InvoiceDocument document, bool isLegacy) =>
        new(document.Id.Value, document.IsFinal ? 1_256_100 : null, document.Kind, document.IsFinal ? InvoiceStatus.Final : InvoiceStatus.Draft,
            SeriesTestWorld.Today, SeriesTestWorld.Today, _world.DossierId, null, _world.CustomerList[0].Id, null, null, _world.VatCodeId,
            _world.BaseCurrencyId, 100m, 100m, 0m, false, null, isLegacy, LedgerExportState.NotRequired, 1);
}
