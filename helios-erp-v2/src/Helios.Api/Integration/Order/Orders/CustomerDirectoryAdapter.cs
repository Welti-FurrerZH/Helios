using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Order.Orders;

/// <summary>
/// Adapter des Ports <see cref="ICustomerDirectory"/> (Auftrag → Kunden; Paket A3, Entwurf Auftrag
/// 6.1): fragt das Modul Kunden nur über <see cref="GetCustomerOption"/> ab und übersetzt dessen
/// Auswahlzeile. Keine Fachregel.
/// </summary>
/// <remarks>
/// <para>
/// Der Port kennt kein Kennzeichen «gelöscht»: Ein gelöschter Kunde gilt als nicht aktiv, damit ein
/// neuer Auftrag ihn nicht wählt; bestehende Aufträge behalten ihn.
/// </para>
/// <para>
/// Ein unbekannter Kunde ist <c>null</c>. Jeder andere Fehler der Abfrage ist unerwartet und bricht
/// mit einer Ausnahme ab, statt still als «kein Kunde» zu gelten (Muster der Leseports des Dossiers).
/// </para>
/// </remarks>
internal sealed class CustomerDirectoryAdapter(ISender sender) : ICustomerDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<CustomerReference?> GetAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (customerId == Guid.Empty)
        {
            return null;
        }

        var result = await sender.Send(new GetCustomerOption(customerId), cancellationToken);
        if (result.IsSuccess)
        {
            var customer = result.Value;
            return new CustomerReference(
                customer.Id,
                customer.Number,
                customer.Name,
                customer.AddressId,
                customer.CurrencyId,
                customer.PriceListId,
                customer.PaymentTermNumber,
                customer.IsBlocked,
                customer.IsActive && !customer.IsDeleted);
        }

        if (result.HasError<NotFoundError>())
        {
            return null;
        }

        var codes = result.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name);
        throw new InvalidOperationException($"Die Abfrage {nameof(GetCustomerOption)} ist unerwartet gescheitert ({string.Join(", ", codes)}).");
    }
}
