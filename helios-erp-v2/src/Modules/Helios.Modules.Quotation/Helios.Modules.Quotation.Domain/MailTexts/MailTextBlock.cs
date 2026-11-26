using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Domain.MailTexts;

/// <summary>Titel und Text eines Textblocks in einer Sprache.</summary>
/// <param name="Language">Sprache der Texte.</param>
/// <param name="Title">
/// Titel als reiner Text, einzeilig (Altsystem: Text 1). Bei der Nachfass-Mail ist er der Anfang
/// des Betreffs.
/// </param>
/// <param name="Body">
/// Text der Mail als formatierter Text nach <c>docs/druck/formatierte-texte.md</c>, mit
/// Platzhaltern der Form <c>[[Name]]</c> (Altsystem: Text 2, RTF).
/// </param>
public readonly record struct MailTextContent(LanguageCode Language, string Title, string Body);

/// <summary>
/// Textblock eines Mailtextes (Altsystem: <c>tblMailTextDetail</c>): Titel und Text der Mail je
/// Sprache.
/// </summary>
/// <remarks>
/// <para>
/// Im Altsystem trägt die Zeile nur Textschlüssel; die Texte liegen je Sprache in
/// <c>tblTextDetail</c>, der Text der Mail als RTF. Beim Versand wandelte das Altsystem das RTF
/// in HTML und ersetzte danach die Platzhalter. Hier ist der Titel reiner Text und der Text der
/// Mail formatierter Text (ein geprüftes HTML-Bruchstück mit Absätzen, fett, kursiv,
/// unterstrichen und Listen): Er läuft beim Setzen durch <see cref="RichText.Sanitize"/>,
/// gespeichert wird nur das Ergebnis. Platzhalter sind gewöhnlicher Text und bleiben beim
/// Speichern unverändert; ersetzt werden sie beim Versand (<see cref="MailTextPlaceholders"/>).
/// </para>
/// <para>
/// Ein entfernter Textblock bleibt als gelöschte Zeile erhalten: Druckvorlagen verweisen auf
/// ihn (Altsystem: <c>tblTemplate.intMailTextDetailID</c>).
/// </para>
/// </remarks>
public sealed class MailTextBlock : Entity<MailTextBlockId>
{
    public const int TitleMaxLength = 200;

    /// <summary>
    /// Obergrenze des Textes je Sprache, in Zeichen der gespeicherten Zeichenkette (also samt den
    /// Elementen der Formatierung).
    /// </summary>
    public const int BodyMaxLength = 20000;

    internal MailTextBlock(MailTextBlockId id, int sortOrder, Values values, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
        Apply(sortOrder, values);
    }

    private MailTextBlock()
    {
    }

    /// <summary>Reihenfolge innerhalb des Mailtextes (Feld «Sortierung»).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Titel auf Deutsch.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Text der Mail auf Deutsch (formatierter Text).</summary>
    public string Body { get; private set; } = string.Empty;

    public string TitleFr { get; private set; } = string.Empty;

    public string BodyFr { get; private set; } = string.Empty;

    public string TitleIt { get; private set; } = string.Empty;

    public string BodyIt { get; private set; } = string.Empty;

    public string TitleEn { get; private set; } = string.Empty;

    public string BodyEn { get; private set; } = string.Empty;

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblMailTextDetail.intMailTextDetailID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// Titel und Text in der gewünschten Sprache. Fehlt dort der Titel oder der Text, gilt für
    /// dieses Feld der deutsche. Ein Text fehlt, wenn er kein sichtbares Zeichen enthält
    /// (<see cref="RichText.IsEmpty"/>).
    /// </summary>
    /// <remarks>
    /// Das Altsystem liest die Texte ohne Rückfall (<c>TD.intLanguageID = @intLanguageID</c>):
    /// Fehlt die Sprache des Empfängers, findet es keinen Mailtext. Wer genau die erfassten
    /// Texte braucht, nimmt <see cref="OwnContentIn"/>.
    /// </remarks>
    public MailTextContent ContentIn(LanguageCode language)
    {
        var own = OwnContentIn(language);
        return new MailTextContent(
            own.Language,
            own.Title.Length > 0 ? own.Title : Title,
            RichText.IsEmpty(own.Body) ? Body : own.Body);
    }

    /// <summary>Die in genau dieser Sprache erfassten Texte, ohne Rückfall auf Deutsch.</summary>
    public MailTextContent OwnContentIn(LanguageCode language) => language.Value switch
    {
        "fr" => new MailTextContent(LanguageCode.Fr, TitleFr, BodyFr),
        "it" => new MailTextContent(LanguageCode.It, TitleIt, BodyIt),
        "en" => new MailTextContent(LanguageCode.En, TitleEn, BodyEn),
        _ => new MailTextContent(LanguageCode.De, Title, Body),
    };

    /// <summary>Die Texte aller vier Systemsprachen in fester Reihenfolge (de, fr, it, en), auch leere.</summary>
    public IReadOnlyList<MailTextContent> GetTexts() => LanguageCode.All.Select(OwnContentIn).ToList();

    internal void Apply(int sortOrder, Values values)
    {
        SortOrder = sortOrder;
        Title = values.German.Title;
        Body = values.German.Body;
        TitleFr = values.French.Title;
        BodyFr = values.French.Body;
        TitleIt = values.Italian.Title;
        BodyIt = values.Italian.Body;
        TitleEn = values.English.Title;
        BodyEn = values.English.Body;
    }

    /// <summary>
    /// Ersetzt nur die Texte der Mail in den genannten Sprachen. Titel, Sortierung und die Texte
    /// der übrigen Sprachen bleiben, wie sie sind.
    /// </summary>
    /// <returns><c>true</c>, wenn sich ein gespeicherter Text geändert hat.</returns>
    internal bool ReplaceBodies(IReadOnlyDictionary<LanguageCode, string> bodies)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Textblock unberührt.
        var german = Body;
        var french = BodyFr;
        var italian = BodyIt;
        var english = BodyEn;
        foreach (var (language, body) in bodies)
        {
            var checkedBody = LimitBody(body, language.Value);
            switch (language.Value)
            {
                case "fr":
                    french = checkedBody;
                    break;
                case "it":
                    italian = checkedBody;
                    break;
                case "en":
                    english = checkedBody;
                    break;
                default:
                    german = checkedBody;
                    break;
            }
        }

        var changed = !string.Equals(german, Body, StringComparison.Ordinal)
            || !string.Equals(french, BodyFr, StringComparison.Ordinal)
            || !string.Equals(italian, BodyIt, StringComparison.Ordinal)
            || !string.Equals(english, BodyEn, StringComparison.Ordinal);

        Body = german;
        BodyFr = french;
        BodyIt = italian;
        BodyEn = english;
        return changed;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    /// <summary>Geprüfte Texte eines Textblocks in gespeicherter Form.</summary>
    internal readonly record struct Values(
        (string Title, string Body) German,
        (string Title, string Body) French,
        (string Title, string Body) Italian,
        (string Title, string Body) English);

    /// <summary>
    /// Prüft Sortierung und Texte eines Textblocks und bringt die Texte in die gespeicherte Form.
    /// Eine Sprache, die nicht mitgegeben wird, hat keinen eigenen Text.
    /// </summary>
    internal static Values Validate(int sortOrder, IEnumerable<MailTextContent>? texts)
    {
        if (sortOrder < 0)
        {
            throw new BusinessRuleViolationException(
                "quotation.mailtext.block_sort_order_negative",
                "Die Sortierung eines Textblocks darf nicht negativ sein.");
        }

        var byLanguage = new Dictionary<string, (string Title, string Body)>(StringComparer.Ordinal);
        foreach (var text in texts ?? [])
        {
            var language = text.Language.Value;
            var title = NormalizeTitle(text.Title);
            if (title.Length > TitleMaxLength)
            {
                throw new BusinessRuleViolationException(
                    "quotation.mailtext.title_too_long",
                    $"Der Titel ({language}) darf höchstens {TitleMaxLength} Zeichen lang sein.");
            }

            var body = LimitBody(text.Body, language);
            if (!byLanguage.TryAdd(language, (title, body)))
            {
                throw new BusinessRuleViolationException(
                    "quotation.mailtext.language_duplicate",
                    $"Für die Sprache «{language}» ist mehr als ein Text angegeben.");
            }
        }

        var none = (Title: string.Empty, Body: string.Empty);
        return new Values(
            byLanguage.GetValueOrDefault(LanguageCode.De.Value, none),
            byLanguage.GetValueOrDefault(LanguageCode.Fr.Value, none),
            byLanguage.GetValueOrDefault(LanguageCode.It.Value, none),
            byLanguage.GetValueOrDefault(LanguageCode.En.Value, none));
    }

    /// <summary>Titel in gespeicherter Form: einzeilig, ohne Leerraum am Rand.</summary>
    public static string NormalizeTitle(string? title) =>
        string.Join(' ', (title ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Text in gespeicherter Form: geprüfter formatierter Text (<see cref="RichText.Sanitize"/>).
    /// Reiner Text wird zu einem Absatz, fremde Elemente und alle Attribute entfallen, ein Text
    /// ohne sichtbares Zeichen wird leer. Platzhalter <c>[[Name]]</c> sind gewöhnlicher Text und
    /// bleiben unverändert.
    /// </summary>
    public static string NormalizeBody(string? body) => RichText.Sanitize(body);

    /// <summary>Prüft den Text der Mail und begrenzt die Länge der gespeicherten Zeichenkette.</summary>
    private static string LimitBody(string? body, string language)
    {
        var normalized = NormalizeBody(body);
        if (normalized.Length > BodyMaxLength)
        {
            throw new BusinessRuleViolationException(
                "quotation.mailtext.body_too_long",
                $"Der Text ({language}) darf samt Formatierung höchstens {BodyMaxLength} Zeichen lang sein.");
        }

        return normalized;
    }
}
