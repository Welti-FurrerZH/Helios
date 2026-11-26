using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Domain.TextDocuments;

/// <summary>Prüfung und Bereinigung der Eingaben der Dokumentenverwaltung.</summary>
internal static class TextDocumentInput
{
    /// <summary>Zeichen, die Windows in einem Datei- oder Ordnernamen nicht zulässt.</summary>
    private static readonly char[] ForbiddenNameCharacters = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    private static readonly char[] Separators = ['\\', '/'];

    public static int SortOrder(int sortOrder)
    {
        if (sortOrder is < 0 or > TextDocumentGroup.SortOrderMax)
        {
            throw new BusinessRuleViolationException(
                TextDocumentGroup.SortOrderInvalidRule,
                $"Die Sortierung muss zwischen 0 und {TextDocumentGroup.SortOrderMax} liegen.");
        }

        return sortOrder;
    }

    /// <summary>Einzeilige Pflichtangabe: Leerraum am Rand entfällt, die Höchstlänge gilt.</summary>
    public static string Required(string? value, int maxLength, string requiredRule, string tooLongRule, string what)
    {
        var cleaned = (value ?? string.Empty).Trim();
        if (cleaned.Length == 0)
        {
            throw new BusinessRuleViolationException(requiredRule, $"{what} ist erforderlich.");
        }

        EnsureSingleLine(cleaned, tooLongRule, maxLength, what);
        return cleaned;
    }

    /// <summary>Einzeilige freiwillige Angabe: Leerraum am Rand entfällt, die Höchstlänge gilt.</summary>
    public static string Optional(string? value, int maxLength, string tooLongRule, string what)
    {
        var cleaned = (value ?? string.Empty).Trim();
        EnsureSingleLine(cleaned, tooLongRule, maxLength, what);
        return cleaned;
    }

    /// <summary>Sprache der Vorlage: leer (alle Sprachen) oder eine der vier Systemsprachen, klein geschrieben.</summary>
    public static string? Language(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!LanguageCode.TryParse(value, out var language))
        {
            throw new BusinessRuleViolationException(
                TextDocumentGroup.LanguageInvalidRule,
                "Die Sprache wird nicht unterstützt (erlaubt: de, fr, it, en oder leer für alle Sprachen).");
        }

        return language.Value;
    }

    /// <summary>
    /// Dateiname ohne Verzeichnis. Er wird später an den Vorlagenpfad des Bereichs gehängt und
    /// darf deshalb weder Trennzeichen noch andere in Dateinamen unzulässige Zeichen enthalten.
    /// </summary>
    public static string FileName(string? value)
    {
        var cleaned = Required(
            value,
            TextDocument.FileNameMaxLength,
            TextDocumentGroup.FileNameRequiredRule,
            TextDocumentGroup.FileNameTooLongRule,
            "Der Dateiname");

        if (cleaned.IndexOfAny(ForbiddenNameCharacters) >= 0 || IsDots(cleaned))
        {
            throw new BusinessRuleViolationException(
                TextDocumentGroup.FileNameInvalidRule,
                "Der Dateiname darf kein Verzeichnis und keines der Zeichen \\ / : * ? \" < > | enthalten.");
        }

        return cleaned;
    }

    /// <summary>
    /// Unterordner unter dem Vorlagenpfad des Bereichs, z. B. <c>Zürich\Offerten</c>. Beide
    /// Trennzeichen sind erlaubt und werden zu <c>\</c>; Trennzeichen am Rand entfallen. Ein
    /// Laufwerk, ein Schritt nach oben (<c>..</c>) und in Ordnernamen unzulässige Zeichen
    /// werden abgelehnt: Der Teilpfad führt nie aus dem Vorlagenpfad hinaus.
    /// </summary>
    public static string PathPart(string? value)
    {
        var raw = (value ?? string.Empty).Trim();
        if (raw.Length > TextDocument.PathPartMaxLength)
        {
            throw new BusinessRuleViolationException(
                TextDocumentGroup.PathPartTooLongRule,
                $"Der Teilpfad darf höchstens {TextDocument.PathPartMaxLength} Zeichen lang sein.");
        }

        var segments = raw.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var segment in segments)
        {
            if (IsDots(segment) || segment.IndexOfAny(ForbiddenNameCharacters) >= 0 || segment.Any(char.IsControl))
            {
                throw new BusinessRuleViolationException(
                    TextDocumentGroup.PathPartInvalidRule,
                    "Der Teilpfad ist ein Unterordner des Vorlagenpfads: ohne Laufwerk, ohne «..» und ohne die Zeichen : * ? \" < > |.");
            }
        }

        return string.Join('\\', segments);
    }

    /// <summary>Besteht nur aus Punkten (<c>.</c>, <c>..</c>): kein Name, sondern ein Schritt im Pfad.</summary>
    private static bool IsDots(string value) => value.All(character => character == '.');

    private static void EnsureSingleLine(string cleaned, string tooLongRule, int maxLength, string what)
    {
        if (cleaned.Length > maxLength)
        {
            throw new BusinessRuleViolationException(tooLongRule, $"{what} darf höchstens {maxLength} Zeichen lang sein.");
        }

        if (cleaned.Any(char.IsControl))
        {
            throw new BusinessRuleViolationException(
                TextDocumentGroup.ControlCharacterRule,
                $"{what} darf keine Zeilenumbrüche oder Steuerzeichen enthalten.");
        }
    }
}
