namespace Helios.Modules.Disposition.Domain.Rules;

/// <summary>
/// Eine Menge, die in einem Zeitraum gilt: der Bedarf einer Etappe an einer Funktion oder ein Abzug
/// (Absenz und disponierter Einsatz positiv, Agentur-Ressource negativ), R-30.
/// </summary>
/// <param name="DateFrom">Erster Tag.</param>
/// <param name="DateTo">Letzter Tag (eingeschlossen); leer = nur der erste Tag.</param>
/// <param name="TimeFrom">Beginn am Tag; leer = ab 00:00.</param>
/// <param name="TimeTo">Ende am Tag; leer = bis Tagesende.</param>
/// <param name="Quantity">Menge; bei Abzügen darf sie negativ sein.</param>
public sealed record CapacityLoad(DateOnly DateFrom, DateOnly? DateTo, TimeOnly? TimeFrom, TimeOnly? TimeTo, decimal Quantity);

/// <summary>Zusammengefasste Schritte gleicher Restmenge an einem Tag.</summary>
/// <param name="FromMinute">Beginn in Minuten seit Mitternacht.</param>
/// <param name="ToMinute">Ende in Minuten seit Mitternacht (höchstens 1440).</param>
/// <param name="Rest">Restmenge.</param>
/// <param name="Band">Farbstufe 1 bis 7 (<see cref="CapacityBands.For"/>).</param>
public sealed record CapacityRun(int FromMinute, int ToMinute, decimal Rest, int Band)
{
    /// <summary>Beginn als Uhrzeit.</summary>
    public TimeOnly From => new(FromMinute / 60, FromMinute % 60);

    /// <summary>Ende als Uhrzeit; das Tagesende (1440) ist 23:59:59.9999999.</summary>
    public TimeOnly To => ToMinute >= CapacityCalculator.MinutesPerDay ? TimeOnly.MaxValue : new TimeOnly(ToMinute / 60, ToMinute % 60);
}

/// <summary>
/// Restmenge der Planung (R-30; Original <c>xsPlanningManager.cs:1302-1356</c>):
/// <c>Rest = Verfügbar − Σ Bedarf der Etappen, die den Schritt überdecken − Σ Abzüge</c>.
/// </summary>
/// <remarks>
/// Berichtigt (F-10, Reg. C-056): Der Aufrufer zählt den Bedarf nur für Etappen, die nicht gesperrt
/// sind; gesperrte zählen über ihre Zuteilungen (Abzüge). Diese Funktion rechnet, was sie erhält.
/// </remarks>
public static class CapacityCalculator
{
    /// <summary>Schrittweite in Minuten.</summary>
    public const int StepMinutes = 15;

    /// <summary>Minuten eines Tages.</summary>
    public const int MinutesPerDay = 24 * 60;

    /// <summary>Schritte eines Tages.</summary>
    public const int StepsPerDay = MinutesPerDay / StepMinutes;

    /// <summary>
    /// Überdeckt die Menge den Schritt? Datum von ≤ Tag ≤ Datum bis, Zeit von ≤ Schrittbeginn und
    /// (Zeit bis &gt; Schrittbeginn oder Zeit bis leer).
    /// </summary>
    public static bool Covers(CapacityLoad load, DateOnly day, TimeOnly stepStart)
    {
        ArgumentNullException.ThrowIfNull(load);
        var dateTo = load.DateTo is { } to && to >= load.DateFrom ? to : load.DateFrom;
        if (day < load.DateFrom || day > dateTo)
        {
            return false;
        }

        return (load.TimeFrom is not { } from || from <= stepStart)
            && (load.TimeTo is not { } until || until > stepStart);
    }

    /// <summary>Restmenge einer Funktion in einem Schritt.</summary>
    /// <param name="available">Verfügbare Menge der Funktion.</param>
    /// <param name="demand">Bedarf der Etappen an dieser Funktion.</param>
    /// <param name="deductions">Abzüge dieser Funktion.</param>
    /// <param name="day">Der Tag.</param>
    /// <param name="stepStart">Beginn des Schritts.</param>
    public static decimal Remaining(
        decimal available,
        IEnumerable<CapacityLoad> demand,
        IEnumerable<CapacityLoad> deductions,
        DateOnly day,
        TimeOnly stepStart)
    {
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentNullException.ThrowIfNull(deductions);

        var rest = available;
        foreach (var load in demand)
        {
            if (Covers(load, day, stepStart))
            {
                rest -= load.Quantity;
            }
        }

        foreach (var load in deductions)
        {
            if (Covers(load, day, stepStart))
            {
                rest -= load.Quantity;
            }
        }

        return rest;
    }

    /// <summary>Restmenge je Schritt eines Tages (96 Werte zu 15 Minuten).</summary>
    public static IReadOnlyList<decimal> RemainingByStep(
        decimal available,
        IEnumerable<CapacityLoad> demand,
        IEnumerable<CapacityLoad> deductions,
        DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentNullException.ThrowIfNull(deductions);

        // Nur was den Tag berührt, zählt in den 96 Schritten.
        var loads = demand.Concat(deductions)
            .Where(load => day >= load.DateFrom && day <= (load.DateTo is { } to && to >= load.DateFrom ? to : load.DateFrom))
            .ToList();

        var result = new decimal[StepsPerDay];
        for (var step = 0; step < StepsPerDay; step++)
        {
            var minute = step * StepMinutes;
            var stepStart = new TimeOnly(minute / 60, minute % 60);
            var rest = available;
            foreach (var load in loads)
            {
                if (Covers(load, day, stepStart))
                {
                    rest -= load.Quantity;
                }
            }

            result[step] = rest;
        }

        return result;
    }

    /// <summary>Der Tag als Folge zusammengefasster Schritte gleicher Restmenge, mit Farbstufe.</summary>
    public static IReadOnlyList<CapacityRun> Runs(
        decimal available,
        IEnumerable<CapacityLoad> demand,
        IEnumerable<CapacityLoad> deductions,
        DateOnly day)
    {
        var steps = RemainingByStep(available, demand, deductions, day);
        var runs = new List<CapacityRun>();
        var start = 0;
        for (var step = 1; step <= steps.Count; step++)
        {
            if (step < steps.Count && steps[step] == steps[start])
            {
                continue;
            }

            runs.Add(new CapacityRun(start * StepMinutes, step * StepMinutes, steps[start], CapacityBands.For(steps[start])));
            start = step;
        }

        return runs;
    }
}

/// <summary>
/// Farbband der Restmenge (R-32; Original <c>Planning.resolved.xml:200-206</c>,
/// <c>xsPlanningManager.cs:1357-1385</c>). Berichtigt mit lückenlosen Grenzen (F-09): Im Original
/// treffen Restmengen zwischen 0 und −1 keine Stufe.
/// </summary>
public static class CapacityBands
{
    /// <summary>Anzahl Stufen.</summary>
    public const int Count = 7;

    /// <summary>
    /// Stufe 1 (grün, Rest ≥ 11), 2 (≥ 6), 3 (≥ 1), 4 (gelb, ≥ 0), 5 (≥ −5), 6 (≥ −10), 7 (rot, darunter).
    /// </summary>
    public static int For(decimal rest) => rest switch
    {
        >= 11m => 1,
        >= 6m => 2,
        >= 1m => 3,
        >= 0m => 4,
        >= -5m => 5,
        >= -10m => 6,
        _ => 7,
    };
}

/// <summary>Raster der Planung (R-35).</summary>
public static class PlanningGrid
{
    /// <summary>Längster Zeitraum der Planung in Tagen (Grenze des Auftrags, <c>OrderSchedulingRules.MaxSchedulableRangeDays</c>).</summary>
    public const int MaxRangeDays = 92;

    /// <summary>
    /// Startraster in Minuten nach Anzahl Tage: 1 Tag 15 Minuten, 2 Tage 30 Minuten, 3 bis 4 Tage
    /// 1 Stunde, ab 5 Tagen 3 Stunden.
    /// </summary>
    public static int StartUnit(int days) => days switch
    {
        <= 1 => 15,
        2 => 30,
        <= 4 => 60,
        _ => 180,
    };

    /// <summary>Anzahl Tage eines Zeitraums, beide Tage eingeschlossen; 0, wenn das Ende vor dem Beginn liegt.</summary>
    public static int Days(DateOnly from, DateOnly to) => to < from ? 0 : to.DayNumber - from.DayNumber + 1;

    /// <summary>Der Zeitraum ist zulässig: Ende nicht vor Beginn, höchstens <see cref="MaxRangeDays"/> Tage Abstand.</summary>
    public static bool IsValidRange(DateOnly from, DateOnly to) => to >= from && to.DayNumber - from.DayNumber <= MaxRangeDays;
}
