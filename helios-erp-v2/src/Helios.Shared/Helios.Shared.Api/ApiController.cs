using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Shared.Api;

/// <summary>
/// Basisklasse der Modul-Controller. Controller enthalten keine Fachlogik: sie
/// übersetzen HTTP in Abfragen und Befehle und Ergebnisse zurück in HTTP.
/// </summary>
[ApiController]
[Produces("application/json")]
public abstract class ApiController(ISender sender) : ControllerBase
{
    protected ISender Sender { get; } = sender;

    /// <summary>Wandelt ein fehlgeschlagenes Ergebnis in eine Problem-Antwort (RFC 9457).</summary>
    protected ObjectResult Failure(IResultBase result) => ResultProblem.ToObjectResult(result, HttpContext);
}

/// <summary>Abbildung der Anwendungsfehler auf HTTP-Statuscodes und Problem-Antworten.</summary>
/// <remarks>
/// Je Fehler gehen Code, Meldung, Feld und Regel hinaus, dazu genau zwei weitere Metadaten, damit eine
/// Maske die genannten Zeilen markieren kann: <see cref="LineSequencesMetadataKey"/> und
/// <see cref="OrderPositionIdsMetadataKey"/>. Alle übrigen Metadaten (Befehl, Typ, eingegebener Wert …)
/// bleiben auf dem Server.
/// </remarks>
public static class ResultProblem
{
    /// <summary>Metadatum eines Fehlers: die betroffenen Positionen des Belegs (Nummern), z. B. «Position 3».</summary>
    public const string LineSequencesMetadataKey = "lineSequences";

    /// <summary>Metadatum eines Fehlers: die betroffenen Auftragspositionen (Ids).</summary>
    public const string OrderPositionIdsMetadataKey = "orderPositionIds";

    public static int StatusCodeFor(IError? error) => error switch
    {
        ValidationError => StatusCodes.Status400BadRequest,
        UnauthorizedError => StatusCodes.Status401Unauthorized,
        ForbiddenError => StatusCodes.Status403Forbidden,
        NotFoundError => StatusCodes.Status404NotFound,
        ConflictError => StatusCodes.Status409Conflict,
        BusinessRuleError => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status500InternalServerError,
    };

    public static ObjectResult ToObjectResult(IResultBase result, HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(httpContext);

        var first = result.Errors.Count > 0 ? result.Errors[0] : null;
        var status = StatusCodeFor(first);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = TitleFor(status),
            Detail = first?.Message,
            Instance = httpContext.Request.Path,
        };

        problem.Extensions["code"] = (first as Error)?.Code ?? ErrorCodes.Technical.Unexpected;
        problem.Extensions["errors"] = result.Errors.Select(Describe).ToArray();

        return new ObjectResult(problem)
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" },
        };
    }

    private static Dictionary<string, object?> Describe(IError error)
    {
        var entry = new Dictionary<string, object?>
        {
            ["code"] = (error as Error)?.Code ?? ErrorCodes.Technical.Unexpected,
            ["message"] = error.Message,
        };

        if (error is ValidationError validation)
        {
            entry["property"] = validation.PropertyName;
        }

        if (error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule))
        {
            entry["rule"] = rule;
        }

        // Nur diese beiden, und nur als Liste von Nummern bzw. Ids; ein anderer Wert geht nicht hinaus.
        if (error.Metadata.TryGetValue(LineSequencesMetadataKey, out var sequences) && sequences is IEnumerable<int> numbers)
        {
            entry[LineSequencesMetadataKey] = numbers.ToArray();
        }

        if (error.Metadata.TryGetValue(OrderPositionIdsMetadataKey, out var positions) && positions is IEnumerable<Guid> ids)
        {
            entry[OrderPositionIdsMetadataKey] = ids.ToArray();
        }

        return entry;
    }

    public static string TitleFor(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "Die Eingabe ist ungültig.",
        StatusCodes.Status401Unauthorized => "Anmeldung erforderlich.",
        StatusCodes.Status403Forbidden => "Keine Berechtigung.",
        StatusCodes.Status404NotFound => "Nicht gefunden.",
        StatusCodes.Status409Conflict => "Konflikt mit dem aktuellen Stand.",
        StatusCodes.Status422UnprocessableEntity => "Eine Geschäftsregel ist verletzt.",
        StatusCodes.Status429TooManyRequests => "Zu viele Anfragen.",
        _ => "Unerwarteter Fehler.",
    };
}

/// <summary>
/// Übersetzt Domänen-Ausnahmen, die nicht als Ergebnis zurückgegeben wurden, in Problem-Antworten.
/// Wichtigster Fall: der Versionskonflikt beim Speichern (zwei gleichzeitige Änderungen).
/// </summary>
public sealed class DomainExceptionHandler(ILogger<DomainExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DomainException domainException)
        {
            return false;
        }

        var status = domainException is ConcurrencyConflictException
            ? StatusCodes.Status409Conflict
            : StatusCodes.Status422UnprocessableEntity;

        logger.LogInformation(exception, "Domänen-Ausnahme {Code} wird als HTTP {Status} gemeldet.", domainException.Code, status);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = ResultProblem.TitleFor(status),
            Detail = domainException.Message,
            Instance = httpContext.Request.Path,
        };
        problem.Extensions["code"] = domainException.Code;

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken)
            .ConfigureAwait(false);
        return true;
    }
}

public static class ApiServiceCollectionExtensions
{
    /// <summary>Registriert Problem-Antworten und die Behandlung von Domänen-Ausnahmen.</summary>
    public static IServiceCollection AddHeliosApi(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<DomainExceptionHandler>();

        // Zu grosse Anfrage beim Lesen des Körpers (BadHttpRequestException) mit ihrem Status (413) statt 500.
        services.Configure<ExceptionHandlerOptions>(options => options.StatusCodeSelector = exception =>
            exception is BadHttpRequestException badRequest ? badRequest.StatusCode : StatusCodes.Status500InternalServerError);

        // Fehler beim Lesen der Anfrage (falscher Typ, fehlendes Feld) im selben Format wie alle
        // anderen Eingabefehler, damit die Oberfläche nur eine Form kennen muss.
        services.Configure<ApiBehaviorOptions>(options => options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(entry => entry.Value is { Errors.Count: > 0 })
                .SelectMany(entry => entry.Value!.Errors.Select(_ => new Dictionary<string, object?>
                {
                    ["code"] = ErrorCodes.Validation.InvalidFormat,
                    ["message"] = "Der Wert ist ungültig.",
                    ["property"] = entry.Key.TrimStart('$', '.'),
                }))
                .ToArray();

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = ResultProblem.TitleFor(StatusCodes.Status400BadRequest),
                Detail = "Die Anfrage enthält ungültige Werte.",
                Instance = context.HttpContext.Request.Path,
            };
            problem.Extensions["code"] = ErrorCodes.Validation.Failed;
            problem.Extensions["errors"] = errors;

            return new ObjectResult(problem)
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ContentTypes = { "application/problem+json" },
            };
        });

        return services;
    }
}
