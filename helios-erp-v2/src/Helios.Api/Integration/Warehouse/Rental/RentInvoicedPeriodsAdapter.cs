using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Invoice.Application.Rental;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Rental;

/// <summary>
/// <see cref="IRentInvoicedPeriods"/> (Entwurf Mietkonto 6.3; Gesamtplan 3.2, 3.6): «fakturiert bis» je
/// Position über <see cref="ListRentLineBillings"/> (VM-4), je Abfrage höchstens 200 Ids. Eine Fachregel
/// enthält er nicht; der Port kennt kein <c>Result</c>, ein Fehler der Rechnung bricht mit einer Ausnahme ab.
/// </summary>
internal sealed class RentInvoicedPeriodsAdapter(ISender sender) : IRentInvoicedPeriods
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<RentLineBilling>> GetAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken)
    {
        var result = new List<RentLineBilling>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(rentAccountLineIds))
        {
            var billings = await sender.Send(new ListRentLineBillings(chunk), cancellationToken);
            if (billings.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListRentLineBillings), billings);
            }

            result.AddRange(billings.Value.Select(billing => new RentLineBilling(
                billing.RentAccountLineId,
                billing.BilledThrough,
                billing.LastInvoiceId,
                billing.LastIsFinal)));
        }

        return result;
    }
}
