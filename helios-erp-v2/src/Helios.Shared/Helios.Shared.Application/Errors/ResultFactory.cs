using System.Collections.Concurrent;
using System.Reflection;
using FluentResults;

namespace Helios.Shared.Application.Errors;

/// <summary>
/// Erzeugt typisierte Fehlerergebnisse für generische Pipeline-Behaviors.
/// Behaviors kennen nur <c>TResponse</c> und müssen daher zur Laufzeit
/// entscheiden, ob ein <see cref="Result"/> oder ein <c>Result&lt;T&gt;</c>
/// zurückzugeben ist.
/// </summary>
public static class ResultFactory
{
    private static readonly ConcurrentDictionary<Type, MethodInfo> GenericFailMethods = new();

    private static readonly MethodInfo GenericFailDefinition = typeof(Result)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(method =>
            method.Name == nameof(Result.Fail)
            && method.IsGenericMethodDefinition
            && method.GetParameters() is [{ ParameterType: var parameterType }]
            && parameterType == typeof(IEnumerable<IError>));

    /// <summary>
    /// Prüft, ob <typeparamref name="TResponse"/> ein FluentResults-Ergebnis ist
    /// und damit von den Behaviors als Fehler dargestellt werden kann.
    /// </summary>
    /// <typeparam name="TResponse">Der Antworttyp des Requests.</typeparam>
    /// <returns><c>true</c>, wenn ein Fehlerergebnis erzeugt werden kann.</returns>
    public static bool IsResultType<TResponse>() => IsResultType(typeof(TResponse));

    /// <summary>Prüft, ob ein Typ ein FluentResults-Ergebnis ist.</summary>
    /// <param name="responseType">Der zu prüfende Typ.</param>
    /// <returns><c>true</c>, wenn es sich um <see cref="Result"/> oder <c>Result&lt;T&gt;</c> handelt.</returns>
    public static bool IsResultType(Type responseType)
    {
        ArgumentNullException.ThrowIfNull(responseType);

        return responseType == typeof(Result)
            || (responseType.IsGenericType && responseType.GetGenericTypeDefinition() == typeof(Result<>));
    }

    /// <summary>
    /// Erzeugt ein fehlgeschlagenes Ergebnis des passenden Antworttyps.
    /// </summary>
    /// <typeparam name="TResponse">Der Antworttyp (<see cref="Result"/> oder <c>Result&lt;T&gt;</c>).</typeparam>
    /// <param name="errors">Die Fehler.</param>
    /// <returns>Das fehlgeschlagene Ergebnis.</returns>
    /// <exception cref="InvalidOperationException">
    /// Wenn <typeparamref name="TResponse"/> kein FluentResults-Ergebnis ist.
    /// </exception>
    public static TResponse CreateFailedResult<TResponse>(IEnumerable<IError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        var errorList = errors as IReadOnlyList<IError> ?? [.. errors];
        var responseType = typeof(TResponse);

        if (responseType == typeof(Result))
        {
            return (TResponse)(object)Result.Fail(errorList);
        }

        if (responseType.IsGenericType && responseType.GetGenericTypeDefinition() == typeof(Result<>))
        {
            var valueType = responseType.GetGenericArguments()[0];
            var failMethod = GenericFailMethods.GetOrAdd(
                valueType,
                static type => GenericFailDefinition.MakeGenericMethod(type));

            return (TResponse)failMethod.Invoke(null, [errorList])!;
        }

        throw new InvalidOperationException(
            $"Der Antworttyp '{responseType.Name}' wird nicht unterstützt. Erwartet wird 'Result' oder 'Result<T>'.");
    }

    /// <summary>Erzeugt ein fehlgeschlagenes Ergebnis mit einem einzelnen Fehler.</summary>
    /// <typeparam name="TResponse">Der Antworttyp.</typeparam>
    /// <param name="error">Der Fehler.</param>
    /// <returns>Das fehlgeschlagene Ergebnis.</returns>
    public static TResponse CreateFailedResult<TResponse>(IError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return CreateFailedResult<TResponse>([error]);
    }
}
