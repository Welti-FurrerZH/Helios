using FluentAssertions;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Rental;

/// <summary>
/// Nachprüfung W1/MV 1: Die Kopie einer fakturierten Mietposition nach dem Transfer (Mietkonto R-66,
/// <c>TransferRentalOrder</c>) trägt den Status der Quelle (40, oder 99) ohne Rechnungsbezug. Sie kommt
/// nicht in den Vorschlag der Einzelrechnung; mit Status 30 würde sie als gewöhnliche Auftragsposition
/// ein zweites Mal verrechnet, obwohl das Mietkonto die Perioden weiter fakturiert.
/// </summary>
public sealed class TransferredRentCopyProposalTests
{
    private readonly InvoiceWorld _world = new();

    private InvoiceLineProposalContext Context() =>
        new(
            new Dictionary<Guid, DateOnly?>(),
            new[] { _world.OrderHeader(_world.ChfId) }.ToDictionary(order => order.OrderId),
            _world.ChfId,
            _world.VatId,
            InvoiceBillingOptions.Default,
            null);

    [Theory]
    [InlineData(40)]
    [InlineData(99)]
    public void Die_Kopie_mit_dem_Status_der_Quelle_kommt_nicht_in_den_Vorschlag(int copiedStatus)
    {
        // 10 Stück × Faktor 1 × 50; im Mietkonto fakturiert bis 31.03., Transfer am 10.04.; Periodenende 10.04.:
        // Das Mietkonto liefert keine Periode (die erste Zelle endet am 15.04.).
        var copy = _world.Position(Guid.NewGuid(), PriceLineKind.Rent, status: copiedStatus, quantity: 10m, delivered: 10m, factor: 1m, price: 50m);

        var lines = InvoiceLineProposal.Build([copy], [], [], Context());

        lines.Should().BeEmpty("die Miete fakturiert allein das Mietkonto über seine Perioden");
    }

    [Fact]
    public void Mit_Status_30_waere_die_Kopie_ein_zweites_Mal_verrechnet()
    {
        var copy = _world.Position(Guid.NewGuid(), PriceLineKind.Rent, status: 30, quantity: 10m, delivered: 10m, factor: 1m, price: 50m);

        var lines = InvoiceLineProposal.Build([copy], [], [], Context());

        var line = lines.Should().ContainSingle().Subject;
        line.Origin.Should().Be(InvoiceLineOrigin.OrderPosition, "Stufen 4 und 5: gewöhnliche Auftragsposition ohne Mietperiode");
        (line.Quantity * line.Factor * line.UnitPrice).Should().Be(500m);
    }
}
