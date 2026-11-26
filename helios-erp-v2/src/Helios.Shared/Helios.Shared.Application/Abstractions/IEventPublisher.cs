using Helios.Shared.Application.Messaging;

namespace Helios.Shared.Application.Abstractions;

/// <summary>
/// Versendet modulübergreifende Integration Events. Die Implementierung nutzt
/// später MassTransit mit RabbitMQ und ein Outbox-Muster.
/// </summary>
public interface IEventPublisher
{
    /// <summary>Publiziert ein einzelnes Integration Event.</summary>
    /// <param name="integrationEvent">Das zu publizierende Ereignis.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Ein Task, der den Abschluss der Operation signalisiert.</returns>
    Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default);

    /// <summary>Publiziert mehrere Integration Events.</summary>
    /// <param name="integrationEvents">Die zu publizierenden Ereignisse.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Ein Task, der den Abschluss der Operation signalisiert.</returns>
    Task PublishAllAsync(
        IEnumerable<IIntegrationEvent> integrationEvents,
        CancellationToken cancellationToken = default);
}
