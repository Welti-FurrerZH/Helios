using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;

namespace Helios.Modules.Quotation.Application.OfferPositions;

/// <summary>
/// Folgt den Änderungen am Aufbau der Offerte, die Paket 1 ausführt (Entwurf 8.1,
/// <see cref="IOfferStructureParticipant"/>): kopiert und löscht die Positionen mit ihren
/// Etappen. Speichert nicht selbst; es gilt die Klammer des aufrufenden Befehls.
/// </summary>
public sealed class OfferPositionStructureParticipant(
    IOfferRepository offers,
    IOfferPositionRepository positions,
    IOfferTotalsRepository totals,
    OfferRecalculator recalculator) : IOfferStructureParticipant
{
    /// <summary>
    /// Kopie der Offerte (Entwurf 5.5): jede Position in die zugeordnete Etappe der Kopie, mit
    /// unveränderten Preisen; Positionen einer Etappe ohne Zuordnung werden nicht kopiert. Die
    /// Summen werden mitkopiert (damit gelten Kurs und Gesamtrabatt der Quelle als «zuletzt
    /// gerechnet» und die Preise in Fremdwährung bleiben) und danach mit dem Kopf der Kopie neu
    /// gerechnet, z. B. mit dem MwSt.-Satz am neuen Offertdatum.
    /// </summary>
    public async Task OfferCopiedAsync(OfferCopyContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        var copies = new List<OfferPosition>();
        foreach (var position in await positions.ListByOfferAsync(context.Source, ct))
        {
            if (context.StageMap.TryGetValue(OfferStageId.From(position.StageId), out var targetStage))
            {
                var copy = position.CopyTo(OfferPositionId.New(), context.Target.Value, targetStage.Value);
                await positions.AddAsync(copy, ct);
                copies.Add(copy);
            }
        }

        var sourceTotals = await totals.GetByIdAsync(OfferTotalsId.From(context.Source.Value), ct);
        if (sourceTotals is not null && await totals.GetByIdAsync(OfferTotalsId.From(context.Target.Value), ct) is null)
        {
            await totals.AddAsync(sourceTotals.CopyTo(context.Target.Value), ct);
        }

        await RecalculateAsync(context.Target, copies, ct);
    }

    /// <summary>Kopie einer Etappe (Entwurf 5.3): ihre Positionen in die neue Etappe, danach neu rechnen.</summary>
    public async Task StageCopiedAsync(OfferId offerId, OfferStageId source, OfferStageId target, CancellationToken ct)
    {
        var current = await positions.ListByOfferAsync(offerId, ct);
        var copies = new List<OfferPosition>();
        foreach (var position in current.Where(position => position.StageId == source.Value))
        {
            var copy = position.CopyTo(OfferPositionId.New(), offerId.Value, target.Value);
            await positions.AddAsync(copy, ct);
            copies.Add(copy);
        }

        await RecalculateAsync(offerId, [.. current, .. copies], ct);
    }

    /// <summary>Gelöschte Etappe (Entwurf 5.3): ihre Positionen werden gelöscht, danach neu rechnen.</summary>
    public async Task StageRemovedAsync(OfferId offerId, OfferStageId stage, CancellationToken ct)
    {
        var current = await positions.ListByOfferAsync(offerId, ct);
        var removed = current.Where(position => position.StageId == stage.Value).ToList();
        foreach (var position in removed)
        {
            positions.Remove(position);
        }

        await RecalculateAsync(offerId, current.Where(position => !removed.Contains(position)).ToList(), ct);
    }

    private async Task RecalculateAsync(OfferId offerId, IReadOnlyList<OfferPosition> current, CancellationToken ct)
    {
        var offer = await offers.GetWithStagesAsync(offerId, ct);
        if (offer is not null)
        {
            await recalculator.RecalculateAsync(offer, current, ct);
        }
    }
}
