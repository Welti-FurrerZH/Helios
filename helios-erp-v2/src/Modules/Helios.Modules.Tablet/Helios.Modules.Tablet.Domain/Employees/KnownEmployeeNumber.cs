using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Tablet.Domain.Employees;

/// <summary>
/// Personalnummer, die XOR aus einer Mitarbeiterliste kennt (Tabelle
/// <c>tablet.known_employee_numbers</c>, XR-06). Fehlt die Nummer des Teamleiters, schreibt der Lauf
/// zuerst eine Mitarbeiterliste und den Auftrag erst danach (XF-11).
/// </summary>
public sealed class KnownEmployeeNumber : AuditableEntity<Guid>
{
    private KnownEmployeeNumber(Guid id, int number, DateTime sentAt)
        : base(id)
    {
        Number = number;
        FirstSentAt = sentAt;
        LastSentAt = sentAt;
    }

    private KnownEmployeeNumber()
    {
    }

    /// <summary>Die Personalnummer (bzw. Nummer des Agenturmitarbeiters); je Mandant eindeutig.</summary>
    public int Number { get; private set; }

    /// <summary>Erstes Senden in einer Liste (UTC).</summary>
    public DateTime FirstSentAt { get; private set; }

    /// <summary>Letztes Senden in einer Liste (UTC).</summary>
    public DateTime LastSentAt { get; private set; }

    /// <summary>Hält eine gesendete Nummer fest.</summary>
    public static KnownEmployeeNumber Create(Guid id, int number, DateTime sentAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Die Id fehlt.", nameof(id));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return new KnownEmployeeNumber(id, number, TabletClock.Utc(sentAt));
    }

    /// <summary>Die Nummer war wieder in einer Liste.</summary>
    public void Touch(DateTime sentAt)
    {
        var at = TabletClock.Utc(sentAt);
        if (at > LastSentAt)
        {
            LastSentAt = at;
        }
    }
}
