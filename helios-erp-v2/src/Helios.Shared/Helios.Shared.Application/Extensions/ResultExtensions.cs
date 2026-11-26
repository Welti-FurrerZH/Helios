using FluentResults;
using Helios.Shared.Application.Errors;

namespace Helios.Shared.Application.Extensions;

/// <summary>
/// Hilfsmethoden für die funktionale Verkettung von FluentResults-Ergebnissen.
/// </summary>
public static class ResultExtensions
{
    /// <summary>
    /// Überführt einen möglicherweise fehlenden Wert in ein Ergebnis.
    /// </summary>
    /// <typeparam name="TValue">Typ des Werts.</typeparam>
    /// <param name="value">Der Wert oder <c>null</c>.</param>
    /// <param name="error">Der Fehler für den <c>null</c>-Fall.</param>
    /// <returns>Erfolg mit Wert oder Fehlschlag.</returns>
    public static Result<TValue> ToResult<TValue>(this TValue? value, IError error)
        where TValue : class
    {
        ArgumentNullException.ThrowIfNull(error);
        return value is null ? Result.Fail<TValue>(error) : Result.Ok(value);
    }

    /// <summary>
    /// Überführt einen möglicherweise fehlenden Wert in ein Ergebnis mit
    /// <see cref="NotFoundError"/>.
    /// </summary>
    /// <typeparam name="TValue">Typ des Werts.</typeparam>
    /// <param name="value">Der Wert oder <c>null</c>.</param>
    /// <param name="entityType">Name des Entitätstyps für die Fehlermeldung.</param>
    /// <param name="id">Der gesuchte Identifikator.</param>
    /// <returns>Erfolg mit Wert oder <see cref="NotFoundError"/>.</returns>
    public static Result<TValue> ToResult<TValue>(this TValue? value, string entityType, object id)
        where TValue : class =>
        value.ToResult(new NotFoundError(entityType, id));

    /// <summary>Prüft eine zusätzliche Bedingung auf einem Erfolgsergebnis.</summary>
    /// <typeparam name="TValue">Typ des Werts.</typeparam>
    /// <param name="result">Das Ausgangsergebnis.</param>
    /// <param name="predicate">Die zu erfüllende Bedingung.</param>
    /// <param name="error">Der Fehler bei Verletzung der Bedingung.</param>
    /// <returns>Das unveränderte Ergebnis oder ein Fehlschlag.</returns>
    public static Result<TValue> Ensure<TValue>(
        this Result<TValue> result,
        Func<TValue, bool> predicate,
        IError error)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(error);

        if (result.IsFailed)
        {
            return result;
        }

        return predicate(result.Value) ? result : Result.Fail<TValue>(error);
    }

    /// <summary>Prüft eine zusätzliche Bedingung auf einem Erfolgsergebnis.</summary>
    /// <param name="result">Das Ausgangsergebnis.</param>
    /// <param name="predicate">Die zu erfüllende Bedingung.</param>
    /// <param name="error">Der Fehler bei Verletzung der Bedingung.</param>
    /// <returns>Das unveränderte Ergebnis oder ein Fehlschlag.</returns>
    public static Result Ensure(this Result result, Func<bool> predicate, IError error)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(error);

        if (result.IsFailed)
        {
            return result;
        }

        return predicate() ? result : Result.Fail(error);
    }

    /// <summary>Führt eine Seitenwirkung auf dem Erfolgswert aus.</summary>
    /// <typeparam name="TValue">Typ des Werts.</typeparam>
    /// <param name="result">Das Ergebnis.</param>
    /// <param name="action">Die Seitenwirkung.</param>
    /// <returns>Das unveränderte Ergebnis.</returns>
    public static Result<TValue> Tap<TValue>(this Result<TValue> result, Action<TValue> action)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(action);

        if (result.IsSuccess)
        {
            action(result.Value);
        }

        return result;
    }

    /// <summary>Führt eine Seitenwirkung im Fehlerfall aus.</summary>
    /// <typeparam name="TValue">Typ des Werts.</typeparam>
    /// <param name="result">Das Ergebnis.</param>
    /// <param name="action">Die Seitenwirkung mit den Fehlern.</param>
    /// <returns>Das unveränderte Ergebnis.</returns>
    public static Result<TValue> TapError<TValue>(
        this Result<TValue> result,
        Action<IReadOnlyList<IError>> action)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(action);

        if (result.IsFailed)
        {
            action(result.Errors);
        }

        return result;
    }

    /// <summary>Projiziert den Erfolgswert auf einen anderen Typ.</summary>
    /// <typeparam name="TIn">Ausgangstyp.</typeparam>
    /// <typeparam name="TOut">Zieltyp.</typeparam>
    /// <param name="result">Das Ergebnis.</param>
    /// <param name="mapper">Die Projektionsfunktion.</param>
    /// <returns>Das projizierte Ergebnis.</returns>
    public static Result<TOut> Map<TIn, TOut>(this Result<TIn> result, Func<TIn, TOut> mapper)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(mapper);

        return result.IsFailed
            ? Result.Fail<TOut>(result.Errors)
            : Result.Ok(mapper(result.Value));
    }

    /// <summary>Verkettet zwei ergebnisliefernde Operationen.</summary>
    /// <typeparam name="TIn">Ausgangstyp.</typeparam>
    /// <typeparam name="TOut">Zieltyp.</typeparam>
    /// <param name="result">Das Ergebnis.</param>
    /// <param name="binder">Die Folgeoperation.</param>
    /// <returns>Das Ergebnis der Folgeoperation oder der bestehende Fehlschlag.</returns>
    public static Result<TOut> Bind<TIn, TOut>(this Result<TIn> result, Func<TIn, Result<TOut>> binder)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(binder);

        return result.IsFailed ? Result.Fail<TOut>(result.Errors) : binder(result.Value);
    }

    /// <summary>Verkettet zwei ergebnisliefernde asynchrone Operationen.</summary>
    /// <typeparam name="TIn">Ausgangstyp.</typeparam>
    /// <typeparam name="TOut">Zieltyp.</typeparam>
    /// <param name="result">Das Ergebnis.</param>
    /// <param name="binder">Die asynchrone Folgeoperation.</param>
    /// <returns>Das Ergebnis der Folgeoperation oder der bestehende Fehlschlag.</returns>
    public static async Task<Result<TOut>> BindAsync<TIn, TOut>(
        this Result<TIn> result,
        Func<TIn, Task<Result<TOut>>> binder)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(binder);

        return result.IsFailed
            ? Result.Fail<TOut>(result.Errors)
            : await binder(result.Value).ConfigureAwait(false);
    }

    /// <summary>Bildet beide Ergebniszweige auf einen gemeinsamen Typ ab.</summary>
    /// <typeparam name="TValue">Typ des Erfolgswerts.</typeparam>
    /// <typeparam name="TOut">Zieltyp.</typeparam>
    /// <param name="result">Das Ergebnis.</param>
    /// <param name="onSuccess">Abbildung des Erfolgsfalls.</param>
    /// <param name="onFailure">Abbildung des Fehlerfalls.</param>
    /// <returns>Der abgebildete Wert.</returns>
    public static TOut Match<TValue, TOut>(
        this Result<TValue> result,
        Func<TValue, TOut> onSuccess,
        Func<IReadOnlyList<IError>, TOut> onFailure)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return result.IsSuccess ? onSuccess(result.Value) : onFailure(result.Errors);
    }

    /// <summary>Bildet beide Ergebniszweige eines wertlosen Ergebnisses ab.</summary>
    /// <typeparam name="TOut">Zieltyp.</typeparam>
    /// <param name="result">Das Ergebnis.</param>
    /// <param name="onSuccess">Abbildung des Erfolgsfalls.</param>
    /// <param name="onFailure">Abbildung des Fehlerfalls.</param>
    /// <returns>Der abgebildete Wert.</returns>
    public static TOut Match<TOut>(
        this Result result,
        Func<TOut> onSuccess,
        Func<IReadOnlyList<IError>, TOut> onFailure)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return result.IsSuccess ? onSuccess() : onFailure(result.Errors);
    }

    /// <summary>Liefert den ersten Fehlercode eines fehlgeschlagenen Ergebnisses.</summary>
    /// <param name="result">Das Ergebnis.</param>
    /// <returns>Der Fehlercode oder <c>null</c> bei Erfolg.</returns>
    public static string? FirstErrorCode(this IResultBase result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.IsSuccess || result.Errors.Count == 0)
        {
            return null;
        }

        return result.Errors[0] is Errors.Error error ? error.Code : ErrorCodes.Technical.Unexpected;
    }

    /// <summary>Liefert die erste Fehlermeldung eines fehlgeschlagenen Ergebnisses.</summary>
    /// <param name="result">Das Ergebnis.</param>
    /// <returns>Die Fehlermeldung oder <c>null</c> bei Erfolg.</returns>
    public static string? FirstErrorMessage(this IResultBase result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.IsSuccess || result.Errors.Count == 0 ? null : result.Errors[0].Message;
    }
}
