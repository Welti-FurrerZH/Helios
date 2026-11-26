using System.Text.RegularExpressions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Ländercode gemäss ISO 3166-1 Alpha-2 (zwei Grossbuchstaben).
/// </summary>
public readonly partial record struct CountryCode
{
    private readonly string? _value;

    /// <summary>Erzeugt einen Ländercode.</summary>
    /// <param name="value">Zwei Buchstaben, Gross-/Kleinschreibung wird normalisiert.</param>
    /// <exception cref="InvalidValueObjectException">Bei ungültigem Format.</exception>
    public CountryCode(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidValueObjectException(nameof(CountryCode), "Ländercode darf nicht leer sein.");
        }

        var normalized = value.Trim().ToUpperInvariant();

        if (!CodePattern().IsMatch(normalized))
        {
            throw new InvalidValueObjectException(
                nameof(CountryCode),
                $"'{value}' ist kein gültiger ISO-3166-1-Alpha-2-Code (erwartet: 2 Grossbuchstaben).");
        }

        _value = normalized;
    }

    /// <summary>Schweiz.</summary>
    public static CountryCode CH { get; } = new("CH");

    /// <summary>Deutschland.</summary>
    public static CountryCode DE { get; } = new("DE");

    /// <summary>Österreich.</summary>
    public static CountryCode AT { get; } = new("AT");

    /// <summary>Frankreich.</summary>
    public static CountryCode FR { get; } = new("FR");

    /// <summary>Italien.</summary>
    public static CountryCode IT { get; } = new("IT");

    /// <summary>Liechtenstein.</summary>
    public static CountryCode LI { get; } = new("LI");

    /// <summary>Der normalisierte Ländercode; leer bei einem Default-Wert.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Gibt an, ob der Ländercode nicht gesetzt ist.</summary>
    public bool IsEmpty => string.IsNullOrEmpty(_value);

    /// <summary>Gibt an, ob es sich um die Schweiz handelt.</summary>
    public bool IsSwitzerland => Value == "CH";

    /// <summary>Parst einen Ländercode.</summary>
    /// <param name="value">Die Zeichenkette.</param>
    /// <returns>Der Ländercode.</returns>
    public static CountryCode Parse(string value) => new(value);

    /// <summary>Versucht, einen Ländercode zu parsen.</summary>
    /// <param name="value">Die Zeichenkette.</param>
    /// <param name="result">Das Ergebnis oder der Default-Wert.</param>
    /// <returns><c>true</c> bei Erfolg.</returns>
    public static bool TryParse(string? value, out CountryCode result)
    {
        if (!string.IsNullOrWhiteSpace(value) && CodePattern().IsMatch(value.Trim().ToUpperInvariant()))
        {
            result = new CountryCode(value);
            return true;
        }

        result = default;
        return false;
    }

    /// <inheritdoc />
    public override string ToString() => Value;

    [GeneratedRegex("^[A-Z]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
