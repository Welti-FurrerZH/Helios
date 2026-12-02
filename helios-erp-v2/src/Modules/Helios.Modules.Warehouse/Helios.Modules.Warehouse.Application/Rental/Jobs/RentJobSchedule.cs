namespace Helios.Modules.Warehouse.Application.Rental.Jobs;

/// <summary>
/// Wann ein Nachtlauf des Mietkontos fällig ist (Entwurf «Mietkonto» 2.5, 8.7): einmal je Tag zur
/// eingestellten Uhrzeit (Schweizer Zeit). Läuft der Host zu dieser Zeit nicht, holt er den Lauf
/// innerhalb von <see cref="CatchUpWindow"/> nach; danach gilt der Tag als ausgefallen und wird nicht
/// nachgeholt (wie der SQL-Agent des Originals, R-50).
/// </summary>
/// <remarks>
/// Ohne Fenster würde ein Neustart am Nachmittag den Lauf «automatisch schliessen» für Positionen
/// ausführen, die erst am Morgen geliefert wurden; das Original schliesst sie erst in der folgenden
/// Nacht.
/// </remarks>
public static class RentJobSchedule
{
    /// <summary>So lange nach der eingestellten Uhrzeit wird ein verpasster Lauf noch gestartet.</summary>
    public static readonly TimeSpan CatchUpWindow = TimeSpan.FromHours(3);

    /// <summary>
    /// Der Tag, für den der Lauf jetzt fällig ist, oder <c>null</c>. Fällig ist der Tag <c>d</c>, wenn
    /// <c>d + time ≤ now &lt; d + time + CatchUpWindow</c> gilt und für <c>d</c> noch kein Lauf gestartet
    /// wurde. Ein Fenster über Mitternacht gehört zum Vortag.
    /// </summary>
    /// <param name="swissNow">Jetzt in Schweizer Ortszeit.</param>
    /// <param name="time">Eingestellte Uhrzeit des Laufs.</param>
    /// <param name="lastRunDate">Tag des zuletzt gestarteten Laufs dieses Dienstes, sonst <c>null</c>.</param>
    /// <returns>Der fällige Tag oder <c>null</c>.</returns>
    public static DateOnly? DueDate(DateTime swissNow, TimeOnly time, DateOnly? lastRunDate)
    {
        var today = DateOnly.FromDateTime(swissNow);
        foreach (var day in new[] { today, today.AddDays(-1) })
        {
            var start = day.ToDateTime(time);
            if (swissNow >= start && swissNow < start + CatchUpWindow)
            {
                return lastRunDate == day ? null : day;
            }
        }

        return null;
    }
}
