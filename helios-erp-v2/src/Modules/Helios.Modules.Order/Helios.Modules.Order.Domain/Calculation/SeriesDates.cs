namespace Helios.Modules.Order.Domain.Calculation;

/// <summary>
/// Termine einer Serienkopie (Daueraufträge): an welchen Tagen eine Abschrift der Etappe entsteht.
/// Reine Funktion ohne Uhr und Datenbank; die Abschriften selbst legt die Anwendung an (R-46, R-47).
/// </summary>
/// <remarks>
/// Fundstelle: <c>docs/geschaeft/auftrag-entwurf.md</c>, Abschnitt 4.9 (R-43 bis R-45) und 5.7.
/// Original: <c>xsOrderManager.btnTaskSerialOK_Click</c> und <c>GetSelectedDaysInPeriod</c>
/// (<c>M:774-939</c>), <c>XS2.Utility.DateTimeExtensions.GetDateByOrdinalDay</c>.
/// Berichtigt gegenüber dem Original:
/// <list type="bullet">
/// <item>Monatlich liegt kein Termin nach dem Enddatum (F-09; Original <c>M:895</c>).</item>
/// <item>Monatlich mit mehreren Wochentagen zählt jeder Tag für sich: Das Original verschiebt in der
/// inneren Schleife den Tag selbst auf den nächsten gewählten Wochentag (<c>list2[j] = …</c>,
/// <c>M:888-893</c>) und lässt dadurch Termine aus (z. B. den ersten Mittwoch im Monat) oder
/// rutscht in den Folgemonat.</item>
/// <item>Ein Intervall unter 1 ergibt keine Termine; das Original lief wöchentlich mit negativem
/// Intervall endlos (<c>M:855-880</c>), der Dialog verlangt mindestens 1 (<c>Integer.Min1</c>).</item>
/// </list>
/// </remarks>
public static class SeriesDates
{
    /// <summary>
    /// Höchste Ordnungszahl im Monat. Wie im Original (<c>GetDateByOrdinalDay</c>) gilt ein grösseres
    /// Intervall als 5, und 5 bedeutet «der letzte dieses Wochentags», wenn der Monat nur vier hat.
    /// </summary>
    public const int MaxOrdinal = 5;

    private const int DaysPerWeek = 7;

    /// <summary>
    /// Bildet die Termine einer Serie, aufsteigend und ohne Doppelte.
    /// <list type="bullet">
    /// <item>R-43: Ohne Intervall (0 oder kleiner), bei Start ≥ Ende oder wenn kein gewählter
    /// Wochentag auf einen Tag nach dem Start bis und mit Ende fällt, entsteht nichts. Das gilt wie im
    /// Original auch wöchentlich, obwohl dort der Start selbst zählen kann.</item>
    /// <item>R-44, wöchentlich: je gewähltem Wochentag sein erstes Vorkommen ab Start (der Start
    /// zählt), dann alle <paramref name="interval"/> Wochen, solange ≤ Ende. Jeder Wochentag hat
    /// seine eigene Folge ab seinem ersten Vorkommen.</item>
    /// <item>R-45, monatlich: je Monat und gewähltem Wochentag dessen n-tes Vorkommen im Monat
    /// (n = <paramref name="interval"/>, höchstens <see cref="MaxOrdinal"/>), wenn es nach dem Start
    /// und bis und mit Ende liegt. Der Start selbst zählt monatlich nicht (Original: nur Tage nach
    /// dem Start).</item>
    /// </list>
    /// </summary>
    /// <param name="from">Erster Tag der Seriendauer.</param>
    /// <param name="to">Letzter Tag der Seriendauer (eingeschlossen).</param>
    /// <param name="weekdays">Die gewählten Wochentage.</param>
    /// <param name="interval">Wöchentlich: alle n Wochen; monatlich: der n-te Wochentag im Monat.</param>
    /// <param name="mode">Wöchentlich oder monatlich.</param>
    /// <returns>Die Termine, aufsteigend; leer, wenn keine entstehen.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="weekdays"/> fehlt.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Ein Wochentag oder <paramref name="mode"/> ist kein gültiger Wert.</exception>
    public static IReadOnlyList<DateOnly> Build(
        DateOnly from,
        DateOnly to,
        IReadOnlySet<DayOfWeek> weekdays,
        int interval,
        SeriesMode mode)
    {
        ArgumentNullException.ThrowIfNull(weekdays);
        foreach (var weekday in weekdays)
        {
            if (!Enum.IsDefined(weekday))
            {
                throw new ArgumentOutOfRangeException(nameof(weekdays), weekday, "Kein gültiger Wochentag.");
            }
        }

        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Keine gültige Art der Serie.");
        }

        if (interval <= 0 || from >= to || !HasSelectedDayAfterStart(from, to, weekdays))
        {
            return [];
        }

        return mode == SeriesMode.Weekly
            ? BuildWeekly(from, to, weekdays, interval)
            : BuildMonthly(from, to, weekdays, interval);
    }

    /// <summary>
    /// Der n-te <paramref name="weekday"/> eines Monats. Wie im Original gilt eine Ordnungszahl unter 1
    /// als 1 und eine über <see cref="MaxOrdinal"/> als <see cref="MaxOrdinal"/>; hat der Monat
    /// weniger Vorkommen, ist es das letzte.
    /// </summary>
    /// <param name="year">Jahr.</param>
    /// <param name="month">Monat (1 bis 12).</param>
    /// <param name="weekday">Wochentag.</param>
    /// <param name="ordinal">Ordnungszahl im Monat.</param>
    /// <returns>Der Tag im angegebenen Monat.</returns>
    public static DateOnly NthWeekdayOfMonth(int year, int month, DayOfWeek weekday, int ordinal)
    {
        var firstOfMonth = new DateOnly(year, month, 1);
        var firstMatch = firstOfMonth.AddDays(DaysUntil(firstOfMonth.DayOfWeek, weekday));
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var offset = DaysPerWeek * (Math.Clamp(ordinal, 1, MaxOrdinal) - 1);
        while (firstMatch.Day + offset > daysInMonth)
        {
            offset -= DaysPerWeek;
        }

        return firstMatch.AddDays(offset);
    }

    private static bool HasSelectedDayAfterStart(DateOnly from, DateOnly to, IReadOnlySet<DayOfWeek> weekdays)
    {
        // Ab sieben Tagen nach dem Start kommt jeder Wochentag einmal vor.
        var daysAfterStart = Math.Min(to.DayNumber - from.DayNumber, DaysPerWeek);
        for (var offset = 1; offset <= daysAfterStart; offset++)
        {
            if (weekdays.Contains(from.AddDays(offset).DayOfWeek))
            {
                return true;
            }
        }

        return false;
    }

    private static List<DateOnly> BuildWeekly(DateOnly from, DateOnly to, IReadOnlySet<DayOfWeek> weekdays, int interval)
    {
        var dates = new SortedSet<DateOnly>();
        var step = (long)DaysPerWeek * interval;
        foreach (var weekday in weekdays)
        {
            for (long day = from.DayNumber + DaysUntil(from.DayOfWeek, weekday); day <= to.DayNumber; day += step)
            {
                dates.Add(DateOnly.FromDayNumber((int)day));
            }
        }

        return [.. dates];
    }

    private static List<DateOnly> BuildMonthly(DateOnly from, DateOnly to, IReadOnlySet<DayOfWeek> weekdays, int interval)
    {
        var dates = new SortedSet<DateOnly>();
        var lastMonth = MonthIndex(to);
        for (var monthIndex = MonthIndex(from); monthIndex <= lastMonth; monthIndex++)
        {
            var year = monthIndex / 12;
            var month = (monthIndex % 12) + 1;
            foreach (var weekday in weekdays)
            {
                var date = NthWeekdayOfMonth(year, month, weekday, interval);
                if (date > from && date <= to)
                {
                    dates.Add(date);
                }
            }
        }

        return [.. dates];
    }

    private static int MonthIndex(DateOnly date) => (date.Year * 12) + date.Month - 1;

    private static int DaysUntil(DayOfWeek current, DayOfWeek target) =>
        ((int)target - (int)current + DaysPerWeek) % DaysPerWeek;
}
