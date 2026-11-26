using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPositions;

/// <summary>
/// Rechnet eine Offerte neu (Umsetzung von <see cref="IOfferRecalculator"/>, Entwurf 8.1/8.2):
/// liest Hauswährung und MwSt.-Sätze am Offertdatum über die Ports und lässt
/// <see cref="OfferRecalculation"/> rechnen. Speichert nicht selbst; das tut die Klammer des
/// Befehls, der rechnen lässt.
/// </summary>
/// <remarks>
/// Fehlen die Ports (Ersatz-Umsetzung) oder melden sie einen Fehler, rechnet die Offerte trotzdem:
/// ohne MwSt.-Sätze (die Codes werden als «ohne Satz» gemeldet) und mit CHF als Hauswährung. Eine
/// Änderung an Positionen oder Kopf scheitert damit nie an einem anderen Modul.
/// </remarks>
public sealed class OfferRecalculator(
    IOfferRepository offers,
    IOfferPositionRepository positions,
    IOfferTotalsRepository totals,
    IOfferVatRates vatRates,
    IOfferCurrencyRates currencyRates,
    PricingOptions options,
    IDateTimeProvider clock) : IOfferRecalculator
{
    private static readonly IReadOnlyDictionary<Guid, decimal?> NoRates = new Dictionary<Guid, decimal?>();

    /// <inheritdoc />
    public async Task RecalculateAsync(OfferId id, CancellationToken ct)
    {
        var offer = await offers.GetWithStagesAsync(id, ct);
        if (offer is null)
        {
            return;
        }

        var current = await positions.ListByOfferAsync(id, ct);
        await RecalculateAsync(offer, current, ct);
    }

    /// <summary>
    /// Rechnet die Offerte mit genau diesen Positionen neu: Die Befehle dieses Pakets übergeben die
    /// Liste selbst, samt neuen und ohne gelöschte Positionen.
    /// </summary>
    /// <param name="offer">Die Offerte mit ihren Etappen.</param>
    /// <param name="offerPositions">Alle nicht gelöschten Positionen der Offerte.</param>
    /// <param name="ct">Abbruchsignal.</param>
    /// <returns>Die Ergebnisse des Rechenkerns.</returns>
    public async Task<OfferRecalculationResult> RecalculateAsync(Offer offer, IReadOnlyList<OfferPosition> offerPositions, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(offer);
        ArgumentNullException.ThrowIfNull(offerPositions);

        var homeCurrencyIsChf = await HomeCurrencyIsChfAsync(ct);
        var rates = await VatRatesOnAsync(offer.OfferDate, ct);

        var row = await totals.GetByIdAsync(OfferTotalsId.From(offer.Id.Value), ct);
        var isNew = row is null;
        row ??= OfferTotals.Create(offer.Id.Value);

        var optionStages = offer.Stages.Where(stage => stage.IsOption).Select(stage => stage.Id.Value).ToHashSet();
        var result = OfferRecalculation.Recalculate(
            OfferPricingMapping.Terms(offer),
            homeCurrencyIsChf,
            offerPositions,
            optionStages.Contains,
            row,
            rates,
            options,
            clock.UtcNow);

        foreach (var position in offerPositions)
        {
            positions.Update(position);
        }

        if (isNew)
        {
            await totals.AddAsync(row, ct);
        }
        else
        {
            totals.Update(row);
        }

        return result;
    }

    /// <summary>Hauswährung CHF? Unbekannt oder nicht erreichbar gilt als CHF (<see cref="OfferPricingMapping.IsChf"/>).</summary>
    public async Task<bool> HomeCurrencyIsChfAsync(CancellationToken ct)
    {
        var home = await currencyRates.GetHomeCurrencyAsync(ct);
        return OfferPricingMapping.IsChf(home.IsSuccess ? home.Value?.IsoCode : null);
    }

    private async Task<IReadOnlyDictionary<Guid, decimal?>> VatRatesOnAsync(DateOnly date, CancellationToken ct)
    {
        var rates = await vatRates.GetRatesOnAsync(date, ct);
        return rates.IsSuccess ? rates.Value : NoRates;
    }
}
