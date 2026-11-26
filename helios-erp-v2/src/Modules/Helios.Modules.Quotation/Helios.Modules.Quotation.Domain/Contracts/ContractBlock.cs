using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Domain.Contracts;

/// <summary>
/// Textblock eines Vertrags (Altsystem: <c>tblContractDetail</c>): ein Titel und ein
/// Vertragstext je Sprache. Eine Vorlage wählt einen Textblock; sein Text wird in der Sprache
/// des Dokuments gedruckt.
/// </summary>
/// <remarks>
/// <para>
/// Im Altsystem trägt die Zeile nur Textschlüssel; Titel (<c>intText1_tx_key</c>) und Text
/// (<c>intText2_tx_key</c>) liegen je Sprache in <c>tblTextDetail</c>. Hier stehen die vier
/// Systemsprachen in eigenen Spalten.
/// </para>
/// <para>
/// Der Titel ist reiner Text. Der Vertragstext ist formatierter Text nach
/// <c>docs/druck/formatierte-texte.md</c>: ein geprüftes HTML-Bruchstück mit Absätzen, fett,
/// kursiv, unterstrichen und Listen. Jeder Text läuft beim Setzen durch
/// <see cref="RichText.Sanitize"/>; gespeichert wird nur das Ergebnis. Das Altsystem speicherte
/// RTF; die Datenübernahme wandelt es mit <see cref="LegacyRtf"/>.
/// </para>
/// <para>
/// Gelöschte Textblöcke bleiben als Historie in der Tabelle (Altsystem: <c>dbStatus = 'D'</c>),
/// werden aber nicht mehr geladen.
/// </para>
/// </remarks>
public sealed class ContractBlock : Entity<ContractBlockId>, IAuditable, IAuditStamp
{
    public const int TitleMaxLength = 255;

    /// <summary>
    /// Obergrenze des Vertragstexts je Sprache, in Zeichen der gespeicherten Zeichenkette (also
    /// samt den Elementen der Formatierung).
    /// </summary>
    public const int TextMaxLength = 100_000;

    internal ContractBlock(ContractBlockId id, int sortOrder, IEnumerable<ContractBlockText>? texts, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
        Change(sortOrder, texts);
    }

    private ContractBlock()
    {
    }

    /// <summary>Reihenfolge innerhalb des Vertrags (Altsystem <c>intSort</c>).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Titel auf Deutsch.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Vertragstext auf Deutsch (formatierter Text).</summary>
    public string Text { get; private set; } = string.Empty;

    public string TitleFr { get; private set; } = string.Empty;

    public string TextFr { get; private set; } = string.Empty;

    public string TitleIt { get; private set; } = string.Empty;

    public string TextIt { get; private set; } = string.Empty;

    public string TitleEn { get; private set; } = string.Empty;

    public string TextEn { get; private set; } = string.Empty;

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblContractDetail.intContractDetailID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>
    /// Titel und Text in der gewünschten Sprache. Fehlt dort der Titel oder der Text, gilt für
    /// dieses Feld der deutsche (Altsystem: <c>udf_SYST_GetOneText</c> fällt auf die Sprache der
    /// Firma zurück, siehe <c>usp_COMM_LL_GetTemplate</c>). Ein Vertragstext fehlt, wenn er kein
    /// sichtbares Zeichen enthält (<see cref="RichText.IsEmpty"/>).
    /// </summary>
    public ContractBlockText TextIn(LanguageCode language)
    {
        var own = OwnTextIn(language);
        return new ContractBlockText(
            own.Language,
            own.Title.Length > 0 ? own.Title : Title,
            RichText.IsEmpty(own.Text) ? Text : own.Text);
    }

    /// <summary>Die in genau dieser Sprache erfassten Texte, ohne Rückfall auf Deutsch.</summary>
    public ContractBlockText OwnTextIn(LanguageCode language) => language.Value switch
    {
        "fr" => new ContractBlockText(LanguageCode.Fr, TitleFr, TextFr),
        "it" => new ContractBlockText(LanguageCode.It, TitleIt, TextIt),
        "en" => new ContractBlockText(LanguageCode.En, TitleEn, TextEn),
        _ => new ContractBlockText(LanguageCode.Default, Title, Text),
    };

    /// <summary>Die Texte aller vier Systemsprachen in der Reihenfolge de, fr, it, en.</summary>
    public IReadOnlyList<ContractBlockText> GetTexts() => LanguageCode.All.Select(OwnTextIn).ToList();

    /// <summary>
    /// Bringt einen Vertragstext in die gespeicherte Form: geprüfter formatierter Text
    /// (<see cref="RichText.Sanitize"/>). Reiner Text wird zu einem Absatz, fremde Elemente und
    /// alle Attribute entfallen, ein Text ohne sichtbares Zeichen wird leer.
    /// </summary>
    public static string NormalizeText(string? text) => RichText.Sanitize(text);

    /// <summary>
    /// Ersetzt Reihenfolge und Texte. Die Texte werden als Ganzes ersetzt: Eine Sprache, die
    /// nicht mitgegeben wird, hat danach keinen eigenen Text mehr.
    /// </summary>
    internal void Change(int sortOrder, IEnumerable<ContractBlockText>? texts)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Textblock unberührt.
        Contract.EnsureSortOrder(sortOrder, "quotation.contract.block_sort_order_out_of_range", "Die Sortierung des Textblocks");

        var byLanguage = new Dictionary<string, (string Title, string Text)>(StringComparer.Ordinal);
        foreach (var entry in texts ?? [])
        {
            var language = entry.Language.Value;
            var checkedTexts = (
                Contract.Limit(entry.Title, TitleMaxLength, "quotation.contract.block_title_too_long", $"Der Titel ({language})"),
                LimitText(entry.Text, language));

            if (!byLanguage.TryAdd(language, checkedTexts))
            {
                throw new BusinessRuleViolationException(
                    "quotation.contract.block_language_duplicate",
                    $"Für die Sprache «{language}» sind die Texte mehr als einmal angegeben.");
            }
        }

        var none = (Title: string.Empty, Text: string.Empty);
        var german = byLanguage.GetValueOrDefault(LanguageCode.De.Value, none);
        var french = byLanguage.GetValueOrDefault(LanguageCode.Fr.Value, none);
        var italian = byLanguage.GetValueOrDefault(LanguageCode.It.Value, none);
        var english = byLanguage.GetValueOrDefault(LanguageCode.En.Value, none);

        SortOrder = sortOrder;
        Title = german.Title;
        Text = german.Text;
        TitleFr = french.Title;
        TextFr = french.Text;
        TitleIt = italian.Title;
        TextIt = italian.Text;
        TitleEn = english.Title;
        TextEn = english.Text;
    }

    /// <summary>
    /// Ersetzt nur die Vertragstexte der genannten Sprachen. Titel, Sortierung und die Texte der
    /// übrigen Sprachen bleiben, wie sie sind.
    /// </summary>
    /// <returns><c>true</c>, wenn sich ein gespeicherter Text geändert hat.</returns>
    internal bool ReplaceTexts(IReadOnlyDictionary<LanguageCode, string> texts)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Textblock unberührt.
        var german = Text;
        var french = TextFr;
        var italian = TextIt;
        var english = TextEn;
        foreach (var (language, text) in texts)
        {
            var checkedText = LimitText(text, language.Value);
            switch (language.Value)
            {
                case "fr":
                    french = checkedText;
                    break;
                case "it":
                    italian = checkedText;
                    break;
                case "en":
                    english = checkedText;
                    break;
                default:
                    german = checkedText;
                    break;
            }
        }

        var changed = !string.Equals(german, Text, StringComparison.Ordinal)
            || !string.Equals(french, TextFr, StringComparison.Ordinal)
            || !string.Equals(italian, TextIt, StringComparison.Ordinal)
            || !string.Equals(english, TextEn, StringComparison.Ordinal);

        Text = german;
        TextFr = french;
        TextIt = italian;
        TextEn = english;
        return changed;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    /// <summary>Prüft den Vertragstext und begrenzt die Länge der gespeicherten Zeichenkette.</summary>
    private static string LimitText(string? text, string language)
    {
        var normalized = NormalizeText(text);
        if (normalized.Length > TextMaxLength)
        {
            throw new BusinessRuleViolationException(
                "quotation.contract.block_text_too_long",
                $"Der Vertragstext ({language}) darf samt Formatierung höchstens {TextMaxLength} Zeichen lang sein.");
        }

        return normalized;
    }
}
