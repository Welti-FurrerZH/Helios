using System.Diagnostics;
using FluentResults;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Helios.Shared.Application.Behaviors;

/// <summary>
/// Strukturiertes Logging für jeden Request: Name, Dauer, Erfolgsstatus und
/// Korrelations-Id. Requests über 500 ms werden als Warnung protokolliert.
/// </summary>
/// <typeparam name="TRequest">Der Request-Typ.</typeparam>
/// <typeparam name="TResponse">Der Antworttyp.</typeparam>
public sealed class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    /// <summary>Schwellenwert in Millisekunden, ab dem eine Warnung geloggt wird.</summary>
    public const long SlowRequestThresholdMilliseconds = 500;

    private readonly ILogger<LoggingBehavior<TRequest, TResponse>> _logger;

    /// <summary>Erzeugt das Behavior.</summary>
    /// <param name="logger">Logger.</param>
    public LoggingBehavior(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);

        var requestName = typeof(TRequest).Name;
        var correlationId = Activity.Current?.Id ?? Guid.NewGuid().ToString("N");

        using var scope = _logger.BeginScope(new Dictionary<string, object>
        {
            ["RequestName"] = requestName,
            ["CorrelationId"] = correlationId,
        });

        _logger.LogInformation("Request {RequestName} gestartet ({CorrelationId}).", requestName, correlationId);

        var stopwatch = Stopwatch.StartNew();

        try
        {
            var response = await next().ConfigureAwait(false);
            stopwatch.Stop();

            var elapsed = stopwatch.ElapsedMilliseconds;

            if (response is IResultBase { IsFailed: true } failed)
            {
                _logger.LogWarning(
                    "Request {RequestName} fehlgeschlagen nach {ElapsedMilliseconds} ms: {Errors}",
                    requestName,
                    elapsed,
                    string.Join("; ", failed.Errors.Select(error => error.Message)));

                return response;
            }

            if (elapsed > SlowRequestThresholdMilliseconds)
            {
                _logger.LogWarning(
                    "Request {RequestName} war langsam: {ElapsedMilliseconds} ms (Schwelle {ThresholdMilliseconds} ms).",
                    requestName,
                    elapsed,
                    SlowRequestThresholdMilliseconds);
            }
            else
            {
                _logger.LogInformation(
                    "Request {RequestName} erfolgreich in {ElapsedMilliseconds} ms.",
                    requestName,
                    elapsed);
            }

            return response;
        }
        catch (Exception exception)
        {
            stopwatch.Stop();

            _logger.LogError(
                exception,
                "Request {RequestName} brach nach {ElapsedMilliseconds} ms mit einer Ausnahme ab.",
                requestName,
                stopwatch.ElapsedMilliseconds);

            throw;
        }
    }
}
