using System.Text;
using System.Text.RegularExpressions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Telefonnummer in E.164-Normalform (<c>+41441234567</c>). Nationale Notationen
/// mit führender Null werden – sofern kein Ländercode angegeben ist – als
/// schweizerische Nummern interpretiert.
/// </summary>
public sealed partial record PhoneNumber
{
    /// <summary>Ländervorwahl der Schweiz.</summary>
    public const string SwissCallingCode = "+41";

    private PhoneNumber(string value)
    {
        Value = value;
    }

    /// <summary>Die Nummer in E.164-Normalform.</summary>
    public string Value { get; }

    /// <summary>Alias für <see cref="Value"/>.</summary>
    public string E164 => Value;

    /// <summary>Gibt an, ob es sich um eine schweizerische Nummer handelt.</summary>
    public bool IsSwiss => Value.StartsWith(SwissCallingCode, StringComparison.Ordinal);

    /// <summary>
    /// Lesbare Darstellung. Schweizer Nummern werden gruppiert
    /// (z. B. <c>+41 44 123 45 67</c>), andere bleiben in E.164-Form.
    /// </summary>
    public string Formatted => FormatValue();

    /// <summary>Erzeugt eine normalisierte Telefonnummer.</summary>
    /// <param name="value">Die Eingabe in beliebiger Notation.</param>
    /// <returns>Die Telefonnummer.</returns>
    /// <exception cref="InvalidValueObjectException">Bei ungültiger Nummer.</exception>
    public static PhoneNumber Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidValueObjectException(nameof(PhoneNumber), "Telefonnummer darf nicht leer sein.");
        }

        var normalized = Normalize(value);

        if (!E164Pattern().IsMatch(normalized))
        {
            throw new InvalidValueObjectException(
                nameof(PhoneNumber),
                $"'{value}' ist keine gültige Telefonnummer (erwartet wird eine E.164-kompatible Nummer).");
        }

        return new PhoneNumber(normalized);
    }

    /// <summary>Versucht, eine Telefonnummer zu erzeugen.</summary>
    /// <param name="value">Die Eingabe.</param>
    /// <param name="result">Das Ergebnis oder <c>null</c>.</param>
    /// <returns><c>true</c> bei gültiger Nummer.</returns>
    public static bool TryCreate(string? value, out PhoneNumber? result)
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

    /// <summary>Prüft, ob eine Eingabe zu einer gültigen Telefonnummer normalisiert werden kann.</summary>
    /// <param name="value">Die Eingabe.</param>
    /// <returns><c>true</c>, wenn die Nummer gültig ist.</returns>
    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && E164Pattern().IsMatch(Normalize(value));

    /// <inheritdoc />
    public override string ToString() => Value;

    private static string Normalize(string value)
    {
        var builder = new StringBuilder(value.Length);
        var hasPlus = false;

        foreach (var character in value)
        {
            if (char.IsAsciiDigit(character))
            {
                builder.Append(character);
            }
            else if (character == '+' && builder.Length == 0 && !hasPlus)
            {
                hasPlus = true;
            }
        }

        var digits = builder.ToString();

        if (digits.Length == 0)
        {
            return string.Empty;
        }

        if (hasPlus)
        {
            return "+" + digits;
        }

        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            return "+" + digits[2..];
        }

        if (digits.StartsWith('0'))
        {
            return SwissCallingCode + digits[1..];
        }

        return "+" + digits;
    }

    private string FormatValue()
    {
        if (!IsSwiss)
        {
            return Value;
        }

        var national = Value[SwissCallingCode.Length..];

        if (national.Length != 9)
        {
            return Value;
        }

        return $"{SwissCallingCode} {national[..2]} {national[2..5]} {national[5..7]} {national[7..]}";
    }

    [GeneratedRegex(@"^\+[1-9]\d{6,14}$", RegexOptions.CultureInvariant)]
    private static partial Regex E164Pattern();
}
