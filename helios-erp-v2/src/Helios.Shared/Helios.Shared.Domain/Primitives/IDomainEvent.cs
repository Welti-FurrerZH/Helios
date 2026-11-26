namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Vertrag für ein Domain Event. Bewusst OHNE Abhängigkeit auf MediatR,
/// damit die Domain-Schicht frei von Infrastruktur-Paketen bleibt.
/// Die Brücke zu MediatR erfolgt in der Application-Schicht über
/// <c>DomainEventNotification&lt;TDomainEvent&gt;</c>.
/// </summary>
public interface IDomainEvent
{
    /// <summary>Eindeutige Identifikation des Ereignisses (Idempotenz / Outbox).</summary>
    Guid EventId { get; }

    /// <summary>Zeitpunkt des Auftretens (UTC-basiert, mit Offset).</summary>
    DateTimeOffset OccurredOn { get; }
}

/// <summary>
/// Abstrakte Basis-Implementierung für Domain Events.
/// Records eignen sich hier, weil Domain Events unveränderliche Wertobjekte sind.
/// </summary>
public abstract record DomainEvent : IDomainEvent
{
    /// <summary>Erzeugt ein Event mit neuer <see cref="EventId"/> und aktuellem Zeitstempel.</summary>
    protected DomainEvent()
    {
        EventId = Guid.NewGuid();
        OccurredOn = DateTimeOffset.UtcNow;
    }

    /// <summary>Erzeugt ein Event mit explizit vorgegebenen Metadaten (z. B. beim Rehydrieren).</summary>
    /// <param name="eventId">Vorgegebene Event-Id.</param>
    /// <param name="occurredOn">Vorgegebener Zeitpunkt.</param>
    protected DomainEvent(Guid eventId, DateTimeOffset occurredOn)
    {
        EventId = eventId;
        OccurredOn = occurredOn;
    }

    /// <inheritdoc />
    public Guid EventId { get; init; }

    /// <inheritdoc />
    public DateTimeOffset OccurredOn { get; init; }
}
