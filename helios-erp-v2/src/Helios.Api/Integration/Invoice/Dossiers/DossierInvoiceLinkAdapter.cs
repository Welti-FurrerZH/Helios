using FluentResults;
using Helios.Modules.Invoice.Application.Invoices;
using MediatR;

namespace Helios.Api.Integration.Invoice.Dossiers;

/// <summary>
/// Umsetzung von <see cref="IDossierInvoiceLink"/>: fragt das Modul Rechnung nur über dessen Angebote
/// <see cref="GetDossierInvoiceFacts"/> und <see cref="FindDossierIdsByInvoiceNumber"/> (Entwurf
/// Rechnung 8.4; nur Anmeldung, ohne Route). Eine Fachregel enthält sie nicht; Fehler gehen
/// unverändert an den Adapter des Dossiers.
/// </summary>
internal sealed class DossierInvoiceLinkAdapter(ISender sender) : IDossierInvoiceLink
{
    /// <inheritdoc />
    public async Task<Result<DossierInvoiceLinkFacts>> GetFactsAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        var facts = await sender.Send(new GetDossierInvoiceFacts(dossierId), cancellationToken);
        return facts.IsFailed
            ? Result.Fail<DossierInvoiceLinkFacts>(facts.Errors)
            : Result.Ok(new DossierInvoiceLinkFacts(facts.Value.InvoiceCount, facts.Value.LatestInvoiceDate));
    }

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<Guid>>> FindDossierIdsAsync(long? numberFrom, long? numberTo, int limit, CancellationToken cancellationToken) =>
        sender.Send(new FindDossierIdsByInvoiceNumber(numberFrom, numberTo, limit), cancellationToken);
}
