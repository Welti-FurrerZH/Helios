using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Quotation.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferHandover;

/// <summary>
/// Adapter des Ports P-8 <see cref="IOfferDossierDirectory"/> (Offerte → Dossier; Geschäftskern-Vertrag
/// 2.5, M-4; Paket V3-O): fragt das Dossier nur über MediatR mit <see cref="FindDossiersByQuotation"/>
/// und übersetzt dessen Kurzangaben in <see cref="OfferDossierRef"/>. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// <para>
/// Benutzt von der Löschsperre der Offerte (<c>OfferHandoverDeletionGuard</c>, Vertrag 2.2, Annahme
/// N-3) und von <c>GetOfferCapabilities</c> (<see cref="IsAvailable"/>, Vertrag M-7).
/// </para>
/// <para>
/// Der Port verspricht nur nicht gelöschte Dossiers; die Abfrage liefert nur solche, der Adapter lässt
/// gelöschte trotzdem weg, damit eine Änderung der Abfrage die Löschsperre nicht still verschärft
/// (Vertrag K-4: die Kurzangabe trägt <c>IsDeleted</c>). Jeder Fehler der Abfrage ist unerwartet (der
/// Aufrufer ist angemeldet) und bricht mit einer Ausnahme ab, statt als «kein Dossier» zu gelten.
/// </para>
/// </remarks>
internal sealed class OfferDossierDirectoryAdapter(ISender sender) : IOfferDossierDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<OfferDossierRef>> FindDossiersAsync(Guid offerId, CancellationToken cancellationToken)
    {
        // Die leere Id lehnt die Abfrage als Eingabefehler ab; eine solche Offerte gibt es nicht.
        if (offerId == Guid.Empty)
        {
            return [];
        }

        var result = await sender.Send(new FindDossiersByQuotation(offerId), cancellationToken);
        if (result.IsFailed)
        {
            throw OfferHandoverIntegrationFailure.Of(nameof(FindDossiersByQuotation), result);
        }

        return result.Value
            .Where(dossier => !dossier.IsDeleted)
            .Select(dossier => new OfferDossierRef(dossier.Id, dossier.Number, dossier.IsLocked))
            .ToList();
    }
}
