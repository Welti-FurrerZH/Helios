using System.Globalization;
using Helios.Modules.Order.Application.Tasks;

namespace Helios.Api.Integration.Order.Tasks;

/// <summary>
/// Liest die Vorgaben des Schalters «Depot» einer Etappe (R-31) aus
/// <c>Helios:Order:DefaultStartTime</c> und <c>Helios:Order:DefaultStopTime</c> (z. B. «06:30»).
/// Fehlt ein Wert, gilt der des Originals (06:30 bzw. 18:00). Eingetragen in
/// <c>AddHeliosIntegration</c> als Singleton:
/// <c>services.Replace(ServiceDescriptor.Singleton(OrderTaskTimeConfiguration.Read(configuration)));</c>
/// </summary>
public static class OrderTaskTimeConfiguration
{
    private static readonly string[] Formats = ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss"];

    /// <summary>Die Vorgaben aus der Konfiguration.</summary>
    /// <param name="configuration">Konfiguration des Hosts.</param>
    /// <exception cref="InvalidOperationException">
    /// Ein Wert ist keine Uhrzeit, liegt nicht in Viertelstunden, oder «von» liegt nicht vor «bis»:
    /// Der Start bricht ab, statt mit einer falschen Vorgabe zu arbeiten.
    /// </exception>
    public static OrderTaskTimeDefaults Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(OrderTaskTimeDefaults.SectionName);
        var start = Parse(section[OrderTaskTimeDefaults.StartKey], OrderTaskTimeDefaults.StartKey);
        var stop = Parse(section[OrderTaskTimeDefaults.StopKey], OrderTaskTimeDefaults.StopKey);
        try
        {
            return OrderTaskTimeDefaults.Create(start, stop);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }
    }

    private static TimeOnly? Parse(string? value, string key)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return TimeOnly.TryParseExact(value.Trim(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : throw new InvalidOperationException(
                $"{OrderTaskTimeDefaults.SectionName}:{key} ist keine Uhrzeit (erwartet z. B. 06:30): «{value}».");
    }
}
