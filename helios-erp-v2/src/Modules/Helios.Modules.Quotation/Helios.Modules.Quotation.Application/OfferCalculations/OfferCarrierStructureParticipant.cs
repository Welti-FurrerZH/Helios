using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;

namespace Helios.Modules.Quotation.Application.OfferCalculations;

/// <summary>
/// Verkehrsträger und Kalkulation folgen den Änderungen an der Struktur der Offerte (Entwurf 8.1,
/// <see cref="IOfferStructureParticipant"/>). Fügt seine Änderungen nur dem Kontext hinzu;
/// gespeichert wird mit dem auslösenden Befehl.
/// </summary>
public sealed class OfferCarrierStructureParticipant(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources) : IOfferStructureParticipant
{
    /// <summary>
    /// Kopie der Offerte (Entwurf 5.5): Verkehrsträger ohne Kalkulationszeilen, Summen 0, «Drucken»
    /// aus, nicht genehmigt (<c>usp_QUOT_CopyQuotation.sql:461-472</c>). Gilt für die Kopie von Hand
    /// und für das Nachfassen.
    /// </summary>
    public async Task OfferCopiedAsync(OfferCopyContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        var source = await carriers.ListByOfferForReadingAsync(context.Source, ct);
        foreach (var carrier in source)
        {
            await carriers.AddAsync(carrier.CopyForOffer(OfferCarrierId.New(), context.Target), ct);
        }
    }

    /// <summary>
    /// Kopie einer Etappe: Die Kalkulation hängt nicht an Etappen; eine Zeile bleibt der alten Etappe
    /// zugeordnet (Annahme: Das Original kopiert den Filtertext <c>strSupplier</c> nicht mit).
    /// </summary>
    public Task StageCopiedAsync(OfferId offerId, OfferStageId source, OfferStageId target, CancellationToken ct) =>
        Task.CompletedTask;

    /// <summary>Löschen einer Etappe: Ihre Zuordnung zu Kalkulationszeilen entfällt, danach wird neu gerechnet.</summary>
    public async Task StageRemovedAsync(OfferId offerId, OfferStageId stage, CancellationToken ct)
    {
        var list = await carriers.ListByOfferAsync(offerId, ct);
        var changed = list.Where(carrier => carrier.RemoveStage(stage)).ToList();
        if (changed.Count == 0)
        {
            return;
        }

        var offer = await offers.FindAsync(offerId, ct);
        if (offer is not null)
        {
            var context = await sources.GetContextAsync(offerId, offer.OfferDate, ct);
            foreach (var carrier in changed)
            {
                carrier.Recalculate(context);
            }
        }

        foreach (var carrier in changed)
        {
            carriers.Update(carrier);
        }
    }
}
