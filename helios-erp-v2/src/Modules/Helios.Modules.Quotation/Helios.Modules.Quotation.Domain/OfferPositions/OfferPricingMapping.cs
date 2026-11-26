using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Domain.OfferPositions;

/// <summary>
/// Die Angaben des Offertkopfs, die in die Rechnung eingehen (Entwurf Offerte 3.2, 4.3 bis 4.5).
/// </summary>
/// <param name="DiscountPercent">Gesamtrabatt in Prozent (Altsystem <c>decDiscount</c>).</param>
/// <param name="CurrencyId">Fremdwährung; leer = Hauswährung.</param>
/// <param name="ExchangeRate">Gespeicherter Kurs: Wert einer Einheit der Fremdwährung in Hauswährung.</param>
/// <param name="IsFlatRate">Modus «Pauschal».</param>
/// <param name="FlatTotal">Pauschalbetrag in Hauswährung.</param>
/// <param name="FlatTotalForeign">Pauschalbetrag in Fremdwährung.</param>
public sealed record OfferPricingTerms(
    decimal DiscountPercent,
    Guid? CurrencyId,
    decimal ExchangeRate,
    bool IsFlatRate,
    decimal FlatTotal,
    decimal FlatTotalForeign)
{
    /// <summary>Eine Fremdwährung ist gewählt.</summary>
    public bool HasForeignCurrency => CurrencyId is not null;

    /// <summary>
    /// Kurs, mit dem gerechnet wird: ohne Fremdwährung 1, sonst der gespeicherte Kurs; 0 oder
    /// kleiner gilt als 1 (Vertrag 4.3, RK-11).
    /// </summary>
    public decimal EffectiveExchangeRate => HasForeignCurrency ? CurrencyConversion.EffectiveRate(ExchangeRate) : 1m;
}

/// <summary>
/// Abbildung der Offerte auf den gemeinsamen Rechenkern <c>Helios.Shared.Domain.Pricing</c>
/// (Entwurf Offerte 8.2, Vertrag 4.4). Hier steht keine eigene Formel: Zeile, Summe,
/// Fremdwährung und MwSt. rechnen <see cref="PriceCalculator"/> und <see cref="VatCalculator"/>.
/// </summary>
public static partial class OfferPricingMapping
{
    /// <summary>
    /// Kopf des Rechenkerns aus den Angaben der Offerte. Regeln: Rabattstufen 2 bis 4 sind 0
    /// (Entwurf F-01, Vertrag W-10); ohne Fremdwährung ist der Kurs 1 und der Pauschalbetrag in
    /// Fremdwährung gleich dem in Hauswährung (RK-11); 5 Rappen nur bei Hauswährung CHF (RK-8).
    /// </summary>
    /// <param name="terms">Die Angaben des Kopfs.</param>
    /// <param name="homeCurrencyIsChf">Die Hauswährung ist CHF.</param>
    public static PriceHeader ToPriceHeader(OfferPricingTerms terms, bool homeCurrencyIsChf)
    {
        ArgumentNullException.ThrowIfNull(terms);

        return new PriceHeader(
            DiscountPercent: terms.DiscountPercent,
            Discount2Percent: 0m,
            Discount3Percent: 0m,
            Discount4Percent: 0m,
            ExchangeRate: terms.EffectiveExchangeRate,
            RoundTotalsToFiveCentimes: homeCurrencyIsChf,
            IsFlatRate: terms.IsFlatRate,
            FlatTotal: terms.FlatTotal,
            FlatTotalForeign: terms.HasForeignCurrency ? terms.FlatTotalForeign : terms.FlatTotal);
    }

    /// <summary>
    /// Zeile des Rechenkerns aus einer Position. Der Schlüssel ist die Id der Position; Stunden
    /// bzw. Periode gehen als Faktor ein, ob er zählt, entscheidet der Kern (RK-2).
    /// </summary>
    /// <param name="position">Die Position.</param>
    /// <param name="isOptionStage">Die Etappe der Position ist als Option gekennzeichnet (RK-9).</param>
    public static PriceLine ToPriceLine(OfferPosition position, bool isOptionStage)
    {
        ArgumentNullException.ThrowIfNull(position);

        return new PriceLine(
            Key: position.Id.Value,
            Kind: position.Kind,
            IsOptionStage: isOptionStage,
            Quantity: position.Quantity,
            Factor: position.Period,
            UnitPrice: position.UnitPrice,
            UnitPriceForeign: position.UnitPriceForeign,
            DiscountPercent: position.DiscountPercent,
            IsDiscountAllowed: position.IsDiscountAllowed,
            IsFlatPrice: position.IsFlatPrice,
            VatCodeId: position.VatCodeId);
    }

    /// <summary>
    /// Preis in Fremdwährung zum Preis in Hauswährung: ohne Fremdwährung derselbe Wert, sonst
    /// <c>R2(p / k)</c> mit dem vollen Kurs (Entwurf 4.1, 4.5; Vertrag RK-11).
    /// </summary>
    public static decimal ForeignUnitPrice(decimal unitPrice, OfferPricingTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return terms.HasForeignCurrency ? CurrencyConversion.ToForeign(unitPrice, terms.ExchangeRate) : unitPrice;
    }

    /// <summary>
    /// Preis in Hauswährung zu einem eingegebenen Preis in Fremdwährung: <c>R2(pf × k)</c>
    /// (Entwurf 4.5, <c>QM:762</c>); ohne Fremdwährung derselbe Wert.
    /// </summary>
    public static decimal HomeUnitPrice(decimal unitPriceForeign, OfferPricingTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return terms.HasForeignCurrency ? CurrencyConversion.ToHome(unitPriceForeign, terms.ExchangeRate) : unitPriceForeign;
    }

    /// <summary>
    /// Pauschalbeträge nach einer Eingabe (Entwurf 4.4, Vertrag RK-10): Eingabe in Hauswährung
    /// ergibt <c>FlatTotalForeign = R2(FlatTotal / k)</c>, Eingabe in Fremdwährung ergibt
    /// <c>FlatTotal = R5(R2(FlatTotalForeign × k))</c> (R5 nur bei CHF). Ohne Fremdwährung tragen
    /// beide Felder den Betrag in Hauswährung.
    /// </summary>
    /// <param name="flatTotal">Eingegebener Betrag in Hauswährung.</param>
    /// <param name="flatTotalForeign">Eingegebener Betrag in Fremdwährung.</param>
    /// <param name="enteredInForeignCurrency">Der Benutzer hat den Betrag in Fremdwährung eingegeben.</param>
    /// <param name="currencyId">Fremdwährung der Offerte; leer = Hauswährung.</param>
    /// <param name="exchangeRate">Kurs der Offerte.</param>
    /// <param name="homeCurrencyIsChf">Die Hauswährung ist CHF.</param>
    /// <returns>Beide Beträge.</returns>
    public static (decimal FlatTotal, decimal FlatTotalForeign) FlatTotals(
        decimal flatTotal,
        decimal flatTotalForeign,
        bool enteredInForeignCurrency,
        Guid? currencyId,
        decimal exchangeRate,
        bool homeCurrencyIsChf)
    {
        if (currencyId is null)
        {
            return (flatTotal, flatTotal);
        }

        return enteredInForeignCurrency
            ? (PriceCalculator.FlatTotalFromForeign(flatTotalForeign, exchangeRate, homeCurrencyIsChf), flatTotalForeign)
            : (flatTotal, PriceCalculator.FlatTotalToForeign(flatTotal, exchangeRate));
    }

    /// <summary>
    /// Hauswährung ist CHF, wenn ihr ISO-Code «CHF» lautet. Ist die Hauswährung unbekannt (keine
    /// Hauswährung erfasst oder Modul Finanzen nicht angeschlossen), gilt CHF wie im Original, das
    /// die Währungsnummer 1 fest als Franken behandelt (<c>QM:666</c>, <c>:845</c>; Register C-005).
    /// </summary>
    public static bool IsChf(string? homeCurrencyIsoCode) =>
        string.IsNullOrWhiteSpace(homeCurrencyIsoCode)
        || string.Equals(homeCurrencyIsoCode.Trim(), "CHF", StringComparison.OrdinalIgnoreCase);
}
