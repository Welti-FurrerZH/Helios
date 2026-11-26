using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Geschlossenes Datumsintervall (Start und Ende jeweils inklusive).
/// Wird u. a. für Lagerperioden, Gültigkeiten und Auftragszeiträume verwendet.
/// </summary>
public sealed record DateRange : IComparable<DateRange>
{
    /// <summary>Erzeugt ein Datumsintervall.</summary>
    /// <param name="start">Erster Tag (inklusive).</param>
    /// <param name="end">Letzter Tag (inklusive).</param>
    /// <exception cref="InvalidValueObjectException">Wenn <paramref name="end"/> vor <paramref name="start"/> liegt.</exception>
    public DateRange(DateOnly start, DateOnly end)
    {
        if (end < start)
        {
            throw new InvalidValueObjectException(
                nameof(DateRange),
                $"Das Enddatum ({end:yyyy-MM-dd}) darf nicht vor dem Startdatum ({start:yyyy-MM-dd}) liegen.");
        }

        Start = start;
        End = end;
    }

    /// <summary>Erster Tag des Intervalls (inklusive).</summary>
    public DateOnly Start { get; }

    /// <summary>Letzter Tag des Intervalls (inklusive).</summary>
    public DateOnly End { get; }

    /// <summary>Anzahl der Kalendertage inklusive Start- und Endtag.</summary>
    public int DayCount => End.DayNumber - Start.DayNumber + 1;

    /// <summary>Zeitliche Distanz zwischen Start- und Endtag (Endtag exklusiv).</summary>
    public TimeSpan Duration => TimeSpan.FromDays(End.DayNumber - Start.DayNumber);

    /// <summary>Gibt an, ob das Intervall genau einen Tag umfasst.</summary>
    public bool IsSingleDay => Start == End;

    /// <summary>Erzeugt ein Intervall über einen einzelnen Tag.</summary>
    /// <param name="day">Der Tag.</param>
    /// <returns>Das Intervall.</returns>
    public static DateRange SingleDay(DateOnly day) => new(day, day);

    /// <summary>Erzeugt ein Intervall ab einem Starttag mit vorgegebener Tageszahl.</summary>
    /// <param name="start">Erster Tag (inklusive).</param>
    /// <param name="dayCount">Anzahl Tage (mindestens 1).</param>
    /// <returns>Das Intervall.</returns>
    public static DateRange FromDayCount(DateOnly start, int dayCount)
    {
        if (dayCount < 1)
        {
            throw new InvalidValueObjectException(nameof(DateRange), "Die Anzahl Tage muss mindestens 1 betragen.");
        }

        return new DateRange(start, start.AddDays(dayCount - 1));
    }

    /// <summary>Prüft, ob ein Tag im Intervall liegt.</summary>
    /// <param name="date">Der zu prüfende Tag.</param>
    /// <returns><c>true</c>, wenn der Tag enthalten ist.</returns>
    public bool Contains(DateOnly date) => date >= Start && date <= End;

    /// <summary>Prüft, ob ein anderes Intervall vollständig enthalten ist.</summary>
    /// <param name="other">Das andere Intervall.</param>
    /// <returns><c>true</c>, wenn <paramref name="other"/> vollständig enthalten ist.</returns>
    public bool Contains(DateRange other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other.Start >= Start && other.End <= End;
    }

    /// <summary>
    /// Prüft, ob sich zwei Intervalle überschneiden. Da beide Grenzen inklusive
    /// sind, gilt bereits ein gemeinsamer Tag als Überschneidung.
    /// </summary>
    /// <param name="other">Das andere Intervall.</param>
    /// <returns><c>true</c>, wenn eine Überschneidung besteht.</returns>
    public bool Overlaps(DateRange other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Start <= other.End && other.Start <= End;
    }

    /// <summary>Bildet die Schnittmenge zweier Intervalle.</summary>
    /// <param name="other">Das andere Intervall.</param>
    /// <returns>Die Schnittmenge oder <c>null</c>, wenn keine Überschneidung besteht.</returns>
    public DateRange? Intersect(DateRange other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (!Overlaps(other))
        {
            return null;
        }

        var start = Start > other.Start ? Start : other.Start;
        var end = End < other.End ? End : other.End;

        return new DateRange(start, end);
    }

    /// <summary>Zählt die Werktage (Montag bis Freitag) im Intervall.</summary>
    /// <returns>Anzahl der Werktage.</returns>
    public int WorkingDays()
    {
        var count = 0;

        for (var day = Start; day <= End; day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Liefert alle Tage des Intervalls.</summary>
    /// <returns>Aufzählung aller Kalendertage.</returns>
    public IEnumerable<DateOnly> Days()
    {
        for (var day = Start; day <= End; day = day.AddDays(1))
        {
            yield return day;
        }
    }

    /// <inheritdoc />
    public int CompareTo(DateRange? other)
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
        string.Create(CultureInfo.InvariantCulture, $"{Start:dd.MM.yyyy} - {End:dd.MM.yyyy}");
}
