using System.Globalization;

namespace Helios.Api.Integration.Order.Feedback;

/// <summary>
/// Liest <see cref="OrderFeedbackOptions"/> aus <c>Helios:Order:Feedback</c>. Fehlt ein Wert, gilt
/// der des Originals (Preisliste 83, 75 Prozent). Muster:
/// <c>Integration/Order/Tasks/OrderTaskTimeConfiguration.cs</c>. Eingetragen in
/// <c>AddHeliosIntegration</c> (die Zeilen stehen im Bericht des Pakets R2).
/// </summary>
public static class OrderFeedbackConfiguration
{
    /// <summary>Die Einstellungen aus der Konfiguration.</summary>
    /// <param name="configuration">Konfiguration des Hosts.</param>
    /// <exception cref="InvalidOperationException">
    /// Die Preisliste ist keine ganze Zahl ab 1 oder der Prozentsatz keine Zahl von 0 bis 100: Der
    /// Start bricht ab, statt mit einer falschen Vorgabe zu arbeiten.
    /// </exception>
    public static OrderFeedbackOptions Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(OrderFeedbackOptions.SectionName);
        var defaults = new OrderFeedbackOptions();
        return new OrderFeedbackOptions
        {
            InternalPriceListLegacyId = ReadPriceList(section[OrderFeedbackOptions.InternalPriceListKey], defaults.InternalPriceListLegacyId),
            DefaultAmortizationPercent = ReadPercent(section[OrderFeedbackOptions.DefaultPercentKey], defaults.DefaultAmortizationPercent),
        };
    }

    private static int ReadPriceList(string? value, int fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : throw new InvalidOperationException(
                $"{OrderFeedbackOptions.SectionName}:{OrderFeedbackOptions.InternalPriceListKey} ist keine ganze Zahl ab 1: «{value}».");
    }

    private static decimal ReadPercent(string? value, decimal fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return decimal.TryParse(value.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent)
            && percent is >= 0m and <= 100m
            && decimal.Round(percent, 2) == percent
            ? percent
            : throw new InvalidOperationException(
                $"{OrderFeedbackOptions.SectionName}:{OrderFeedbackOptions.DefaultPercentKey} ist keine Zahl von 0 bis 100 mit höchstens zwei Nachkommastellen: «{value}».");
    }
}
