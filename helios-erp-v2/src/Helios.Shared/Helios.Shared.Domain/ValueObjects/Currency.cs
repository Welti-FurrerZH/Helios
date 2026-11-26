using System.Text.RegularExpressions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Währung gemäss ISO 4217. Primärwährung im Helios ERP ist CHF.
/// </summary>
public sealed partial record Currency
{
    private Currency(string code, string name, string symbol)
    {
        Code = code;
        Name = name;
        Symbol = symbol;
    }

    /// <summary>Schweizer Franken.</summary>
    public static Currency CHF { get; } = new("CHF", "Schweizer Franken", "CHF");

    /// <summary>Euro.</summary>
    public static Currency EUR { get; } = new("EUR", "Euro", "€");

    /// <summary>US-Dollar.</summary>
    public static Currency USD { get; } = new("USD", "US-Dollar", "$");

    /// <summary>Britisches Pfund.</summary>
    public static Currency GBP { get; } = new("GBP", "Britisches Pfund", "£");

    /// <summary>Alle im System unterstützten Währungen.</summary>
    public static IReadOnlyList<Currency> All { get; } = [CHF, EUR, USD, GBP];

    /// <summary>Dreistelliger ISO-4217-Code (Grossbuchstaben).</summary>
    public string Code { get; }

    /// <summary>Deutschsprachige Bezeichnung der Währung.</summary>
    public string Name { get; }

    /// <summary>Anzeigesymbol der Währung.</summary>
    public string Symbol { get; }

    /// <summary>
    /// Ermittelt eine unterstützte Währung anhand ihres ISO-4217-Codes.
    /// Gross-/Kleinschreibung und umgebende Leerzeichen werden toleriert.
    /// </summary>
    /// <param name="code">Der ISO-4217-Code, z. B. <c>"CHF"</c>.</param>
    /// <returns>Die zugehörige Währung.</returns>
    /// <exception cref="InvalidValueObjectException">
    /// Wenn der Code formal ungültig oder die Währung nicht unterstützt ist.
    /// </exception>
    public static Currency FromCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new InvalidValueObjectException(nameof(Currency), "Währungscode darf nicht leer sein.");
        }

        var normalized = code.Trim().ToUpperInvariant();

        if (!IsoCodePattern().IsMatch(normalized))
        {
            throw new InvalidValueObjectException(
                nameof(Currency),
                $"'{code}' ist kein gültiger ISO-4217-Code (erwartet: 3 Grossbuchstaben).");
        }

        var match = All.FirstOrDefault(currency => currency.Code == normalized);

        if (match is null)
        {
            throw new InvalidValueObjectException(
                nameof(Currency),
                $"Währung '{normalized}' wird nicht unterstützt.");
        }

        return match;
    }

    /// <summary>Versucht, eine unterstützte Währung zu ermitteln.</summary>
    /// <param name="code">Der ISO-4217-Code.</param>
    /// <param name="currency">Die gefundene Währung oder <c>null</c>.</param>
    /// <returns><c>true</c>, wenn die Währung unterstützt wird.</returns>
    public static bool TryFromCode(string? code, out Currency? currency)
    {
        currency = null;

        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        currency = All.FirstOrDefault(item => item.Code == code.Trim().ToUpperInvariant());
        return currency is not null;
    }

    /// <inheritdoc />
    public override string ToString() => Code;

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex IsoCodePattern();
}
