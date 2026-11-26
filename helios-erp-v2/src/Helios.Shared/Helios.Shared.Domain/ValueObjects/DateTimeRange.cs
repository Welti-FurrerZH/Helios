using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Zeitintervall mit Datum und Uhrzeit. Halboffen definiert
/// (<c>[Start, End)</c>), damit aneinander anschliessende Termine – etwa in der
/// Disposition von Fahrzeugen und Personal – nicht als Konflikt gelten.
/// </summary>
public sealed record DateTimeRange : IComparable<DateTimeRange>
{
    /// <summary>Erzeugt ein Zeitintervall.</summary>
    /// <param name="start">Beginn (inklusive).</param>
    /// <param name="end">Ende (exklusive).</param>
    /// <exception cref="InvalidValueObjectException">Wenn das Ende vor dem Beginn liegt.</exception>
    public DateTimeRange(DateTimeOffset start, DateTimeOffset end)
    {
        if (end < start)
        {
            throw new InvalidValueObjectException(
                nameof(DateTimeRange),
                $"Der Endzeitpunkt ({end:O}) darf nicht vor dem Startzeitpunkt ({start:O}) liegen.");
        }

        Start = start;
        End = end;
    }

    /// <summary>Beginn des Intervalls (inklusive).</summary>
    public DateTimeOffset Start { get; }

    /// <summary>Ende des Intervalls (exklusive).</summary>
    public DateTimeOffset End { get; }

    /// <summary>Dauer des Intervalls.</summary>
    public TimeSpan Duration => End - Start;

    /// <summary>Gibt an, ob das Intervall keine Ausdehnung besitzt.</summary>
    public bool IsEmpty => End == Start;

    /// <summary>Erzeugt ein Intervall über eine Dauer ab einem Startzeitpunkt.</summary>
    /// <param name="start">Beginn.</param>
    /// <param name="duration">Dauer (nicht negativ).</param>
    /// <returns>Das Zeitintervall.</returns>
    public static DateTimeRange FromDuration(DateTimeOffset start, TimeSpan duration)
    {
        if (duration < TimeSpan.Zero)
        {
            throw new InvalidValueObjectException(nameof(DateTimeRange), "Die Dauer darf nicht negativ sein.");
        }

        return new DateTimeRange(start, start + duration);
    }

    /// <summary>Prüft, ob ein Zeitpunkt im Intervall liegt (<c>[Start, End)</c>).</summary>
    /// <param name="moment">Der zu prüfende Zeitpunkt.</param>
    /// <returns><c>true</c>, wenn der Zeitpunkt enthalten ist.</returns>
    public bool Contains(DateTimeOffset moment) => moment >= Start && moment < End;

    /// <summary>Prüft, ob ein anderes Intervall vollständig enthalten ist.</summary>
    /// <param name="other">Das andere Intervall.</param>
    /// <returns><c>true</c>, wenn vollständig enthalten.</returns>
    public bool Contains(DateTimeRange other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other.Start >= Start && other.End <= End;
    }

    /// <summary>
    /// Prüft, ob sich zwei Intervalle überschneiden. Direkt aneinander
    /// anschliessende Intervalle überschneiden sich nicht.
    /// </summary>
    /// <param name="other">Das andere Intervall.</param>
    /// <returns><c>true</c>, wenn eine echte Überschneidung besteht.</returns>
    public bool Overlaps(DateTimeRange other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Start < other.End && other.Start < End;
    }

    /// <summary>Bildet die Schnittmenge zweier Intervalle.</summary>
    /// <param name="other">Das andere Intervall.</param>
    /// <returns>Die Schnittmenge oder <c>null</c>, wenn keine Überschneidung besteht.</returns>
    public DateTimeRange? Intersect(DateTimeRange other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (!Overlaps(other))
        {
            return null;
        }

        var start = Start > other.Start ? Start : other.Start;
        var end = End < other.End ? End : other.End;

        return new DateTimeRange(start, end);
    }

    /// <summary>Projiziert das Intervall auf ein reines Datumsintervall.</summary>
    /// <returns>Das entsprechende <see cref="DateRange"/>.</returns>
    public DateRange ToDateRange() => new(DateOnly.FromDateTime(Start.Date), DateOnly.FromDateTime(End.Date));

    /// <inheritdoc />
    public int CompareTo(DateTimeRange? other)
    {
        if (other is null)
        {
            return 1;
        }

        var startComparison = Start.CompareTo(other.Start);
        return startComparison != 0 ? startComparison : End.CompareTo(other.End);
    }

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Start:dd.MM.yyyy HH:mm} - {End:dd.MM.yyyy HH:mm}");
}
