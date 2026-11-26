using System.Globalization;

namespace Helios.Modules.Disposition.Domain.Rules;

/// <summary>Bedarf einer Etappe an einer Funktion, für die Ressourcen-Übersicht (R-33).</summary>
/// <param name="DateFrom">Erster Tag der Etappe.</param>
/// <param name="DateTo">Letzter Tag (eingeschlossen); leer = nur der erste Tag.</param>
/// <param name="TimeFrom">Beginn am Tag; leer = ab 00:00.</param>
/// <param name="TimeTo">Ende am Tag; leer = bis Tagesende.</param>
/// <param name="FunctionId">Funktion bzw. Fahrzeugtyp; leer bei einer Zeile nur mit Bewilligung.</param>
/// <param name="Kind"><see cref="DemandKinds"/>: 1 Person, 2 Fahrzeug.</param>
/// <param name="Quantity">Menge.</param>
public sealed record DayPartDemand(DateOnly DateFrom, DateOnly? DateTo, TimeOnly? TimeFrom, TimeOnly? TimeTo, Guid? FunctionId, int Kind, decimal Quantity);

/// <summary>Eine Spalte der Übersicht mit den Summen der vier Tagesabschnitte.</summary>
/// <param name="Key"><c>persons</c>, <c>vehicles</c> oder die Id der Funktion.</param>
/// <param name="Night">Nacht 00–06.</param>
/// <param name="Morning">Morgen 06–12.</param>
/// <param name="Afternoon">Nachmittag 12–18.</param>
/// <param name="Evening">Abend 18–24.</param>
public sealed record DayPartColumn(string Key, decimal Night, decimal Morning, decimal Afternoon, decimal Evening);

/// <summary>Ein Tag der Übersicht.</summary>
public sealed record DayPartDay(DateOnly Date, IReadOnlyList<DayPartColumn> Columns);

/// <summary>
/// Ressourcen-Übersicht (R-33; laut A12 2.4, <c>Planning.resolved.xml:100-113</c>): je Tag und
/// Tagesabschnitt die Summe des Bedarfs aller Etappen, deren Zeit den Abschnitt schneidet. Es ist ein
/// summierter Bedarf, keine Spitzenlast.
/// </summary>
public static class DayPartTotals
{
    /// <summary>Schlüssel der Spalte «Personen».</summary>
    public const string PersonsKey = "persons";

    /// <summary>Schlüssel der Spalte «Fahrzeuge».</summary>
    public const string VehiclesKey = "vehicles";

    /// <summary>Grenzen der Tagesabschnitte in Minuten: Nacht, Morgen, Nachmittag, Abend.</summary>
    private static readonly (int From, int To)[] Parts = [(0, 360), (360, 720), (720, 1080), (1080, 1440)];

    /// <summary>Schlüssel der Spalte einer Funktion.</summary>
    public static string FunctionKey(Guid functionId) => functionId.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>
    /// Die Übersicht für jeden Tag von <paramref name="from"/> bis <paramref name="to"/>. Jeder Tag
    /// trägt dieselben Spalten: Personen, Fahrzeuge, dann die Funktionen mit Bedarf im Zeitraum in der
    /// Reihenfolge, in der sie zuerst vorkommen. Eine Etappe ohne Zeit zählt in allen vier Abschnitten
    /// (wie bei der Restmenge, R-30; Annahme).
    /// </summary>
    public static IReadOnlyList<DayPartDay> Build(DateOnly from, DateOnly to, IEnumerable<DayPartDemand> demands)
    {
        ArgumentNullException.ThrowIfNull(demands);
        if (to < from)
        {
            return [];
        }

        var relevant = demands
            .Where(demand => demand.Quantity != 0)
            .Select(demand => (Demand: demand, DateTo: demand.DateTo is { } end && end >= demand.DateFrom ? end : demand.DateFrom))
            .Where(entry => entry.Demand.DateFrom <= to && entry.DateTo >= from)
            .ToList();

        var keys = new List<string> { PersonsKey, VehiclesKey };
        foreach (var (demand, _) in relevant)
        {
            if (demand.FunctionId is { } functionId)
            {
                var key = FunctionKey(functionId);
                if (!keys.Contains(key))
                {
                    keys.Add(key);
                }
            }
        }

        var days = new List<DayPartDay>(to.DayNumber - from.DayNumber + 1);
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var sums = keys.ToDictionary(key => key, _ => new decimal[Parts.Length]);
            foreach (var (demand, dateTo) in relevant)
            {
                if (day < demand.DateFrom || day > dateTo)
                {
                    continue;
                }

                var start = demand.TimeFrom is { } timeFrom ? Minutes(timeFrom) : 0;
                var end = demand.TimeTo is { } timeTo ? Minutes(timeTo) : 1440;
                if (end <= start)
                {
                    // Zeitpunkt statt Fenster: zählt im Abschnitt, in dem er liegt.
                    end = start + 1;
                }

                for (var part = 0; part < Parts.Length; part++)
                {
                    if (start >= Parts[part].To || Parts[part].From >= end)
                    {
                        continue;
                    }

                    sums[demand.Kind == DemandKinds.Vehicle ? VehiclesKey : PersonsKey][part] += demand.Quantity;
                    if (demand.FunctionId is { } functionId)
                    {
                        sums[FunctionKey(functionId)][part] += demand.Quantity;
                    }
                }
            }

            days.Add(new DayPartDay(day, keys.Select(key => new DayPartColumn(key, sums[key][0], sums[key][1], sums[key][2], sums[key][3])).ToList()));
        }

        return days;
    }

    private static int Minutes(TimeOnly time) => (time.Hour * 60) + time.Minute;
}
