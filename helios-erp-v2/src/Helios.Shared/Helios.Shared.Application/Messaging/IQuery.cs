using FluentResults;
using MediatR;

namespace Helios.Shared.Application.Messaging;

/// <summary>
/// Lesende Abfrage. Queries verändern keinen Zustand und werden daher nicht in
/// eine Transaktion eingebettet.
/// </summary>
/// <typeparam name="TResponse">Typ des Abfrageergebnisses.</typeparam>
public interface IQuery<TResponse> : IRequest<Result<TResponse>>, IBaseQuery
{
}

/// <summary>Nicht-generischer Marker für alle Queries.</summary>
public interface IBaseQuery
{
}

/// <summary>
/// Kennzeichnet eine Query, deren Ergebnis zwischengespeichert werden darf.
/// Wird vom <c>CachingBehavior</c> ausgewertet.
/// </summary>
public interface ICacheableQuery
{
    /// <summary>Eindeutiger Cache-Schlüssel der Abfrage (inklusive Parameter und Mandant).</summary>
    string CacheKey { get; }

    /// <summary>Gültigkeitsdauer; <c>null</c> verwendet den Standardwert des Cache-Dienstes.</summary>
    TimeSpan? Expiration { get; }
}
