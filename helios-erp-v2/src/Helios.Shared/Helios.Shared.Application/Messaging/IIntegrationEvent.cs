namespace Helios.Shared.Application.Messaging;

/// <summary>
/// Modulübergreifendes Ereignis. Integration Events werden später über
/// MassTransit/RabbitMQ verteilt und müssen daher versionierbar und
/// mandantenbezogen sein.
/// </summary>
public interface IIntegrationEvent
{
    /// <summary>Eindeutige Identifikation des Ereignisses (Idempotenz).</summary>
    Guid EventId { get; }

    /// <summary>Zeitpunkt des Auftretens.</summary>
    DateTimeOffset OccurredOn { get; }

    /// <summary>Mandant, in dessen Kontext das Ereignis entstanden ist.</summary>
    Guid TenantId { get; }
}

/// <summary>Abstrakte Basis-Implementierung für Integration Events.</summary>
public abstract record IntegrationEvent : IIntegrationEvent
{
    /// <summary>Erzeugt ein Integration Event für einen Mandanten.</summary>
    /// <param name="tenantId">Der Mandant.</param>
    protected IntegrationEvent(Guid tenantId)
    {
        EventId = Guid.NewGuid();
        OccurredOn = DateTimeOffset.UtcNow;
        TenantId = tenantId;
    }

    /// <inheritdoc />
    public Guid EventId { get; init; }

    /// <inheritdoc />
    public DateTimeOffset OccurredOn { get; init; }

    /// <inheritdoc />
    public Guid TenantId { get; init; }
}
