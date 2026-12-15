using FluentResults;
using FluentValidation;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Helios.Shared.Application.Behaviors;

/// <summary>
/// Führt alle registrierten Validatoren für einen Request aus. Fehler werden als
/// <c>Result.Fail</c> mit <see cref="ValidationError"/>-Objekten zurückgegeben –
/// es wird bewusst keine Ausnahme geworfen, damit die API-Schicht ohne
/// Exception-Handling ein einheitliches Problem-Details-Objekt erzeugen kann.
/// </summary>
/// <typeparam name="TRequest">Der Request-Typ.</typeparam>
/// <typeparam name="TResponse">Der Antworttyp (<c>Result</c> oder <c>Result&lt;T&gt;</c>).</typeparam>
public sealed class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;
    private readonly ILogger<ValidationBehavior<TRequest, TResponse>> _logger;

    /// <summary>Erzeugt das Behavior.</summary>
    /// <param name="validators">Alle registrierten Validatoren des Requests.</param>
    /// <param name="logger">Logger.</param>
    public ValidationBehavior(
        IEnumerable<IValidator<TRequest>> validators,
        ILogger<ValidationBehavior<TRequest, TResponse>> logger)
    {
        _validators = validators;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);

        var validators = _validators as IReadOnlyList<IValidator<TRequest>> ?? [.. _validators];

        if (validators.Count == 0 || !ResultFactory.IsResultType<TResponse>())
        {
            return await next().ConfigureAwait(false);
        }

        var context = new ValidationContext<TRequest>(request);
        var errors = new List<IError>();

        foreach (var validator in validators)
        {
            var validationResult = await validator.ValidateAsync(context, cancellationToken).ConfigureAwait(false);

            if (validationResult.IsValid)
            {
                continue;
            }

            errors.AddRange(validationResult.Errors.Select(failure => new ValidationError(
                failure.PropertyName,
                failure.ErrorMessage,
                IsSecret(failure.PropertyName) ? null : failure.AttemptedValue,
                MapErrorCode(failure.ErrorCode))));
        }

        if (errors.Count == 0)
        {
            return await next().ConfigureAwait(false);
        }

        _logger.LogWarning(
            "Validierung von {RequestName} fehlgeschlagen mit {ErrorCount} Fehler(n).",
            typeof(TRequest).Name,
            errors.Count);

        return ResultFactory.CreateFailedResult<TResponse>(errors);
    }

    /// <summary>
    /// Abgelehnte Passwörter, Tokens und PINs gehören nicht in Fehler-Angaben oder Protokolle. «Pin» nur am Ende des
    /// Namens (<c>Pin</c>, <c>NewPin</c>): ein Vergleich auf «enthält» träfe auch «Shipping» und «Mapping».
    /// </summary>
    private static bool IsSecret(string? propertyName) =>
        propertyName is not null
        && (propertyName.Contains("Password", StringComparison.OrdinalIgnoreCase)
            || propertyName.Contains("Token", StringComparison.OrdinalIgnoreCase)
            || propertyName.EndsWith("Pin", StringComparison.Ordinal));

    private static string MapErrorCode(string? fluentValidationErrorCode) => fluentValidationErrorCode switch
    {
        "NotEmptyValidator" or "NotNullValidator" => ErrorCodes.Validation.Required,
        "RegularExpressionValidator" or "EmailValidator" => ErrorCodes.Validation.InvalidFormat,
        "InclusiveBetweenValidator" or "ExclusiveBetweenValidator" or "GreaterThanValidator"
            or "GreaterThanOrEqualValidator" or "LessThanValidator" or "LessThanOrEqualValidator" =>
            ErrorCodes.Validation.OutOfRange,
        "MaximumLengthValidator" => ErrorCodes.Validation.TooLong,
        "MinimumLengthValidator" => ErrorCodes.Validation.TooShort,
        _ => ErrorCodes.Validation.Failed,
    };
}
