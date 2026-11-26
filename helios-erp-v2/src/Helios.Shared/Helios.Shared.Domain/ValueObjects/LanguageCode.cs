using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Systemsprache gemäss ISO 639-1. Helios unterstützt genau vier Sprachen
/// (DE/FR/IT/EN) und nutzt diesen Typ als Schlüssel der dreistufigen
/// Mehrsprachigkeit (UI-Texte, Stammdaten-Übersetzungen, Dokumentvorlagen).
/// </summary>
public readonly record struct LanguageCode
{
    private readonly string? _value;

    /// <summary>Erzeugt eine Systemsprache.</summary>
    /// <param name="value">Zweibuchstabiger Sprachcode (z. B. <c>"de"</c>).</param>
    /// <exception cref="InvalidValueObjectException">Wenn die Sprache nicht unterstützt wird.</exception>
    public LanguageCode(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidValueObjectException(nameof(LanguageCode), "Sprachcode darf nicht leer sein.");
        }

        var normalized = value.Trim().ToLowerInvariant();

        if (normalized is not ("de" or "fr" or "it" or "en"))
        {
            throw new InvalidValueObjectException(
                nameof(LanguageCode),
                $"Sprache '{value}' wird nicht unterstützt (erlaubt: de, fr, it, en).");
        }

        _value = normalized;
    }

    /// <summary>Deutsch.</summary>
    public static LanguageCode De { get; } = new("de");

    /// <summary>Französisch.</summary>
    public static LanguageCode Fr { get; } = new("fr");

    /// <summary>Italienisch.</summary>
    public static LanguageCode It { get; } = new("it");

    /// <summary>Englisch.</summary>
    public static LanguageCode En { get; } = new("en");

    /// <summary>Alle unterstützten Systemsprachen.</summary>
    public static IReadOnlyList<LanguageCode> All { get; } = [De, Fr, It, En];

    /// <summary>Fallback-Sprache des Systems (Deutsch).</summary>
    public static LanguageCode Default => De;

    /// <summary>Der normalisierte Sprachcode; bei Default-Werten wird Deutsch geliefert.</summary>
    public string Value => _value ?? "de";

    /// <summary>Kultur-Kennung für .NET, z. B. <c>de-CH</c>.</summary>
    public string CultureName => Value switch
    {
        "fr" => "fr-CH",
        "it" => "it-CH",
        "en" => "en-GB",
        _ => "de-CH",
    };

    /// <summary>Parst eine Systemsprache.</summary>
    /// <param name="value">Der Sprachcode.</param>
    /// <returns>Die Systemsprache.</returns>
    public static LanguageCode Parse(string value) => new(value);

    /// <summary>Versucht, eine Systemsprache zu parsen.</summary>
    /// <param name="value">Der Sprachcode.</param>
    /// <param name="result">Das Ergebnis oder <see cref="Default"/>.</param>
    /// <returns><c>true</c> bei Erfolg.</returns>
    public static bool TryParse(string? value, out LanguageCode result)
    {
        if (IsSupported(value))
        {
            result = new LanguageCode(value!);
            return true;
        }

        result = Default;
        return false;
    }

    /// <summary>Prüft, ob ein Sprachcode unterstützt wird.</summary>
    /// <param name="value">Der Sprachcode.</param>
    /// <returns><c>true</c>, wenn die Sprache unterstützt wird.</returns>
    public static bool IsSupported(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return value.Trim().ToLowerInvariant() is "de" or "fr" or "it" or "en";
    }

    /// <inheritdoc />
    public override string ToString() => Value;
}
