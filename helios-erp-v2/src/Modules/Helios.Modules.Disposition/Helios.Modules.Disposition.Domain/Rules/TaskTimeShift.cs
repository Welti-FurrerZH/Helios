namespace Helios.Modules.Disposition.Domain.Rules;

/// <summary>Zeit «von» und «bis» einer Etappe oder Zuteilung, wie gespeichert (jede darf fehlen).</summary>
public readonly record struct TimeRange(TimeOnly? From, TimeOnly? To)
{
    /// <summary>Keine Zeit.</summary>
    public static readonly TimeRange None = new(null, null);

    /// <summary>Weder «von» noch «bis».</summary>
    public bool IsEmpty => From is null && To is null;

    /// <summary>Das Zeitfenster für die Belegung; <c>null</c> = ganzer Tag.</summary>
    public TimeWindow? Window => TimeWindow.Of(From, To);
}

/// <summary>
/// Ändert die Zeit der Etappe, folgen die Zuteilungen, die bisher genau die Zeit der Etappe trugen;
/// abweichende behalten ihre Zeit (R-16). Das Original überschreibt Beginn und Ende einzeln, sobald
/// sie abweichen (F-05, <c>xsSchedulingManager.cs:2059-2191</c>).
/// </summary>
public static class TaskTimeShift
{
    /// <summary>Die Raster-Schrittweite der Zeiten in Minuten (R-15).</summary>
    public const int GridMinutes = 15;

    /// <summary>Die neue Zeit einer Zuteilung.</summary>
    /// <param name="oldWindow">Bisherige Zeit der Etappe.</param>
    /// <param name="newWindow">Neue Zeit der Etappe.</param>
    /// <param name="assignment">Bisherige Zeit der Zuteilung.</param>
    public static TimeRange Apply(TimeRange oldWindow, TimeRange newWindow, TimeRange assignment) =>
        assignment == oldWindow ? newWindow : assignment;

    /// <summary>Die neuen Zeiten aller Zuteilungen, in derselben Reihenfolge.</summary>
    /// <param name="oldWindow">Bisherige Zeit der Etappe.</param>
    /// <param name="newWindow">Neue Zeit der Etappe.</param>
    /// <param name="assignments">Bisherige Zeiten der Zuteilungen.</param>
    public static IReadOnlyList<TimeRange> Apply(TimeRange oldWindow, TimeRange newWindow, IEnumerable<TimeRange> assignments)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        return assignments.Select(assignment => Apply(oldWindow, newWindow, assignment)).ToList();
    }

    /// <summary>Die Zeit liegt im 15-Minuten-Raster (R-15).</summary>
    public static bool IsOnGrid(TimeOnly time) =>
        time.Second == 0 && time.Millisecond == 0 && time.Minute % GridMinutes == 0;

    /// <summary>
    /// Zeit einer Zuteilung ist gültig (R-15): beide Zeiten leer, oder beide gesetzt, «Start» vor
    /// «Ende» und beide im 15-Minuten-Raster.
    /// </summary>
    public static bool IsValidAssignmentTime(TimeRange range)
    {
        if (range.IsEmpty)
        {
            return true;
        }

        return range is { From: { } from, To: { } to } && from < to && IsOnGrid(from) && IsOnGrid(to);
    }
}
