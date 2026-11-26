namespace Helios.Modules.Disposition.Domain.Rules;

/// <summary>
/// Zeitfenster an einem Tag. Fehlt eine Zeit oder liegt «bis» nicht nach «von», gibt es kein
/// Fenster: Die Belegung gilt dann den ganzen Tag (R-21; dieselbe Regel wie
/// <c>AssignmentOccupancy</c> im Auftrag, auf das die Disposition nicht verweist).
/// </summary>
public readonly record struct TimeWindow(TimeOnly From, TimeOnly To)
{
    /// <summary>Ein Fenster aus zwei Zeiten; <c>null</c>, wenn eine fehlt oder «bis» nicht nach «von» liegt.</summary>
    public static TimeWindow? Of(TimeOnly? from, TimeOnly? to) =>
        from is { } start && to is { } end && end > start ? new TimeWindow(start, end) : null;

    /// <summary>Fenster einer Zuteilung: Depot-Zeit, ohne Depot-Zeit die Kundenzeit (R-02).</summary>
    public static TimeWindow? Of(TimeOnly? depotFrom, TimeOnly? depotTo, TimeOnly? customerFrom, TimeOnly? customerTo) =>
        Of(depotFrom, depotTo) ?? Of(customerFrom, customerTo);

    /// <summary>Schneiden sich zwei Fenster? Ein fehlendes ist der ganze Tag; Fenster, die sich nur berühren, schneiden sich nicht.</summary>
    public static bool Intersect(TimeWindow? first, TimeWindow? second) =>
        first is not { } a || second is not { } b || (a.From < b.To && b.From < a.To);
}

/// <summary>Art eines Konflikts (R-22 a bis e).</summary>
public enum BoardConflictKind
{
    /// <summary>(a) Ganztägige Absenz am Tag.</summary>
    AbsenceFullDay = 1,

    /// <summary>(b) Absenz, deren Zeit das Fenster schneidet.</summary>
    Absence = 2,

    /// <summary>(c) Andere Zuteilung derselben Ressource (disponiert oder Wunsch, R-23), die Tag und Fenster schneidet.</summary>
    Assignment = 3,

    /// <summary>(d) Agentur-Ressource ausserhalb ihres Gültigkeitszeitraums.</summary>
    AgencyPeriod = 4,

    /// <summary>(e) Ressource nicht aktiv.</summary>
    Inactive = 5,
}

/// <summary>Die geplante Zuteilung einer Ressource an die Etappe.</summary>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="DateFrom">Erster Tag (der Etappe).</param>
/// <param name="DateTo">Letzter Tag (eingeschlossen).</param>
/// <param name="TimeFrom">Beginn des Fensters; leer = ganzer Tag.</param>
/// <param name="TimeTo">Ende des Fensters; leer = ganzer Tag.</param>
public sealed record ConflictCandidate(int ResourceKind, Guid ResourceId, DateOnly DateFrom, DateOnly DateTo, TimeOnly? TimeFrom, TimeOnly? TimeTo);

/// <summary>Ausfall einer Ressource an einem Tag.</summary>
public sealed record ConflictAbsence(int ResourceKind, Guid ResourceId, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo);

/// <summary>Bestehende Zuteilung einer Ressource (Wunsch oder disponiert).</summary>
/// <param name="TaskId">Etappe der Zuteilung; Zuteilungen der geprüften Etappe zählen nicht.</param>
public sealed record ConflictBusy(Guid TaskId, int ResourceKind, Guid ResourceId, DateOnly DateFrom, DateOnly DateTo, TimeOnly? TimeFrom, TimeOnly? TimeTo, bool IsWish);

/// <summary>Gültigkeitszeitraum einer Agentur-Ressource; beide Tage eingeschlossen.</summary>
public sealed record ConflictAgencyPeriod(int ResourceKind, Guid ResourceId, DateOnly DateFrom, DateOnly DateTo);

/// <summary>Eine Ressource (Art und Id).</summary>
public sealed record ConflictResource(int ResourceKind, Guid ResourceId);

/// <summary>Ein gefundener Konflikt.</summary>
/// <param name="Date">Tag des Konflikts (Tag der Absenz, erster gemeinsamer Tag, erster ungültiger Tag).</param>
/// <param name="TimeFrom">Beginn der Absenz bzw. der anderen Zuteilung; leer = ganzer Tag.</param>
/// <param name="TimeTo">Ende der Absenz bzw. der anderen Zuteilung; leer = ganzer Tag.</param>
/// <param name="OtherTaskId">Etappe der anderen Zuteilung (nur <see cref="BoardConflictKind.Assignment"/>).</param>
/// <param name="IsWish">Die andere Zuteilung ist ein Wunsch (nur <see cref="BoardConflictKind.Assignment"/>).</param>
public sealed record BoardConflict(
    int ResourceKind,
    Guid ResourceId,
    BoardConflictKind Kind,
    DateOnly Date,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    Guid? OtherTaskId,
    bool IsWish = false);

/// <summary>
/// Konflikte einer geplanten Zuteilung (R-22). Das Original prüft nichts; Ausfälle und
/// Überschneidungen sind dort nur sichtbar. Wirkung nach R-24: (a) bis (d) warnen und verlangen eine
/// Bestätigung, (e) wird abgelehnt.
/// </summary>
public static class BoardConflicts
{
    /// <summary>Kennung eines Konflikts in der API (<c>BoardConflictDto.Kind</c>).</summary>
    public static string Code(BoardConflictKind kind) => kind switch
    {
        BoardConflictKind.AbsenceFullDay => "absence_full_day",
        BoardConflictKind.Absence => "absence",
        BoardConflictKind.Assignment => "assignment",
        BoardConflictKind.AgencyPeriod => "agency_period",
        BoardConflictKind.Inactive => "inactive",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art eines Konflikts."),
    };

    /// <summary>
    /// Der Konflikt verhindert das Speichern auch mit Bestätigung: (e) immer, (a) bis (d) nur bei
    /// <c>ConflictPolicy = Block</c> (R-24).
    /// </summary>
    /// <param name="kind">Art des Konflikts.</param>
    /// <param name="blockAll">Einstellung <c>Block</c>.</param>
    public static bool IsBlocking(BoardConflictKind kind, bool blockAll) => blockAll || kind == BoardConflictKind.Inactive;

    /// <summary>Prüft die geplanten Zuteilungen einer Etappe.</summary>
    /// <param name="taskId">Die Etappe; ihre eigenen Zuteilungen in <paramref name="busy"/> zählen nicht.</param>
    /// <param name="candidates">Die geplanten Zuteilungen.</param>
    /// <param name="absences">Ausfälle der Ressourcen im Zeitraum.</param>
    /// <param name="busy">Bestehende Zuteilungen aller Bereiche im Zeitraum (disponiert und Wünsche, R-23).</param>
    /// <param name="agencyPeriods">Gültigkeitszeiträume der Agentur-Ressourcen; für Arten 1 und 2 ohne Belang.</param>
    /// <param name="inactive">Nicht aktive Ressourcen.</param>
    /// <returns>Die Konflikte in der Reihenfolge der Zuteilungen, je Zuteilung (e), (d), (a)/(b) nach Tag, (c) nach Tag.</returns>
    public static IReadOnlyList<BoardConflict> Check(
        Guid taskId,
        IEnumerable<ConflictCandidate> candidates,
        IEnumerable<ConflictAbsence> absences,
        IEnumerable<ConflictBusy> busy,
        IEnumerable<ConflictAgencyPeriod> agencyPeriods,
        IEnumerable<ConflictResource> inactive)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(absences);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(agencyPeriods);
        ArgumentNullException.ThrowIfNull(inactive);

        var absencesByResource = absences.ToLookup(absence => (absence.ResourceKind, absence.ResourceId));
        var busyByResource = busy
            .Where(entry => entry.TaskId != taskId)
            .ToLookup(entry => (entry.ResourceKind, entry.ResourceId));
        var periodsByResource = agencyPeriods.ToLookup(period => (period.ResourceKind, period.ResourceId));
        var inactiveSet = inactive.Select(resource => (resource.ResourceKind, resource.ResourceId)).ToHashSet();

        var result = new List<BoardConflict>();
        foreach (var candidate in candidates)
        {
            var key = (candidate.ResourceKind, candidate.ResourceId);
            var dateTo = candidate.DateTo < candidate.DateFrom ? candidate.DateFrom : candidate.DateTo;
            var window = TimeWindow.Of(candidate.TimeFrom, candidate.TimeTo);

            // (e) nicht aktiv
            if (inactiveSet.Contains(key))
            {
                result.Add(new BoardConflict(candidate.ResourceKind, candidate.ResourceId, BoardConflictKind.Inactive, candidate.DateFrom, null, null, null));
            }

            // (d) Agentur-Ressource ausserhalb ihres Gültigkeitszeitraums: der erste Tag ohne Zeitraum.
            if (candidate.ResourceKind is 3 or 4
                && FirstDayOutside(candidate.DateFrom, dateTo, periodsByResource[key]) is { } outside)
            {
                result.Add(new BoardConflict(candidate.ResourceKind, candidate.ResourceId, BoardConflictKind.AgencyPeriod, outside, null, null, null));
            }

            // (a), (b) Absenzen
            foreach (var absence in absencesByResource[key]
                .Where(absence => absence.Date >= candidate.DateFrom && absence.Date <= dateTo)
                .OrderBy(absence => absence.Date)
                .ThenBy(absence => absence.TimeFrom ?? TimeOnly.MinValue))
            {
                var absenceWindow = TimeWindow.Of(absence.TimeFrom, absence.TimeTo);
                if (absenceWindow is null)
                {
                    result.Add(new BoardConflict(candidate.ResourceKind, candidate.ResourceId, BoardConflictKind.AbsenceFullDay, absence.Date, null, null, null));
                }
                else if (TimeWindow.Intersect(window, absenceWindow))
                {
                    result.Add(new BoardConflict(candidate.ResourceKind, candidate.ResourceId, BoardConflictKind.Absence, absence.Date, absence.TimeFrom, absence.TimeTo, null));
                }
            }

            // (c) andere Zuteilungen derselben Ressource
            foreach (var other in busyByResource[key]
                .Where(other => other.DateFrom <= dateTo && candidate.DateFrom <= (other.DateTo < other.DateFrom ? other.DateFrom : other.DateTo))
                .OrderBy(other => other.DateFrom)
                .ThenBy(other => other.TimeFrom ?? TimeOnly.MinValue))
            {
                var otherWindow = TimeWindow.Of(other.TimeFrom, other.TimeTo);
                if (!TimeWindow.Intersect(window, otherWindow))
                {
                    continue;
                }

                var day = other.DateFrom > candidate.DateFrom ? other.DateFrom : candidate.DateFrom;
                result.Add(new BoardConflict(
                    candidate.ResourceKind,
                    candidate.ResourceId,
                    BoardConflictKind.Assignment,
                    day,
                    otherWindow?.From,
                    otherWindow?.To,
                    other.TaskId,
                    other.IsWish));
            }
        }

        return result;
    }

    // Erster Tag des Zeitraums, den kein Gültigkeitszeitraum enthält; null, wenn alle Tage gedeckt sind.
    private static DateOnly? FirstDayOutside(DateOnly from, DateOnly to, IEnumerable<ConflictAgencyPeriod> periods)
    {
        var ordered = periods
            .Where(period => period.DateTo >= from && period.DateFrom <= to)
            .OrderBy(period => period.DateFrom)
            .ToList();

        var day = from;
        foreach (var period in ordered)
        {
            if (period.DateFrom > day)
            {
                return day;
            }

            if (period.DateTo >= day)
            {
                if (period.DateTo >= to)
                {
                    return null;
                }

                day = period.DateTo.AddDays(1);
            }
        }

        return day <= to ? day : null;
    }
}
