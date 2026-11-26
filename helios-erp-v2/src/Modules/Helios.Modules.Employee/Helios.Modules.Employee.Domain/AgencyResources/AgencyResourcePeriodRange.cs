using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Domain.AgencyResources;

/// <summary>
/// Zeitraum, in dem eine Agentur-Ressource (Agenturmitarbeiter oder Agenturfahrzeug) zur
/// Verfügung steht. Beide Tage gehören dazu. Die Regeln gelten für beide Masken gleich.
/// </summary>
/// <param name="DateFrom">Erster Tag.</param>
/// <param name="DateTo">Letzter Tag, eingeschlossen.</param>
public readonly record struct AgencyResourcePeriodRange(DateOnly DateFrom, DateOnly DateTo)
{
    /// <summary>Der Zeitraum deckt den Tag.</summary>
    public bool Covers(DateOnly day) => DateFrom <= day && day <= DateTo;

    /// <summary>Beide Zeiträume haben mindestens einen Tag gemeinsam.</summary>
    public bool Overlaps(AgencyResourcePeriodRange other) => DateFrom <= other.DateTo && other.DateFrom <= DateTo;

    /// <summary>
    /// Prüft Beginn und Ende: Beide sind gesetzt, und das Ende liegt nicht vor dem Beginn
    /// (Altsystem: Bereichsprüfung der Liste «Detail»).
    /// </summary>
    /// <param name="rulePrefix">Vorsatz des Regelnamens, z. B. <c>employee.agency_vehicle_period</c>.</param>
    public static AgencyResourcePeriodRange Create(DateOnly dateFrom, DateOnly dateTo, string rulePrefix)
    {
        if (dateFrom == default || dateTo == default)
        {
            throw new BusinessRuleViolationException(
                rulePrefix + ".date_missing", "Beginn und Ende des Zeitraums sind erforderlich.");
        }

        if (dateTo < dateFrom)
        {
            throw new BusinessRuleViolationException(
                rulePrefix + ".date_order", "Das Ende des Zeitraums darf nicht vor dem Beginn liegen.");
        }

        return new AgencyResourcePeriodRange(dateFrom, dateTo);
    }

    /// <summary>
    /// Sucht unter den anderen Zeiträumen derselben Ressource einen, der den gewünschten Zeitraum
    /// sperrt, weil er Tage mit ihm gemeinsam hat. <c>null</c>, wenn keiner sperrt.
    /// </summary>
    /// <remarks>
    /// Das Altsystem liess Überschneidungen zu; die Übernahme bringt sie mit. Ein solcher Zeitraum
    /// muss sich weiter ändern lassen: Ein anderer Zeitraum, mit dem sich der geänderte schon vor
    /// der Änderung überschnitt, sperrt deshalb nicht. Mit einem weiteren Zeitraum entsteht so
    /// nie eine Überschneidung.
    /// </remarks>
    /// <param name="others">Die anderen Zeiträume derselben Ressource, ohne den geänderten.</param>
    /// <param name="wanted">Der Zeitraum, wie er gespeichert werden soll.</param>
    /// <param name="previous">Der bisherige Stand des geänderten Zeitraums; <c>null</c> beim Anlegen.</param>
    public static AgencyResourcePeriodRange? FindBlocking(
        IEnumerable<AgencyResourcePeriodRange> others,
        AgencyResourcePeriodRange wanted,
        AgencyResourcePeriodRange? previous)
    {
        ArgumentNullException.ThrowIfNull(others);

        foreach (var other in others)
        {
            if (other.Overlaps(wanted) && !(previous is { } before && other.Overlaps(before)))
            {
                return other;
            }
        }

        return null;
    }
}
