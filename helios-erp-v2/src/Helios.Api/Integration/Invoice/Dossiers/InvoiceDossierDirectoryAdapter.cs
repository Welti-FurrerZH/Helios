using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierIntegration;
using MediatR;

namespace Helios.Api.Integration.Invoice.Dossiers;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceDossierDirectory"/> (P-R2, Rechnung → Dossier; Entwurf
/// Rechnung 6.1): fragt das Modul Projekte nur über <see cref="GetDossierSummaries"/> und übersetzt
/// die Kurzangabe. Eine Fachregel enthält er nicht: Ob ein Dossier gesperrt ist, sagt das Dossier
/// (<see cref="DossierSummaryDto.IsLocked"/>, Vertrag 2.9).
/// </summary>
/// <remarks>
/// Ein Aufruf mit allen Ids, über 200 Ids aufgeteilt (Vertrag K-2, K-6). Gelöschte und gesperrte
/// Dossiers werden geliefert (K-4), unbekannte fehlen. Der Port kennt kein <c>Result</c>: Ein Fehler
/// der Abfrage ist unerwartet und bricht mit einer Ausnahme ab.
/// </remarks>
internal sealed class InvoiceDossierDirectoryAdapter(ISender sender) : IInvoiceDossierDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<InvoiceDossier?> GetAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        if (dossierId == Guid.Empty)
        {
            return null;
        }

        var found = await GetManyAsync([dossierId], cancellationToken);
        return found.FirstOrDefault(dossier => dossier.Id == dossierId);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceDossier>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var result = new List<InvoiceDossier>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(ids))
        {
            var summaries = await sender.Send(new GetDossierSummaries(chunk), cancellationToken);
            if (summaries.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(GetDossierSummaries), summaries);
            }

            result.AddRange(summaries.Value.Select(summary => new InvoiceDossier(
                summary.Id,
                summary.Number,
                summary.Name2,
                summary.DepartmentId,
                summary.BranchId,
                summary.CustomerId,
                summary.Responsibles,
                summary.IsLocked,
                summary.ClosingDate,
                summary.IsDeleted)));
        }

        return result;
    }
}
