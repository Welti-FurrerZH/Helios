using FluentAssertions;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>Vorschlag der Positionen einer Etappe (Entwurf 4.4, R-20 bis R-26; Auftrag «Welle 7»).</summary>
public sealed class InvoiceLineProposalTests
{
    private readonly InvoiceWorld _world = new();

    private InvoiceLineProposalContext Context(
        InvoiceBillingOptions? options = null,
        Guid? invoiceId = null,
        IReadOnlyDictionary<Guid, DateOnly?>? dates = null,
        params InvoicingOrderHeader[] orders) =>
        new(
            dates ?? new Dictionary<Guid, DateOnly?>(),
            (orders.Length == 0 ? new[] { _world.OrderHeader(_world.ChfId) } : orders).ToDictionary(order => order.OrderId),
            _world.ChfId,
            _world.VatId,
            options ?? new InvoiceBillingOptions(15, 15, false),
            invoiceId);

    [Fact]
    public void Dienstleistungen_kommen_aus_den_rueckgemeldeten_Stunden_je_Funktion()
    {
        // Auftrag: 2 Zügelmänner à 4 Std. bestellt; rückgemeldet: 3 Mann à 5.5 Std.
        var ordered = _world.Position(_world.ServiceItemId, PriceLineKind.Service, quantity: 2m, factor: 4m, price: 95m);
        var carton = _world.Position(_world.SalesItemId, PriceLineKind.Sales, quantity: 20m, price: 4.5m);
        var feedback = new FeedbackLine(_world.TaskId, _world.ServiceItemId, 5.5m, 3m, FeedbackLineKind.Service);

        var lines = InvoiceLineProposal.Build([ordered, carton], [feedback], [], Context());

        lines.Should().HaveCount(2);
        var service = lines.Single(line => line.Origin == InvoiceLineOrigin.Feedback);
        service.Quantity.Should().Be(3m);
        service.Factor.Should().Be(5.5m);
        service.UnitPrice.Should().Be(95m, "der Preis der Auftragsposition gilt (R-23)");
        service.Kind.Should().Be(PriceLineKind.Service);
        service.OrderPositionId.Should().Be(ordered.PositionId, "die Auftragsposition wird besetzt und ist danach nicht mehr fakturierbar (R-73)");

        // Die bestellte Dienstleistung erscheint nicht ein zweites Mal aus dem Auftrag.
        lines.Should().ContainSingle(line => line.ItemId == _world.ServiceItemId);
        lines.Single(line => line.Origin == InvoiceLineOrigin.OrderPosition).ItemId.Should().Be(_world.SalesItemId);
    }

    [Fact]
    public void Ohne_Rueckmeldung_gelten_die_Auftragspositionen()
    {
        var ordered = _world.Position(_world.ServiceItemId, PriceLineKind.Service, quantity: 2m, factor: 4m, price: 95m);

        var lines = InvoiceLineProposal.Build([ordered], [], [], Context());

        lines.Should().ContainSingle();
        lines[0].Origin.Should().Be(InvoiceLineOrigin.OrderPosition);
        lines[0].Quantity.Should().Be(2m);
        lines[0].Factor.Should().Be(4m);
        lines[0].OrderPositionId.Should().Be(ordered.PositionId);
    }

    [Fact]
    public void Rueckmeldung_ohne_passende_Auftragsposition_wird_ohne_Bezug_und_ohne_Preis_vorgeschlagen()
    {
        var carton = _world.Position(_world.SalesItemId, PriceLineKind.Sales, quantity: 20m, price: 4.5m);
        var feedback = new FeedbackLine(_world.TaskId, _world.ServiceItemId, 6m, 2m, FeedbackLineKind.Service);

        var lines = InvoiceLineProposal.Build([carton], [feedback], [], Context());

        var service = lines.Single(line => line.Origin == InvoiceLineOrigin.Feedback);
        service.OrderPositionId.Should().BeNull();
        service.UnitPrice.Should().Be(0m, "der Preis kommt danach aus der Preisliste (R-23)");
        service.OrderTaskId.Should().Be(_world.TaskId);
        service.DocumentNumber.Should().Be(1);
    }

    [Fact]
    public void F28_Der_Vergleich_mit_der_Rueckmeldung_gilt_je_Etappe_nicht_ueber_den_ganzen_Vorschlag()
    {
        // Etappe 1 ist rückgemeldet, Etappe 2 nicht: Dieselbe Dienstleistung der Etappe 2 bleibt im Vorschlag.
        var otherTask = Guid.NewGuid();
        var first = _world.Position(_world.ServiceItemId, PriceLineKind.Service, quantity: 2m, factor: 4m, price: 95m);
        var second = _world.Position(_world.ServiceItemId, PriceLineKind.Service, quantity: 1m, factor: 3m, price: 95m, taskId: otherTask, taskNumber: 2);
        var feedback = new FeedbackLine(_world.TaskId, _world.ServiceItemId, 5m, 2m, FeedbackLineKind.Service);

        var lines = InvoiceLineProposal.Build([first, second], [feedback], [], Context());

        lines.Should().HaveCount(2);
        lines.Single(line => line.OrderTaskId == otherTask).Origin.Should().Be(InvoiceLineOrigin.OrderPosition);
        lines.Single(line => line.OrderTaskId == otherTask).Factor.Should().Be(3m);
    }

    [Fact]
    public void F15_Eine_Regel_fuer_fakturierbar_Untergrenzen_aus_der_Einstellung_und_Status_99_nie()
    {
        var options = new InvoiceBillingOptions(21, 21, true);
        var salesTooEarly = _world.Position(_world.SalesItemId, PriceLineKind.Sales, status: 20);
        var salesDelivered = _world.Position(_world.SalesItemId, PriceLineKind.Sales, status: 21, quantity: 5m, delivered: 3m);
        var service = _world.Position(_world.ServiceItemId, PriceLineKind.Service, status: 15, quantity: 5m);
        var taken = _world.Position(_world.ServiceItemId, PriceLineKind.Service, status: 35, invoiceId: Guid.NewGuid());
        var closed = _world.Position(_world.ServiceItemId, PriceLineKind.Service, status: 99);

        var lines = InvoiceLineProposal.Build([salesTooEarly, salesDelivered, service, taken, closed], [], [], Context(options));

        lines.Select(line => line.OrderPositionId).Should().BeEquivalentTo(new Guid?[] { salesDelivered.PositionId, service.PositionId });

        // R-21: Verkauf mit gelieferter Menge, übrige mit bestellter Menge, wenn nichts geliefert ist.
        lines.Single(line => line.OrderPositionId == salesDelivered.PositionId).Quantity.Should().Be(3m);
        lines.Single(line => line.OrderPositionId == service.PositionId).Quantity.Should().Be(5m);
    }

    [Fact]
    public void Positionen_der_eigenen_Rechnung_bleiben_im_Vorschlag()
    {
        var invoiceId = Guid.NewGuid();
        var own = _world.Position(_world.SalesItemId, PriceLineKind.Sales, status: 35, invoiceId: invoiceId);

        InvoiceLineProposal.Build([own], [], [], Context(invoiceId: invoiceId)).Should().ContainSingle();
        InvoiceLineProposal.Build([own], [], [], Context()).Should().BeEmpty();
    }

    [Fact]
    public void Rabatt_des_Auftrags_geht_dem_Rabatt_der_Position_vor_und_der_Stichtag_folgt_der_Liste()
    {
        var position = _world.Position(_world.SalesItemId, PriceLineKind.Sales) with { DiscountPercent = 5m };
        var changedDate = InvoiceWorld.Today.AddDays(-1);

        var withOrderDiscount = InvoiceLineProposal.Build(
            [position],
            [],
            [],
            Context(dates: new Dictionary<Guid, DateOnly?> { [_world.TaskId] = changedDate }, orders: _world.OrderHeader(_world.ChfId, discount: 10m)));
        var withoutOrderDiscount = InvoiceLineProposal.Build([position], [], [], Context());

        withOrderDiscount[0].DiscountPercent.Should().Be(10m);
        withOrderDiscount[0].ServiceDate.Should().Be(changedDate, "das in der Liste geänderte Datum gilt als Stichtag (R-14, R-41)");
        withoutOrderDiscount[0].DiscountPercent.Should().Be(5m);
        withoutOrderDiscount[0].ServiceDate.Should().Be(position.TaskDateFrom);
        withoutOrderDiscount[0].VatCodeId.Should().Be(_world.VatId, "der MwSt.-Code des Kopfs ist die Vorgabe (R-40)");
        withoutOrderDiscount[0].OrderReference.Should().Be("Ref. 4711");
    }

    [Fact]
    public void Fremdwaehrungspreis_des_Auftrags_gilt_nur_bei_gleicher_Waehrung()
    {
        var position = _world.Position(_world.SalesItemId, PriceLineKind.Sales, price: 100m) with { UnitPriceForeign = 107.01m };

        var same = InvoiceLineProposal.Build([position], [], [], Context(orders: _world.OrderHeader(_world.ChfId)));
        var other = InvoiceLineProposal.Build([position], [], [], Context(orders: _world.OrderHeader(_world.EurId, 0.9345m)));

        same[0].UnitPriceForeign.Should().Be(107.01m);
        other[0].UnitPriceForeign.Should().Be(0m, "die Rechnung rechnet den Fremdwährungspreis dann aus dem Kurs (R-46)");
    }

    [Fact]
    public void Versicherung_bei_Lagermiete_erhaelt_Art_und_Periode_der_Lagermiete()
    {
        var rentItem = Guid.NewGuid();
        var feeItem = Guid.NewGuid();
        var rent = _world.Position(rentItem, PriceLineKind.WarehouseRent, quantity: 12m, factor: 3m, price: 8m);
        var fee = _world.Position(feeItem, PriceLineKind.Fee, quantity: 1m, factor: 0m, price: 15m);
        var otherOrderFee = _world.Position(feeItem, PriceLineKind.Fee, quantity: 1m, price: 15m, taskId: Guid.NewGuid(), taskNumber: 1, orderId: Guid.NewGuid(), orderNumber: 30000002);

        var lines = InvoiceLineProposal.Build([rent, fee, otherOrderFee], [], [], Context());

        var insured = lines.Single(line => line.OrderPositionId == fee.PositionId);
        insured.Kind.Should().Be(PriceLineKind.Service);
        insured.Factor.Should().Be(3m);
        lines.Single(line => line.OrderPositionId == otherOrderFee.PositionId).Kind.Should().Be(PriceLineKind.Fee, "nur Gebühren desselben Auftrags (R-25)");
    }

    [Fact]
    public void Mietperioden_aus_dem_Mietkonto_ersetzen_die_Mietposition_des_Auftrags()
    {
        var rentItem = Guid.NewGuid();
        var position = _world.Position(rentItem, PriceLineKind.Rent, quantity: 10m, factor: 1m, price: 2m);
        var first = new RentPeriodLine(_world.OrderId, _world.TaskId, Guid.NewGuid(), rentItem, 10m, 1m, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), false, false);
        var second = new RentPeriodLine(_world.OrderId, _world.TaskId, Guid.NewGuid(), rentItem, 10m, 0.5m, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 15), true, true);

        var lines = InvoiceLineProposal.Build([position], [], [first, second], Context());

        lines.Should().ContainSingle();
        var line = lines[0];
        line.Origin.Should().Be(InvoiceLineOrigin.RentAccount);
        line.Quantity.Should().Be(10m);
        line.Factor.Should().Be(1.5m);
        line.DateFrom.Should().Be(new DateOnly(2026, 10, 1));
        line.DateTo.Should().Be(new DateOnly(2026, 11, 15));
        line.IsFinalInvoice.Should().BeTrue();
        line.HasReturns.Should().BeTrue();
        line.Periods.Should().HaveCount(2);
        line.OrderPositionId.Should().Be(position.PositionId);
        line.ServiceDate.Should().Be(new DateOnly(2026, 10, 1), "Stichtag der Mietposition ist ihr «Datum (Von)» (R-41)");
    }
}
