using FluentAssertions;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Nachzug;

/// <summary>
/// Nachzug N2, Punkt 2 (R-82; Befund serie/B4; D-serie offen 3): Auch in der Einzelrechnung hat eine
/// Mietposition aus dem Mietkonto (Stufe 3 des Vorschlags) mindestens die Mindestmenge des Artikels, wie
/// im Original (<c>usp_INVOv2_InitNewInvoiceDetail.sql:587</c>) und wie in der Serie.
/// </summary>
public sealed class MindestmengeEinzelrechnungTests
{
    private readonly InvoiceWorld _world = new();

    private InvoiceLineProposalContext Context(params InvoiceItem[] items) =>
        new(
            new Dictionary<Guid, DateOnly?>(),
            new[] { _world.OrderHeader(_world.ChfId) }.ToDictionary(order => order.OrderId),
            _world.ChfId,
            _world.VatId,
            new InvoiceBillingOptions(15, 15, false),
            null,
            items.ToDictionary(item => item.Id));

    private static InvoiceItem RentItem(Guid id, decimal minQuantity) =>
        new(id, "5000", "Umzugsbox", 1, PriceLineKind.Rent, null, true, false, false, false, true, minQuantity);

    private RentPeriodLine Period(Guid itemId, decimal quantity, decimal period, int month) =>
        new(_world.OrderId, _world.TaskId, Guid.NewGuid(), itemId, quantity, period, new DateOnly(2026, month, 1), new DateOnly(2026, month, 28), false, false);

    [Fact]
    public void Die_Mietposition_hat_mindestens_die_Mindestmenge_die_Perioden_behalten_die_tatsaechliche_Menge()
    {
        var rentItem = Guid.NewGuid();
        var position = _world.Position(rentItem, PriceLineKind.Rent, quantity: 3m, factor: 1m, price: 2m);

        var lines = InvoiceLineProposal.Build([position], [], [Period(rentItem, 3m, 1m, 10), Period(rentItem, 3m, 0.5m, 11)], Context(RentItem(rentItem, 10m)));

        var line = lines.Should().ContainSingle().Which;
        line.Origin.Should().Be(InvoiceLineOrigin.RentAccount);
        line.Quantity.Should().Be(10m, "R-82: mindestens die Mindestmenge (Original :587)");
        line.Factor.Should().Be(1.5m, "Stunden/Periode aus der tatsächlichen Menge");
        line.Periods.Should().HaveCount(2).And.OnlyContain(period => period.Quantity == 3m);
    }

    [Fact]
    public void Ueber_der_Mindestmenge_und_ohne_bekannten_Artikel_gilt_die_Menge_der_Perioden()
    {
        var above = Guid.NewGuid();
        var unknown = Guid.NewGuid();

        var lines = InvoiceLineProposal.Build(
            [_world.Position(above, PriceLineKind.Rent, quantity: 12m), _world.Position(unknown, PriceLineKind.Rent, quantity: 4m)],
            [],
            [Period(above, 12m, 1m, 10), Period(unknown, 4m, 1m, 10)],
            Context(RentItem(above, 10m)));

        lines.Single(line => line.ItemId == above).Quantity.Should().Be(12m);
        lines.Single(line => line.ItemId == unknown).Quantity.Should().Be(4m, "ohne Artikel keine Mindestmenge");
    }
}
