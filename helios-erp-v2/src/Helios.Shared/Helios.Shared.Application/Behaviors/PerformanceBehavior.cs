using System.Diagnostics;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Helios.Shared.Application.Behaviors;

/// <summary>
/// Erkennt Langläufer. Requests über drei Sekunden werden mit Benutzer- und
/// Mandantenkontext als Warnung protokolliert, damit Performance-Probleme im
/// Produktivbetrieb gezielt analysiert werden können.
/// </summary>
/// <typeparam name="TRequest">Der Request-Typ.</typeparam>
/// <typeparam name="TResponse">Der Antworttyp.</typeparam>
public sealed class PerformanceBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    /// <summary>Schwellenwert in Millisekunden für die Langläufer-Erkennung.</summary>
    public const long LongRunningThresholdMilliseconds = 3000;

    private readonly ILogger<PerformanceBehavior<TRequest, TResponse>> _logger;
    private readonly IEnumerable<ICurrentUser> _currentUsers;

    /// <summary>Erzeugt das Behavior.</summary>
    /// <param name="logger">Logger.</param>
    /// <param name="currentUsers">
    /// Optionaler Benutzerkontext. Wird als Sequenz injiziert, damit das Behavior
    /// auch ohne registrierten Benutzerkontext (z. B. in Hintergrund-Jobs oder
    /// Tests) funktioniert.
    /// </param>
    public PerformanceBehavior(
        ILogger<PerformanceBehavior<TRequest, TResponse>> logger,
        IEnumerable<ICurrentUser> currentUsers)
    {
        _logger = logger;
        _currentUsers = currentUsers;
    }

    /// <inheritdoc />
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);

        var stopwatch = Stopwatch.StartNew();
        var response = await next().ConfigureAwait(false);
        stopwatch.Stop();

        var elapsed = stopwatch.ElapsedMilliseconds;

        if (elapsed <= LongRunningThresholdMilliseconds)
        {
            return response;
        }

        var currentUser = _currentUsers.FirstOrDefault();

        _logger.LogWarning(
            "Langläufer erkannt: {RequestName} benötigte {ElapsedMilliseconds} ms (Schwelle {ThresholdMilliseconds} ms). Benutzer: {UserName}, Mandant: {TenantId}.",
            typeof(TRequest).Name,
            elapsed,
            LongRunningThresholdMilliseconds,
            currentUser?.UserName ?? "(unbekannt)",
            currentUser?.TenantId?.Value.ToString() ?? "(kein Mandant)");

        return response;
    }
}
