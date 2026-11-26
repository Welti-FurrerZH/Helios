using System.Text.RegularExpressions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Validierte E-Mail-Adresse. Der Wert wird zur Vermeidung von Duplikaten
/// normalisiert (getrimmt, Domain-Teil in Kleinschreibung).
/// </summary>
public sealed partial record EmailAddress
{
    /// <summary>Maximale Länge gemäss RFC 5321.</summary>
    public const int MaxLength = 254;

    private EmailAddress(string value)
    {
        Value = value;
    }

    /// <summary>Die normalisierte E-Mail-Adresse.</summary>
    public string Value { get; }

    /// <summary>Alias für <see cref="Value"/> – die vollständig normalisierte Form.</summary>
    public string Normalized => Value;

    /// <summary>Der Teil vor dem <c>@</c>.</summary>
    public string LocalPart => Value[..Value.IndexOf('@', StringComparison.Ordinal)];

    /// <summary>Der Teil nach dem <c>@</c>.</summary>
    public string Domain => Value[(Value.IndexOf('@', StringComparison.Ordinal) + 1)..];

    /// <summary>Erzeugt eine validierte E-Mail-Adresse.</summary>
    /// <param name="value">Die Eingabe.</param>
    /// <returns>Die E-Mail-Adresse.</returns>
    /// <exception cref="InvalidValueObjectException">Bei ungültiger Adresse.</exception>
    public static EmailAddress Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidValueObjectException(nameof(EmailAddress), "E-Mail-Adresse darf nicht leer sein.");
        }

        var trimmed = value.Trim();

        if (trimmed.Length > MaxLength)
        {
            throw new InvalidValueObjectException(
                nameof(EmailAddress),
                $"E-Mail-Adresse darf maximal {MaxLength} Zeichen lang sein.");
        }

        if (!EmailPattern().IsMatch(trimmed))
        {
            throw new InvalidValueObjectException(
                nameof(EmailAddress),
                $"'{value}' ist keine gültige E-Mail-Adresse.");
        }

        var atIndex = trimmed.IndexOf('@', StringComparison.Ordinal);
        var normalized = string.Concat(
            trimmed[..atIndex],
            "@",
            trimmed[(atIndex + 1)..].ToLowerInvariant());

        return new EmailAddress(normalized);
    }

    /// <summary>Versucht, eine E-Mail-Adresse zu erzeugen.</summary>
    /// <param name="value">Die Eingabe.</param>
    /// <param name="result">Das Ergebnis oder <c>null</c>.</param>
    /// <returns><c>true</c> bei gültiger Adresse.</returns>
    public static bool TryCreate(string? value, out EmailAddress? result)
    {
        try
        {
            result = Create(value);
            return true;
        }
        catch (InvalidValueObjectException)
        {
            result = null;
            return false;
        }
    }

    /// <summary>Prüft, ob eine Zeichenkette eine gültige E-Mail-Adresse darstellt.</summary>
    /// <param name="value">Die Eingabe.</param>
    /// <returns><c>true</c>, wenn die Adresse gültig ist.</returns>
    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Trim().Length <= MaxLength
        && EmailPattern().IsMatch(value.Trim());

    /// <inheritdoc />
    public override string ToString() => Value;

    [GeneratedRegex(
        @"^[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+(?:\.[A-Za-z0-9!#$%&'*+/=?^_`{|}~-]+)*@(?:[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?\.)+[A-Za-z]{2,63}$",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250)]
    private static partial Regex EmailPattern();
}
