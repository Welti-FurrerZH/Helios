using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Calculation;

/// <summary>
/// Die Angaben des Auftragskopfs, die in die Rechnung eingehen (Entwurf Auftrag 3.2, 4.1 bis 4.4):
/// Gesamtrabatt, Rabattstufen 2–4, Währung, Kurs und Pauschal-Modus.
/// </summary>
/// <param name="DiscountPercent">Gesamtrabatt (Stufe 1, <c>decDiscount</c>).</param>
/// <param name="Discount2Percent">Rabattstufe 2 (ohne Oberfläche).</param>
/// <param name="Discount3Percent">Rabattstufe 3 (ohne Oberfläche).</param>
/// <param name="Discount4Percent">Rabattstufe 4 (ohne Oberfläche).</param>
/// <param name="CurrencyId">Fremdwährung; leer = Hauswährung.</param>
/// <param name="ExchangeRate">Gespeicherter Kurs: Wert einer Einheit der Fremdwährung in Hauswährung (R-15).</param>
/// <param name="IsFlatRate">Pauschal-Modus (R-21).</param>
/// <param name="FlatTotal">Pauschalbetrag in Hauswährung.</param>
/// <param name="FlatTotalForeign">Pauschalbetrag in Fremdwährung.</param>
public sealed record OrderPricingTerms(
    decimal DiscountPercent,
    decimal Discount2Percent,
    decimal Discount3Percent,
    decimal Discount4Percent,
    Guid? CurrencyId,
    decimal ExchangeRate,
    bool IsFlatRate,
    decimal FlatTotal,
    decimal FlatTotalForeign)
{
    /// <summary>Eine Fremdwährung ist gewählt.</summary>
    public bool HasForeignCurrency => CurrencyId is not null;

    /// <summary>
    /// Kurs, mit dem gerechnet wird: ohne Fremdwährung 1, sonst der gespeicherte Kurs; 0 oder kleiner
    /// gilt als 1 (Vertrag RK-11).
    /// </summary>
    public decimal EffectiveExchangeRate => HasForeignCurrency ? CurrencyConversion.EffectiveRate(ExchangeRate) : 1m;

    /// <summary>Die Angaben des Kopfs, wie sie jetzt gelten.</summary>
    /// <param name="order">Der Auftrag.</param>
    public static OrderPricingTerms Of(OrderEntry order)
    {
        ArgumentNullException.ThrowIfNull(order);

        return new OrderPricingTerms(
            order.DiscountPercent,
            order.Discount2Percent,
            order.Discount3Percent,
            order.Discount4Percent,
            order.CurrencyId,
            order.ExchangeRate,
            order.IsFlatRate,
            order.FlatTotal,
            order.FlatTotalForeign);
    }

    /// <summary>Währung oder wirksamer Kurs unterscheiden sich (R-19: Preise in Fremdwährung neu bilden).</summary>
    /// <param name="other">Die Angaben, mit denen verglichen wird.</param>
    public bool RateDiffersFrom(OrderPricingTerms other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other.CurrencyId != CurrencyId || other.EffectiveExchangeRate != EffectiveExchangeRate;
    }
}

/// <summary>
/// Abbildung des Auftrags auf den gemeinsamen Rechenkern <c>Helios.Shared.Domain.Pricing</c>
/// (Entwurf Auftrag 4.13, 8.3; Vertrag 4.4). Hier steht keine eigene Formel: Zeile, Summe,
/// Fremdwährung und MwSt. rechnen <see cref="PriceCalculator"/>, <see cref="PriceLineCalculator"/>
/// und <see cref="VatCalculator"/>. Vorbild ist <c>OfferPricingMapping</c> der Offerte; anders als
/// dort gehen die Rabattstufen 2–4 aus dem Kopf ein (Vertrag W-10).
/// </summary>
public static class OrderPricingMapping
{
    /// <summary>
    /// Kopf des Rechenkerns aus dem Auftrag (Signatur Entwurf 8.3). Einzelheiten bei
    /// <see cref="ToPriceHeader(OrderPricingTerms, bool)"/>.
    /// </summary>
    /// <param name="order">Der Auftrag.</param>
    /// <param name="homeCurrencyIsChf">Die Hauswährung ist CHF (Summen auf 5 Rappen, R-11).</param>
    public static PriceHeader ToPriceHeader(OrderEntry order, bool homeCurrencyIsChf) =>
        ToPriceHeader(OrderPricingTerms.Of(order), homeCurrencyIsChf);

    /// <summary>
    /// Kopf des Rechenkerns aus den Angaben des Kopfs. Regeln: Rabattstufen 2–4 aus dem Kopf (R-04);
    /// ohne Fremdwährung ist der Kurs 1 und der Pauschalbetrag in Fremdwährung gleich dem in
    /// Hauswährung (RK-11); 5 Rappen nur bei Hauswährung CHF (RK-8).
    /// </summary>
    /// <param name="terms">Die Angaben des Kopfs.</param>
    /// <param name="homeCurrencyIsChf">Die Hauswährung ist CHF.</param>
    public static PriceHeader ToPriceHeader(OrderPricingTerms terms, bool homeCurrencyIsChf)
    {
        ArgumentNullException.ThrowIfNull(terms);

        return new PriceHeader(
            DiscountPercent: terms.DiscountPercent,
            Discount2Percent: terms.Discount2Percent,
            Discount3Percent: terms.Discount3Percent,
            Discount4Percent: terms.Discount4Percent,
            ExchangeRate: terms.EffectiveExchangeRate,
            RoundTotalsToFiveCentimes: homeCurrencyIsChf,
            IsFlatRate: terms.IsFlatRate,
            FlatTotal: terms.FlatTotal,
            FlatTotalForeign: terms.HasForeignCurrency ? terms.FlatTotalForeign : terms.FlatTotal);
    }

    /// <summary>
    /// Zeile des Rechenkerns aus einer Position (Signatur Entwurf 8.3). Der Schlüssel ist die Id der
    /// Position; die Art bildet <see cref="PriceLineKinds.FromItemGroup"/> aus der Momentaufnahme
    /// (<see cref="OrderPosition.Kind"/>). Der Faktor geht immer ein; ob er zählt, entscheidet der Kern (RK-2).
    /// </summary>
    /// <param name="position">Die Position.</param>
    /// <param name="isOptionTask">Die Etappe der Position trägt «Optionen» (RK-9, F-13).</param>
    public static PriceLine ToPriceLine(OrderPosition position, bool isOptionTask)
    {
        ArgumentNullException.ThrowIfNull(position);

        return new PriceLine(
            Key: position.Id.Value,
            Kind: position.Kind,
            IsOptionStage: isOptionTask,
            Quantity: position.Quantity,
            Factor: position.Factor,
            UnitPrice: position.UnitPrice,
            UnitPriceForeign: position.UnitPriceForeign,
            DiscountPercent: position.DiscountPercent,
            IsDiscountAllowed: position.IsDiscountAllowed,
            IsFlatPrice: position.IsFlatPrice,
            VatCodeId: position.VatCodeId);
    }

    /// <summary>
    /// Die gespeicherten Beträge einer Position als Ergebnis des Rechenkerns, um Summen zu bilden, ohne
    /// die Zeile neu zu rechnen (<see cref="PriceCalculator.Summarize"/>; Umwandlung, Übernahme, Anzeige).
    /// </summary>
    /// <param name="position">Die Position.</param>
    public static PriceLineResult StoredResult(OrderPosition position)
    {
        ArgumentNullException.ThrowIfNull(position);
        return new PriceLineResult(position.Id.Value, position.DiscountPercent, position.HomeAmounts, position.ForeignAmounts);
    }

    /// <summary>
    /// Preis in Fremdwährung zum Preis in Hauswährung: ohne Fremdwährung derselbe Wert, sonst
    /// <c>R2(p / k)</c> mit dem vollen Kurs (R-16, RK-11).
    /// </summary>
    public static decimal ForeignUnitPrice(decimal unitPrice, OrderPricingTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return terms.HasForeignCurrency ? CurrencyConversion.ToForeign(unitPrice, terms.ExchangeRate) : unitPrice;
    }

    /// <summary>
    /// Preis in Hauswährung zu einem eingegebenen Preis in Fremdwährung: <c>R2(pf × k)</c> (R-17);
    /// ohne Fremdwährung derselbe Wert.
    /// </summary>
    public static decimal HomeUnitPrice(decimal unitPriceForeign, OrderPricingTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        return terms.HasForeignCurrency ? CurrencyConversion.ToHome(unitPriceForeign, terms.ExchangeRate) : unitPriceForeign;
    }

    /// <summary>
    /// Passen Preis und Preis in Fremdwährung zum Kurs? Ja, wenn einer der beiden aus dem anderen mit
    /// diesem Kurs entsteht (<c>pf = R2(p / k)</c> nach R-16 oder <c>p = R2(pf × k)</c> nach R-17);
    /// ohne Fremdwährung nur, wenn beide gleich sind (RK-11). Eine Position, die nicht passt, stammt
    /// aus einem früheren Kurs oder einer früheren Währung (R-19).
    /// </summary>
    public static bool FitsExchangeRate(decimal unitPrice, decimal unitPriceForeign, OrderPricingTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (!terms.HasForeignCurrency)
        {
            return unitPrice == unitPriceForeign;
        }

        return CurrencyConversion.ToForeign(unitPrice, terms.ExchangeRate) == unitPriceForeign
            || CurrencyConversion.ToHome(unitPriceForeign, terms.ExchangeRate) == unitPrice;
    }

    /// <summary>
    /// Hauswährung ist CHF, wenn ihr ISO-Code «CHF» lautet. Ist sie unbekannt (keine Hauswährung
    /// erfasst oder Modul Finanzen nicht angeschlossen), gilt CHF wie im Original, das die
    /// Währungsnummer 1 fest als Franken behandelt (Reg. C-005); gleich wie die Offerte
    /// (<c>OfferPricingMapping.IsChf</c>), damit beide gleich runden.
    /// </summary>
    /// <param name="homeCurrency">Die Hauswährung oder <c>null</c>.</param>
    public static bool HomeCurrencyIsChf(BaseCurrency? homeCurrency) =>
        homeCurrency is null || string.IsNullOrWhiteSpace(homeCurrency.IsoCode) || homeCurrency.IsChf;
}
