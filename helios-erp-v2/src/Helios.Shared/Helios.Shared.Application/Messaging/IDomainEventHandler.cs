using Helios.Shared.Domain.Primitives;
using MediatR;

namespace Helios.Shared.Application.Messaging;

/// <summary>
/// MediatR-Hülle für ein Domain Event. Sie bildet die Brücke zwischen der
/// MediatR-freien Domain-Schicht und dem Notification-Mechanismus von MediatR.
/// </summary>
/// <typeparam name="TDomainEvent">Der konkrete Domain-Event-Typ.</typeparam>
/// <param name="DomainEvent">Das transportierte Domain Event.</param>
public sealed record DomainEventNotification<TDomainEvent>(TDomainEvent DomainEvent) : INotification
    where TDomainEvent : IDomainEvent;

/// <summary>
/// Handler für ein Domain Event. Die Implementierung verarbeitet das Ereignis
/// nach erfolgreichem Speichern des Aggregats.
/// </summary>
/// <typeparam name="TDomainEvent">Der konkrete Domain-Event-Typ.</typeparam>
public interface IDomainEventHandler<TDomainEvent> : INotificationHandler<DomainEventNotification<TDomainEvent>>
    where TDomainEvent : IDomainEvent
{
}
