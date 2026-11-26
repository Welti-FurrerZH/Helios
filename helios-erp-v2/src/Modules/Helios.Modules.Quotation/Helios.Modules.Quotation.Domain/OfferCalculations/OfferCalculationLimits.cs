using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Domain.OfferCalculations;

/// <summary>
/// Grenzen der Zahlen von Verkehrsträger und Kalkulation, nach den Spalten der Datenbank. Eingaben
/// ausserhalb werden abgelehnt; ein gerechneter Betrag ausserhalb heisst, dass die Eingaben zu gross
/// sind, und wird ebenfalls abgelehnt, statt beim Speichern zu scheitern.
/// </summary>
public static class OfferCalculationLimits
{
    /// <summary>Menge und Masse: <c>numeric(10,2)</c>.</summary>
    public const decimal QuantityMax = 99_999_999.99m;

    /// <summary>Beträge: <c>numeric(18,2)</c>.</summary>
    public const decimal AmountMax = 9_999_999_999_999_999.99m;

    /// <summary>Preise: <c>numeric(18,4)</c>.</summary>
    public const decimal PriceMax = 99_999_999_999_999.9999m;

    /// <summary>Prozent: <c>numeric(18,2)</c> (gerechnete Margen können gross werden).</summary>
    public const decimal PercentMax = AmountMax;

    /// <summary>Prozent, die von Hand eingegeben werden: <c>numeric(10,2)</c> wie im Altsystem.</summary>
    public const decimal PercentInputMax = QuantityMax;

    /// <summary>Nachkommastellen des Kurses (wie <c>ExchangeRate.RateDecimals</c> im Modul Finanzen).</summary>
    public const int RateDecimals = 4;

    /// <summary>Kurs: <c>numeric(18,4)</c>.</summary>
    public const decimal RateMax = PriceMax;

    /// <summary>Freier Text der Verkehrsträger (Altsystem <c>nvarchar(255)</c>).</summary>
    public const int TextMaxLength = 255;

    /// <summary>Beschreibung des Verkehrsträgers (Altsystem <c>nvarchar(max)</c>).</summary>
    public const int CarrierDescriptionMaxLength = 4000;

    public static bool IsQuantity(decimal value) => Fits(value, QuantityMax, 2);

    public static bool IsAmount(decimal value) => Fits(value, AmountMax, 2);

    public static bool IsPrice(decimal value) => Fits(value, PriceMax, OfferCostCalculator.PriceDecimals);

    public static bool IsPercentInput(decimal value) => Fits(value, PercentInputMax, 2);

    public static bool IsRate(decimal value) => value >= 0m && Fits(value, RateMax, RateDecimals);

    /// <summary>Menge oder Mass, nicht negativ, zwei Stellen.</summary>
    public static bool IsMeasure(decimal value) => value >= 0m && IsQuantity(value);

    internal static decimal CheckQuantity(decimal value, string fieldName) =>
        IsQuantity(value) ? value : throw Invalid("quotation.offer_calculation.quantity_invalid", $"{fieldName} hat höchstens zwei Nachkommastellen und ist im Betrag nicht grösser als {QuantityMax}.");

    internal static decimal CheckAmount(decimal value, string fieldName) =>
        IsAmount(value) ? value : throw Invalid("quotation.offer_calculation.amount_invalid", $"{fieldName} hat höchstens zwei Nachkommastellen.");

    internal static decimal CheckPrice(decimal value, string fieldName) =>
        IsPrice(value) ? value : throw Invalid("quotation.offer_calculation.price_invalid", $"{fieldName} hat höchstens vier Nachkommastellen.");

    internal static decimal CheckPercent(decimal value, string fieldName) =>
        IsPercentInput(value) ? value : throw Invalid("quotation.offer_calculation.percent_invalid", $"{fieldName} hat höchstens zwei Nachkommastellen.");

    internal static decimal CheckRate(decimal value) =>
        IsRate(value) ? value : throw Invalid("quotation.offer_calculation.rate_invalid", $"Der Kurs ist nicht negativ und hat höchstens {RateDecimals} Nachkommastellen.");

    internal static decimal CheckMeasure(decimal value, string fieldName) =>
        IsMeasure(value) ? value : throw Invalid("quotation.offer_carrier.measure_invalid", $"{fieldName} ist nicht negativ, hat höchstens zwei Nachkommastellen und ist nicht grösser als {QuantityMax}.");

    internal static int CheckCount(int value, string fieldName) =>
        value >= 0 ? value : throw Invalid("quotation.offer_carrier.count_invalid", $"{fieldName} ist nicht negativ.");

    /// <summary>Ein gerechneter Betrag muss in die Spalte passen.</summary>
    internal static decimal Amount(decimal value) =>
        Math.Abs(value) <= AmountMax ? value : throw TooLarge();

    /// <summary>Ein gerechneter Preis muss in die Spalte passen.</summary>
    internal static decimal Price(decimal value) =>
        Math.Abs(value) <= PriceMax ? value : throw TooLarge();

    /// <summary>Eine gerechnete Marge in Prozent muss in die Spalte passen.</summary>
    internal static decimal Percent(decimal value) =>
        Math.Abs(value) <= PercentMax ? value : throw TooLarge();

    private static bool Fits(decimal value, decimal max, int decimals) =>
        Math.Abs(value) <= max && decimal.Round(value, decimals) == value;

    private static BusinessRuleViolationException Invalid(string rule, string message) => new(rule, message);

    private static BusinessRuleViolationException TooLarge() =>
        new("quotation.offer_calculation.amount_out_of_range", "Ein Betrag der Kalkulation wird zu gross. Bitte Menge und Preise prüfen.");
}
