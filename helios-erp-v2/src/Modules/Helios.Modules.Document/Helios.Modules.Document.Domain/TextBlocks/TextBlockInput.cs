using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Document.Domain.TextBlocks;

/// <summary>Prüfung und Bereinigung der Eingaben der Textblockverwaltung.</summary>
internal static class TextBlockInput
{
    private static readonly (string Suffix, Func<TextBlockTranslations, string> Read)[] Languages =
    [
        (string.Empty, value => value.De),
        (" (Französisch)", value => value.Fr),
        (" (Italienisch)", value => value.It),
        (" (Englisch)", value => value.En),
    ];

    public static int SortOrder(int sortOrder)
    {
        if (sortOrder is < 0 or > TextBlockGroup.SortOrderMax)
        {
            throw new BusinessRuleViolationException(
                TextBlockGroup.SortOrderInvalidRule,
                $"Die Sortierung muss zwischen 0 und {TextBlockGroup.SortOrderMax} liegen.");
        }

        return sortOrder;
    }

    /// <summary>
    /// Einzeilige Bezeichnung je Sprache: Leerraum am Rand entfällt, Deutsch ist Pflicht, jede
    /// Sprache hält die Höchstlänge ein.
    /// </summary>
    public static TextBlockTranslations Names(
        TextBlockTranslations value,
        int maxLength,
        string requiredRule,
        string tooLongRule,
        string what)
    {
        var cleaned = new TextBlockTranslations(value.De.Trim(), value.Fr.Trim(), value.It.Trim(), value.En.Trim());
        if (cleaned.De.Length == 0)
        {
            throw new BusinessRuleViolationException(requiredRule, $"{what} ist auf Deutsch erforderlich.");
        }

        foreach (var (suffix, read) in Languages)
        {
            if (read(cleaned).Length > maxLength)
            {
                throw new BusinessRuleViolationException(
                    tooLongRule,
                    $"{what}{suffix} darf höchstens {maxLength} Zeichen lang sein.");
            }
        }

        return cleaned;
    }

    /// <summary>
    /// Formatierter Text je Sprache: Jede Sprache wird geprüft und in die gespeicherte Form
    /// gebracht (<see cref="RichBody"/>) und hält die Höchstlänge ein. Die Höchstlänge gilt für
    /// die gespeicherte Zeichenkette, also einschliesslich der Formatierung. Ein leerer Text ist
    /// zulässig.
    /// </summary>
    public static TextBlockTranslations RichBodies(TextBlockTranslations value, int maxLength, string tooLongRule, string what)
    {
        var cleaned = new TextBlockTranslations(RichBody(value.De), RichBody(value.Fr), RichBody(value.It), RichBody(value.En));

        foreach (var (suffix, read) in Languages)
        {
            if (read(cleaned).Length > maxLength)
            {
                throw new BusinessRuleViolationException(
                    tooLongRule,
                    $"{what}{suffix} ist zu lang: Mit der Formatierung sind höchstens {maxLength} Zeichen möglich.");
            }
        }

        return cleaned;
    }

    /// <summary>
    /// Ein formatierter Text in der gespeicherten Form: geprüft und normalisiert
    /// (<see cref="RichText.Sanitize"/>). Fremdes HTML wird dabei auf den erlaubten Vorrat
    /// zurückgeführt, reiner Text wird zu einem Absatz. Ein Text ohne sichtbares Zeichen
    /// (<see cref="RichText.IsEmpty"/>) ist die leere Zeichenkette.
    /// </summary>
    public static string RichBody(string? value)
    {
        var checkedText = RichText.Sanitize(value);
        return RichText.IsEmpty(checkedText) ? string.Empty : checkedText;
    }
}
