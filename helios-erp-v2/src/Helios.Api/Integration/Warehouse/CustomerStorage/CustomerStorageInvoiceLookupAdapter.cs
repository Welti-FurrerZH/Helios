using FluentResults;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Warehouse.CustomerStorage;

/// <summary>
/// P-W4 <see cref="ICustomerStorageInvoiceLookup"/> (Entwurf Kundenlager 6.1; Gesamtplan 3.2, Paket KV): Dossiers zu
/// einem Bereich von Rechnungs-Nr. über <see cref="FindDossierIdsByInvoiceNumber"/>. Bereich und Grenze prüft die
/// Rechnung (ohne Nummer keine Dossiers, Grenze 1 bis 10'000); ihre Fehler reicht der Adapter unverändert zurück.
/// </summary>
internal sealed class CustomerStorageInvoiceLookupAdapter(ISender sender) : ICustomerStorageInvoiceLookup
{
    public bool IsAvailable => true;

    public async Task<Result<IReadOnlyList<Guid>>> FindDossierIdsByInvoiceNumberAsync(long? from, long? to, int limit, CancellationToken cancellationToken)
    {
        var found = await sender.Send(new FindDossierIdsByInvoiceNumber(from, to, limit), cancellationToken);
        return found.IsFailed
            ? Result.Fail<IReadOnlyList<Guid>>(found.Errors)
            : Result.Ok<IReadOnlyList<Guid>>([.. found.Value.Where(id => id != Guid.Empty).Distinct()]);
    }
}
