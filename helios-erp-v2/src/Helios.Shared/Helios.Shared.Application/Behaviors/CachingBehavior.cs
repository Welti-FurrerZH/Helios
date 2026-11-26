using FluentResults;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Messaging;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Helios.Shared.Application.Behaviors;

/// <summary>
/// Cache-Aside für Abfragen, die <see cref="ICacheableQuery"/> implementieren.
/// Nur erfolgreiche Ergebnisse werden abgelegt; Kommandos werden ignoriert.
/// </summary>
/// <typeparam name="TRequest">Der Request-Typ.</typeparam>
/// <typeparam name="TResponse">Der Antworttyp.</typeparam>
public sealed class CachingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IEnumerable<ICacheService> _cacheServices;
    private readonly ILogger<CachingBehavior<TRequest, TResponse>> _logger;

    /// <summary>Erzeugt das Behavior.</summary>
    /// <param name="cacheServices">
    /// Optionaler Cache-Dienst. Ohne registrierte Implementierung arbeitet die
    /// Pipeline transparent ohne Caching weiter.
    /// </param>
    /// <param name="logger">Logger.</param>
    public CachingBehavior(
        IEnumerable<ICacheService> cacheServices,
        ILogger<CachingBehavior<TRequest, TResponse>> logger)
    {
        _cacheServices = cacheServices;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);

        var cacheService = _cacheServices.FirstOrDefault();

        if (request is not ICacheableQuery cacheable || cacheService is null)
        {
            return await next().ConfigureAwait(false);
        }

        var cached = await cacheService
            .GetAsync<CacheEnvelope<TResponse>>(cacheable.CacheKey, cancellationToken)
            .ConfigureAwait(false);

        if (cached is not null)
        {
            _logger.LogDebug(
                "Cache-Treffer für {RequestName} (Schlüssel {CacheKey}).",
                typeof(TRequest).Name,
                cacheable.CacheKey);

            return cached.Value;
        }

        var response = await next().ConfigureAwait(false);

        if (response is IResultBase { IsFailed: true })
        {
            return response;
        }

        await cacheService
            .SetAsync(
                cacheable.CacheKey,
                new CacheEnvelope<TResponse>(response),
                cacheable.Expiration,
                cancellationToken)
            .ConfigureAwait(false);

        _logger.LogDebug(
            "Ergebnis von {RequestName} zwischengespeichert (Schlüssel {CacheKey}).",
            typeof(TRequest).Name,
            cacheable.CacheKey);

        return response;
    }
}

/// <summary>
/// Referenztyp-Hülle für gecachte Werte. Notwendig, weil <see cref="ICacheService"/>
/// aus Serialisierungsgründen ausschliesslich Referenztypen unterstützt.
/// </summary>
/// <typeparam name="TValue">Typ des gecachten Werts.</typeparam>
/// <param name="Value">Der gecachte Wert.</param>
public sealed record CacheEnvelope<TValue>(TValue Value);
