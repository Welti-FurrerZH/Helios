using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Domain.OfferPositions;

public static partial class OfferPricingMapping
{
    /// <summary>
    /// Kopf des Rechenkerns aus der Offerte (Signatur Entwurf 8.2). Rabattstufen 2 bis 4 sind 0,
    /// ohne Fremdwährung ist der Kurs 1; Einzelheiten bei <see cref="ToPriceHeader(OfferPricingTerms, bool)"/>.
    /// </summary>
    /// <param name="offer">Die Offerte.</param>
    /// <param name="homeCurrencyIsChf">Die Hauswährung ist CHF.</param>
    public static PriceHeader ToPriceHeader(Offer offer, bool homeCurrencyIsChf) =>
        ToPriceHeader(Terms(offer), homeCurrencyIsChf);

    /// <summary>Die Angaben des Offertkopfs, die in die Rechnung eingehen (Entwurf 3.2).</summary>
    /// <param name="offer">Die Offerte.</param>
    public static OfferPricingTerms Terms(Offer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);

        return new OfferPricingTerms(
            offer.DiscountPercent,
            offer.CurrencyId,
            offer.ExchangeRate,
            offer.IsFlatRate,
            offer.FlatTotal,
            offer.FlatTotalForeign);
    }
}
