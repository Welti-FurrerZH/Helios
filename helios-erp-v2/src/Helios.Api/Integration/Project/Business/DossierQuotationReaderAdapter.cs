using Helios.Api.Integration.Project.Core;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferHandover;
using MediatR;

namespace Helios.Api.Integration.Project.Business;

/// <summary>
/// Adapter des Ports <see cref="IDossierQuotationReader"/> (P-6, Dossier → Offerte; Geschäftskern-Vertrag
/// 2.5, Paket V3-D): fragt das Modul Offerten nur über <see cref="GetOfferSummaries"/> und übersetzt die
/// Kurzangabe. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Die Kurzangaben enthalten auch gelöschte Offerten (Vertrag K-4); der Port meldet sie mit
/// <see cref="DossierQuotationInfo.IsDeleted"/>, und das Dossier entscheidet. Eine unbekannte Offerte
/// fehlt in der Antwort und ist <c>null</c>. Jeder Fehler der Abfrage ist unerwartet und bricht mit
/// einer Ausnahme ab, statt still als «keine Offerte» zu gelten (Muster der Leseports des Dossiers).
/// </remarks>
internal sealed class DossierQuotationReaderAdapter(ISender sender) : IDossierQuotationReader
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<DossierQuotationInfo?> FindAsync(Guid quotationId, CancellationToken cancellationToken)
    {
        if (quotationId == Guid.Empty)
        {
            return null;
        }

        var result = await sender.Send(new GetOfferSummaries([quotationId]), cancellationToken);
        if (result.IsFailed)
        {
            throw IntegrationFailure.Of(nameof(GetOfferSummaries), result);
        }

        var offer = result.Value.FirstOrDefault(candidate => candidate.Id == quotationId);
        return offer is null
            ? null
            : new DossierQuotationInfo(offer.Id, offer.Number, offer.DepartmentId, offer.BranchId, offer.CustomerId, offer.IsDeleted);
    }
}
