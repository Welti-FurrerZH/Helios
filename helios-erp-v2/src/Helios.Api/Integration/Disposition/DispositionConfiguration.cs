using System.Globalization;
using Helios.Modules.Disposition.Application.Common;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Liest die Einstellungen der Disposition aus dem Abschnitt <c>Helios:Disposition</c> (Entwurf
/// Disposition 8.2). Fehlt ein Wert, gilt die Vorgabe von <see cref="DispositionOptions"/>.
/// Eingetragen in <c>AddHeliosIntegration</c> als Singleton:
/// <c>services.Replace(ServiceDescriptor.Singleton(DispositionConfiguration.Read(configuration)));</c>
/// </summary>
/// <example>
/// <code>
/// "Disposition": {
///   "PartnerDepartments": [ [ 4, 58 ] ],
///   "ConflictPolicy": "Warn",
///   "DefaultStartTime": "07:00",
///   "DefaultStopTime": "18:00",
///   "UntimedLimit": 500
/// }
/// </code>
/// </example>
public static class DispositionConfiguration
{
    private static readonly string[] TimeFormats = ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss"];

    /// <summary>Die Einstellungen aus der Konfiguration.</summary>
    /// <param name="configuration">Konfiguration des Hosts.</param>
    /// <exception cref="InvalidOperationException">
    /// Ein Wert ist ungültig (kein Paar aus zwei alten Schlüsseln von Bereichen, unbekannte Wirkung der Konflikte,
    /// keine Uhrzeit, «Start» nicht vor «Ende», Grenze ausserhalb 1 bis
    /// <see cref="DispositionOptions.UntimedLimitMax"/>): Der Start bricht ab, statt mit einer
    /// falschen Einstellung zu arbeiten.
    /// </exception>
    public static DispositionOptions Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var defaults = new DispositionOptions();
        var section = configuration.GetSection(DispositionOptions.SectionName);

        var start = ParseTime(section[nameof(DispositionOptions.DefaultStartTime)], nameof(DispositionOptions.DefaultStartTime)) ?? defaults.DefaultStartTime;
        var stop = ParseTime(section[nameof(DispositionOptions.DefaultStopTime)], nameof(DispositionOptions.DefaultStopTime)) ?? defaults.DefaultStopTime;
        if (start >= stop)
        {
            throw new InvalidOperationException(
                $"{DispositionOptions.SectionName}: {nameof(DispositionOptions.DefaultStartTime)} muss vor {nameof(DispositionOptions.DefaultStopTime)} liegen.");
        }

        return new DispositionOptions
        {
            PartnerDepartments = ReadPairs(section.GetSection(nameof(DispositionOptions.PartnerDepartments))),
            ConflictPolicy = ParsePolicy(section[nameof(DispositionOptions.ConflictPolicy)]) ?? defaults.ConflictPolicy,
            DefaultStartTime = start,
            DefaultStopTime = stop,
            UntimedLimit = ParseLimit(section[nameof(DispositionOptions.UntimedLimit)]) ?? defaults.UntimedLimit,
        };
    }

    // Liste von Paaren: [[4, 58], [7, 9]]; jedes Paar genau zwei verschiedene alte Schlüssel (intCompDepID).
    private static IReadOnlyList<DispositionDepartmentPair> ReadPairs(IConfigurationSection section)
    {
        var pairs = new List<DispositionDepartmentPair>();
        foreach (var entry in section.GetChildren())
        {
            var numbers = entry.GetChildren().Select(child => child.Value).ToList();
            if (numbers.Count != 2
                || !int.TryParse(numbers[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var first)
                || !int.TryParse(numbers[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var second)
                || first <= 0
                || second <= 0
                || first == second)
            {
                throw new InvalidOperationException(
                    $"{DispositionOptions.SectionName}:{nameof(DispositionOptions.PartnerDepartments)}:{entry.Key} ist kein Paar aus zwei verschiedenen Schlüsseln von Bereichen (erwartet z. B. [4, 58]).");
            }

            pairs.Add(new DispositionDepartmentPair(first, second));
        }

        return pairs;
    }

    private static DispositionConflictPolicy? ParsePolicy(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim().ToUpperInvariant() switch
        {
            "WARN" => DispositionConflictPolicy.Warn,
            "BLOCK" => DispositionConflictPolicy.Block,
            _ => throw new InvalidOperationException(
                $"{DispositionOptions.SectionName}:{nameof(DispositionOptions.ConflictPolicy)} muss «Warn» oder «Block» sein: «{value}»."),
        };
    }

    private static TimeOnly? ParseTime(string? value, string key)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return TimeOnly.TryParseExact(value.Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : throw new InvalidOperationException(
                $"{DispositionOptions.SectionName}:{key} ist keine Uhrzeit (erwartet z. B. 07:00): «{value}».");
    }

    private static int? ParseLimit(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit)
            && limit is >= 1 and <= DispositionOptions.UntimedLimitMax
            ? limit
            : throw new InvalidOperationException(
                $"{DispositionOptions.SectionName}:{nameof(DispositionOptions.UntimedLimit)} muss zwischen 1 und {DispositionOptions.UntimedLimitMax} liegen: «{value}».");
    }
}
