using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Project.Core;

/// <summary>
/// Adapter des Ports <see cref="IDossierCustomerReader"/> (Dossier → Kunden; Geschäftskern-Vertrag
/// M-4): fragt das Modul Kunden nur über MediatR ab und übersetzt dessen Auswahlzeilen. Eine
/// Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Der Port meldet einen unbekannten Kunden als <c>null</c> bzw. lässt ihn in der Liste weg
/// (Vertrag K-4). Jeder andere Fehler der Abfrage ist unerwartet (die Befehle des Dossiers
/// verlangen schon eine Anmeldung) und bricht mit einer Ausnahme ab, statt still als «kein Kunde» zu
/// gelten.
/// </remarks>
internal sealed class DossierCustomerReaderAdapter(ISender sender) : IDossierCustomerReader
{
    public bool IsAvailable => true;

    public async Task<DossierCustomerInfo?> FindAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (customerId == Guid.Empty)
        {
            return null;
        }

        var result = await sender.Send(new GetCustomerOption(customerId), cancellationToken);
        if (result.IsSuccess)
        {
            return ToInfo(result.Value);
        }

        if (result.HasError<NotFoundError>())
        {
            return null;
        }

        throw IntegrationFailure.Of(nameof(GetCustomerOption), result);
    }

    public async Task<IReadOnlyList<DossierCustomerInfo>> FindManyAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(customerIds);
        var wanted = customerIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        // Ein Aufruf je 200 Ids (Vertrag K-2, K-6).
        var found = new List<DossierCustomerInfo>(wanted.Count);
        foreach (var chunk in wanted.Chunk(ListCustomerOptionsByIds.MaxIds))
        {
            var result = await sender.Send(new ListCustomerOptionsByIds(chunk), cancellationToken);
            if (result.IsFailed)
            {
                throw IntegrationFailure.Of(nameof(ListCustomerOptionsByIds), result);
            }

            found.AddRange(result.Value.Select(ToInfo));
        }

        return found;
    }

    private static DossierCustomerInfo ToInfo(CustomerOptionDto customer) =>
        new(customer.Id, customer.Number, customer.Name, customer.IsActive, customer.IsBlocked, customer.IsDeleted);
}
