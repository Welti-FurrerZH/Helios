namespace Helios.Shared.Domain.Abstractions;

/// <summary>
/// Abstraktion über die Systemzeit. Ermöglicht deterministische Tests und
/// stellt die für Schweizer Geschäftslogik nötige Zeitzone bereit.
/// </summary>
public interface IDateTimeProvider
{
    /// <summary>Aktueller Zeitpunkt in UTC.</summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>Heutiges Datum in schweizerischer Ortszeit.</summary>
    DateOnly Today { get; }

    /// <summary>Die Zeitzone <c>Europe/Zurich</c>.</summary>
    TimeZoneInfo SwissTimeZone { get; }

    /// <summary>Aktueller Zeitpunkt in schweizerischer Ortszeit.</summary>
    DateTimeOffset NowInSwitzerland { get; }
}
