using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Invoice.Customers;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceCustomerDirectory"/> (P-R3, Rechnung → Kunde; Entwurf
/// Rechnung 6.1): fragt das Modul Kunden nur über <see cref="GetCustomerOption"/> und
/// <see cref="ListCustomerOptionsByIds"/> und übersetzt den Eintrag der Auswahl. Eine Fachregel
/// enthält er nicht.
/// </summary>
/// <remarks>
/// Listen in einem Aufruf, über 200 Ids aufgeteilt (Vertrag K-2, K-6). Ein unbekannter Kunde ist
/// <c>null</c> bzw. fehlt; jeder andere Fehler ist unerwartet und bricht mit einer Ausnahme ab.
/// </remarks>
internal sealed class InvoiceCustomerDirectoryAdapter(ISender sender) : IInvoiceCustomerDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<InvoiceCustomer?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            return null;
        }

        var customer = await sender.Send(new GetCustomerOption(id), cancellationToken);
        if (customer.IsSuccess)
        {
            return ToCustomer(customer.Value);
        }

        return customer.HasError<NotFoundError>()
            ? null
            : throw InvoiceIntegrationFailure.Of(nameof(GetCustomerOption), customer);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceCustomer>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var result = new List<InvoiceCustomer>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(ids))
        {
            var customers = await sender.Send(new ListCustomerOptionsByIds(chunk), cancellationToken);
            if (customers.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListCustomerOptionsByIds), customers);
            }

            result.AddRange(customers.Value.Select(ToCustomer));
        }

        return result;
    }

    private static InvoiceCustomer ToCustomer(CustomerOptionDto customer) =>
        new(
            customer.Id,
            customer.Number,
            customer.Name,
            customer.AddressId,
            customer.InvoiceAddressId,
            customer.CurrencyId,
            customer.PaymentTermNumber,
            customer.DiscountPercent,
            customer.AccountProposalNumber,
            customer.PriceListId,
            customer.IsActive,
            customer.IsBlocked,
            customer.IsDeleted);
}
