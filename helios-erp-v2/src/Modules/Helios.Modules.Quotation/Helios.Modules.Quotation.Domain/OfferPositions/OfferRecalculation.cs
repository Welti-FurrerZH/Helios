using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Domain.OfferPositions;

/// <summary>Ergebnis einer Rechnung der Offerte: die Ergebnisse des Rechenkerns unverändert.</summary>
/// <param name="Prices">Zeilen und Summen (<see cref="PriceCalculator.Calculate"/>).</param>
/// <param name="Vat">MwSt. (<see cref="VatCalculator.Calculate"/>).</param>
public sealed record OfferRecalculationResult(PriceCalculation Prices, VatCalculation Vat);

/// <summary>
/// Rechen-Anbindung der Offerte an den gemeinsamen Rechenkern (Vertrag 4.4, Entwurf Offerte 4.2
/// bis 4.5). Bereitet die Positionen nach den Regeln des Moduls vor, lässt den Kern rechnen und
/// schreibt das Ergebnis in Positionen und Summen. Reine Funktion ohne Datenbank, Uhr und Benutzer.
/// </summary>
public static class OfferRecalculation
{
    /// <summary>
    /// Rechnet die Offerte neu. Ablauf:
    /// <list type="number">
    /// <item>Wurde der Gesamtrabatt seit der letzten Rechnung von ≠ 0 auf 0 gesetzt, trägt jede
    /// berechtigte Position den Rabatt 0 (Vertrag RK-7).</item>
    /// <item>Ohne Fremdwährung trägt jede Position als Preis in Fremdwährung ihren Preis (RK-11).
    /// Haben Währung oder Kurs seit der letzten Rechnung gewechselt, wird der Preis in
    /// Fremdwährung jeder Position neu gebildet: <c>pf = R2(p / k)</c> (Entwurf 4.5).</item>
    /// <item>Kopf und Zeilen über <see cref="OfferPricingMapping"/>, dann
    /// <see cref="PriceCalculator.Calculate"/> und <see cref="VatCalculator.Calculate"/>.</item>
    /// <item>Jede Position übernimmt ihr Ergebnis (gespeichert wird <c>r*</c>), die Summen das
    /// Gesamtergebnis.</item>
    /// </list>
    /// </summary>
    /// <param name="terms">Die Angaben des Kopfs, wie sie jetzt gelten.</param>
    /// <param name="homeCurrencyIsChf">Die Hauswährung ist CHF (5 Rappen).</param>
    /// <param name="positions">Alle nicht gelöschten Positionen der Offerte; sie werden geändert.</param>
    /// <param name="isOptionStage">Gibt zu einer Etappe an, ob sie als Option gekennzeichnet ist.</param>
    /// <param name="totals">Die Summen der Offerte; sie werden geändert.</param>
    /// <param name="vatRatePercentByCode">Satz je MwSt.-Code am Offertdatum; fehlender Schlüssel oder <c>null</c> = kein Satz.</param>
    /// <param name="options">Die Schalter des Rechenkerns (vom Host eingetragen).</param>
    /// <param name="calculatedAt">Zeitpunkt der Rechnung.</param>
    /// <returns>Die Ergebnisse des Rechenkerns.</returns>
    public static OfferRecalculationResult Recalculate(
        OfferPricingTerms terms,
        bool homeCurrencyIsChf,
        IReadOnlyList<OfferPosition> positions,
        Func<Guid, bool> isOptionStage,
        OfferTotals totals,
        IReadOnlyDictionary<Guid, decimal?> vatRatePercentByCode,
        PricingOptions options,
        DateTimeOffset calculatedAt)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(isOptionStage);
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(vatRatePercentByCode);
        ArgumentNullException.ThrowIfNull(options);

        var previous = totals.CalculatedTerms(terms);
        PrepareLines(terms, previous, positions, renewForeignPrices: !totals.HasCalculation);

        var header = OfferPricingMapping.ToPriceHeader(terms, homeCurrencyIsChf);
        var lines = positions.Select(position => OfferPricingMapping.ToPriceLine(position, isOptionStage(position.StageId))).ToList();

        var prices = PriceCalculator.Calculate(header, lines, options);
        var vat = VatCalculator.Calculate(header, prices, lines, vatRatePercentByCode, options);

        for (var index = 0; index < positions.Count; index++)
        {
            positions[index].ApplyCalculation(prices.Lines[index]);
        }

        totals.Apply(terms, prices, vat, calculatedAt);
        return new OfferRecalculationResult(prices, vat);
    }

    /// <summary>
    /// Schritte 1 und 2 von <see cref="Recalculate"/>: Rabatt nach RK-7 und Preise in
    /// Fremdwährung nach RK-11 und Entwurf 4.5. Rechnet keine Beträge.
    /// </summary>
    /// <param name="terms">Die Angaben des Kopfs, wie sie jetzt gelten.</param>
    /// <param name="previous">Die Angaben, mit denen zuletzt gerechnet wurde.</param>
    /// <param name="positions">Die Positionen; sie werden geändert.</param>
    /// <param name="renewForeignPrices">
    /// Die Preise in Fremdwährung in jedem Fall aus den Preisen bilden, z. B. weil die Offerte noch
    /// nie gerechnet wurde.
    /// </param>
    public static void PrepareLines(
        OfferPricingTerms terms,
        OfferPricingTerms previous,
        IReadOnlyList<OfferPosition> positions,
        bool renewForeignPrices = false)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(positions);

        if (previous.DiscountPercent != 0m && terms.DiscountPercent == 0m)
        {
            foreach (var position in positions)
            {
                var line = OfferPricingMapping.ToPriceLine(position, isOptionStage: false);
                position.ChangeDiscountPercent(PriceLineCalculator.DiscountPercentAfterHeaderDiscountCleared(line));
            }
        }

        var rateChanged = previous.CurrencyId != terms.CurrencyId
            || previous.EffectiveExchangeRate != terms.EffectiveExchangeRate;
        if (!terms.HasForeignCurrency || rateChanged || renewForeignPrices)
        {
            foreach (var position in positions)
            {
                position.ChangeUnitPriceForeign(OfferPricingMapping.ForeignUnitPrice(position.UnitPrice, terms));
            }
        }
    }
}
