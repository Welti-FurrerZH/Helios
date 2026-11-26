using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.Guards;

/// <summary>
/// Guard Clauses für Invarianten-Prüfungen in Konstruktoren von Entitäten und
/// Value Objects. Alle Methoden geben den geprüften Wert zurück, sodass sie
/// direkt in Zuweisungen verwendet werden können.
/// </summary>
public static class Guard
{
    /// <summary>Stellt sicher, dass eine Referenz nicht <c>null</c> ist.</summary>
    /// <typeparam name="T">Referenztyp des Werts.</typeparam>
    /// <param name="value">Der zu prüfende Wert.</param>
    /// <param name="parameterName">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <returns>Der nicht-<c>null</c>-Wert.</returns>
    /// <exception cref="ArgumentNullException">Wenn <paramref name="value"/> <c>null</c> ist.</exception>
    public static T AgainstNull<T>(
        [NotNull] T? value,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
        where T : class
    {
        if (value is null)
        {
            throw new ArgumentNullException(parameterName, $"'{parameterName}' darf nicht null sein.");
        }

        return value;
    }

    /// <summary>Stellt sicher, dass ein Nullable-Wertetyp einen Wert besitzt.</summary>
    /// <typeparam name="T">Wertetyp.</typeparam>
    /// <param name="value">Der zu prüfende Wert.</param>
    /// <param name="parameterName">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <returns>Der enthaltene Wert.</returns>
    /// <exception cref="ArgumentNullException">Wenn kein Wert vorhanden ist.</exception>
    public static T AgainstNullValue<T>(
        [NotNull] T? value,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
        where T : struct
    {
        if (!value.HasValue)
        {
            throw new ArgumentNullException(parameterName, $"'{parameterName}' darf nicht null sein.");
        }

        return value.Value;
    }

    /// <summary>Stellt sicher, dass eine Zeichenkette Inhalt besitzt.</summary>
    /// <param name="value">Die zu prüfende Zeichenkette.</param>
    /// <param name="parameterName">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <returns>Die geprüfte Zeichenkette.</returns>
    /// <exception cref="ArgumentException">Wenn die Zeichenkette leer oder nur Whitespace ist.</exception>
    public static string AgainstNullOrWhiteSpace(
        [NotNull] string? value,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"'{parameterName}' darf nicht leer sein.", parameterName);
        }

        return value;
    }

    /// <summary>Stellt sicher, dass ein Zahlenwert nicht negativ ist.</summary>
    /// <typeparam name="TNumber">Numerischer Typ.</typeparam>
    /// <param name="value">Der zu prüfende Wert.</param>
    /// <param name="parameterName">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <returns>Der geprüfte Wert.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Wenn der Wert kleiner als null ist.</exception>
    public static TNumber AgainstNegative<TNumber>(
        TNumber value,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
        where TNumber : struct, INumber<TNumber>
    {
        if (value < TNumber.Zero)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                value,
                $"'{parameterName}' darf nicht negativ sein.");
        }

        return value;
    }

    /// <summary>Stellt sicher, dass ein Zahlenwert grösser als null ist.</summary>
    /// <typeparam name="TNumber">Numerischer Typ.</typeparam>
    /// <param name="value">Der zu prüfende Wert.</param>
    /// <param name="parameterName">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <returns>Der geprüfte Wert.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Wenn der Wert kleiner oder gleich null ist.</exception>
    public static TNumber AgainstNegativeOrZero<TNumber>(
        TNumber value,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
        where TNumber : struct, INumber<TNumber>
    {
        if (value <= TNumber.Zero)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                value,
                $"'{parameterName}' muss grösser als null sein.");
        }

        return value;
    }

    /// <summary>Stellt sicher, dass ein Wert innerhalb eines geschlossenen Intervalls liegt.</summary>
    /// <typeparam name="TValue">Vergleichbarer Typ.</typeparam>
    /// <param name="value">Der zu prüfende Wert.</param>
    /// <param name="min">Untere Grenze (inklusiv).</param>
    /// <param name="max">Obere Grenze (inklusiv).</param>
    /// <param name="parameterName">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <returns>Der geprüfte Wert.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Wenn der Wert aussserhalb des Intervalls liegt.</exception>
    public static TValue AgainstOutOfRange<TValue>(
        TValue value,
        TValue min,
        TValue max,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
        where TValue : IComparable<TValue>
    {
        if (value.CompareTo(min) < 0 || value.CompareTo(max) > 0)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                value,
                $"'{parameterName}' muss zwischen {min} und {max} liegen.");
        }

        return value;
    }

    /// <summary>Stellt sicher, dass die Länge einer Zeichenkette im erlaubten Bereich liegt.</summary>
    /// <param name="value">Die zu prüfende Zeichenkette.</param>
    /// <param name="minLength">Minimale Länge (inklusiv).</param>
    /// <param name="maxLength">Maximale Länge (inklusiv).</param>
    /// <param name="parameterName">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <returns>Die geprüfte Zeichenkette.</returns>
    /// <exception cref="InvalidValueObjectException">Wenn die Länge ausserhalb des Bereichs liegt.</exception>
    public static string AgainstInvalidLength(
        [NotNull] string? value,
        int minLength,
        int maxLength,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
    {
        var name = parameterName ?? "value";

        if (value is null)
        {
            throw new InvalidValueObjectException(name, "darf nicht null sein.");
        }

        if (value.Length < minLength || value.Length > maxLength)
        {
            throw new InvalidValueObjectException(
                name,
                $"Länge muss zwischen {minLength} und {maxLength} Zeichen liegen (war {value.Length}).");
        }

        return value;
    }

    /// <summary>Stellt sicher, dass eine Zeichenkette einem regulären Ausdruck entspricht.</summary>
    /// <param name="value">Die zu prüfende Zeichenkette.</param>
    /// <param name="pattern">Der zu erfüllende reguläre Ausdruck.</param>
    /// <param name="parameterName">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <returns>Die geprüfte Zeichenkette.</returns>
    /// <exception cref="InvalidValueObjectException">Wenn das Format nicht passt.</exception>
    public static string AgainstInvalidFormat(
        [NotNull] string? value,
        Regex pattern,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
    {
        ArgumentNullException.ThrowIfNull(pattern);

        var name = parameterName ?? "value";

        if (string.IsNullOrEmpty(value) || !pattern.IsMatch(value))
        {
            throw new InvalidValueObjectException(
                name,
                $"Wert '{value}' entspricht nicht dem erwarteten Format.");
        }

        return value;
    }

    /// <summary>Stellt sicher, dass ein <c>Guid</c> nicht leer ist.</summary>
    /// <param name="value">Der zu prüfende Wert.</param>
    /// <param name="parameterName">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <returns>Der geprüfte Wert.</returns>
    /// <exception cref="ArgumentException">Wenn der Wert <see cref="Guid.Empty"/> ist.</exception>
    public static Guid AgainstEmptyGuid(
        Guid value,
        [CallerArgumentExpression(nameof(value))] string? parameterName = null)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException($"'{parameterName}' darf nicht Guid.Empty sein.", parameterName);
        }

        return value;
    }

    /// <summary>
    /// Wirft eine <see cref="InvalidValueObjectException"/>, wenn die Bedingung erfüllt ist.
    /// </summary>
    /// <param name="condition">Die unerwünschte Bedingung.</param>
    /// <param name="message">Fehlerbeschreibung.</param>
    /// <param name="conditionExpression">Wird automatisch aus dem Aufrufausdruck ermittelt.</param>
    /// <exception cref="InvalidValueObjectException">Wenn <paramref name="condition"/> <c>true</c> ist.</exception>
    public static void Against(
        bool condition,
        string message,
        [CallerArgumentExpression(nameof(condition))] string? conditionExpression = null)
    {
        if (condition)
        {
            throw new InvalidValueObjectException(conditionExpression ?? "condition", message);
        }
    }
}
