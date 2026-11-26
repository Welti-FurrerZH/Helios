using FluentResults;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferHandover;
using MediatR;

namespace Helios.Api.Integration.Project.Business;

/// <summary>
/// Adapter des Ports <see cref="IDossierQuotationWriter"/> (P-7, Dossier → Offerte; Geschäftskern-Vertrag
/// 2.5, Paket V3-D): schickt der Offerte <see cref="AssignOfferCustomer"/> und reicht ihr Ergebnis
/// unverändert durch. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Nachmeldung (Vertrag S-2): Das Dossier ruft den Port als letzten Schritt von <c>CreateDossier</c>.
/// Der Befehl der Offerte ist wiederholbar und ohne Wirkung, wenn die Offerte schon einen Kunden trägt,
/// gelöscht oder unbekannt ist; mit seiner Speicherklammer speichert er auch das neue Dossier.
/// </remarks>
internal sealed class DossierQuotationWriterAdapter(ISender sender) : IDossierQuotationWriter
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public Task<Result> AssignCustomerAsync(Guid quotationId, Guid customerId, CancellationToken cancellationToken) =>
        sender.Send(new AssignOfferCustomer(quotationId, customerId), cancellationToken);
}
