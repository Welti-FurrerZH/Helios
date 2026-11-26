using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Domain.TextBlocks;

/// <summary>
/// Textblock: ein wiederverwendbarer Text mit Titel, den Benutzer in Offerten, Aufträge und
/// andere Dokumente einfügen (z. B. «Zahlungsbedingungen», «Versicherung»).
/// </summary>
/// <remarks>
/// <para>
/// Entspricht im Altsystem einer Zeile in <c>tblTextBlock</c>: <c>intText1_tx_key</c> ist der
/// Titel, <c>intText2_tx_key</c> der Text, beide je Sprache in <c>tblTextDetail</c>.
/// </para>
/// <para>
/// Der Text ist formatierter Text (<c>docs/druck/formatierte-texte.md</c>): ein HTML-Bruchstück
/// mit einem festen, kleinen Vorrat an Elementen (Absatz, Zeilenumbruch, fett, kursiv,
/// unterstrichen, Aufzählung, Nummerierung), ohne Attribute. Jede Eingabe läuft durch die
/// Prüfung (<see cref="Helios.Shared.Domain.Text.RichText.Sanitize"/>); gespeichert wird nur ihr
/// Ergebnis. Das Altsystem erfasste den Text in einem RichTextBox-Feld (RTF); die Datenübernahme
/// wandelt ihn in formatierten Text. Titel und Gruppenname bleiben reiner Text. Ein Textblock
/// wird beim Einfügen in ein Dokument kopiert; Dokumente verweisen nicht auf ihn.
/// </para>
/// <para>
/// Ein Textblock gehört zu genau einer Gruppe und wird nur über sie geändert
/// (<see cref="TextBlockGroup"/>). Gelöschte Textblöcke bleiben als Historie erhalten
/// (Altsystem: <c>dbStatus = 'D'</c>).
/// </para>
/// </remarks>
public sealed class TextBlock : Entity<TextBlockId>, IAuditable, ITenantScoped, IAuditStamp, ITenantStamp
{
    /// <summary>Höchstlänge des Titels. Das Altsystem begrenzte ihn nicht (<c>nvarchar(max)</c>).</summary>
    public const int TitleMaxLength = 200;

    /// <summary>
    /// Höchstlänge des Textes je Sprache. Sie gilt für die gespeicherte Zeichenkette, also für
    /// den formatierten Text samt seinen Elementen. Das Altsystem begrenzte den Text nicht.
    /// </summary>
    public const int TextMaxLength = 20000;

    internal TextBlock(TextBlockId id, int sortOrder, TextBlockTranslations titles, TextBlockTranslations texts, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
        Change(sortOrder, titles, texts);
    }

    private TextBlock()
    {
    }

    /// <summary>Reihenfolge innerhalb der Gruppe (Feld «Sortierung»).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Titel auf Deutsch; unter ihm steht der Textblock zur Auswahl.</summary>
    public string Title { get; private set; } = string.Empty;

    public string TitleFr { get; private set; } = string.Empty;

    public string TitleIt { get; private set; } = string.Empty;

    public string TitleEn { get; private set; } = string.Empty;

    /// <summary>
    /// Text auf Deutsch: formatierter Text in der geprüften Form; leer ist die leere Zeichenkette.
    /// </summary>
    public string Text { get; private set; } = string.Empty;

    public string TextFr { get; private set; } = string.Empty;

    public string TextIt { get; private set; } = string.Empty;

    public string TextEn { get; private set; } = string.Empty;

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTextBlock.intTextBlockID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Versionsmarke der Zeile für die Erkennung gleichzeitiger Änderungen (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    /// <summary>Mandant; derselbe wie der Mandant der Gruppe.</summary>
    public Guid TenantId { get; private set; }

    // Jeder Textblock trägt wie im Altsystem eigene Audit-Angaben.
    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>Der Titel in allen Sprachen.</summary>
    public TextBlockTranslations GetTitles() => new(Title, TitleFr, TitleIt, TitleEn);

    /// <summary>Der Text in allen Sprachen, je als formatierter Text.</summary>
    public TextBlockTranslations GetTexts() => new(Text, TextFr, TextIt, TextEn);

    /// <summary>
    /// Bringt einen Text in die Form, in der ein Textblock ihn speichert: geprüfter formatierter
    /// Text; ohne sichtbares Zeichen die leere Zeichenkette. Reiner Text wird zu einem Absatz.
    /// Die Höchstlänge prüft erst das Setzen.
    /// </summary>
    public static string NormalizeText(string? text) => TextBlockInput.RichBody(text);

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

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetTenant(Guid tenantId)
    {
        TenantId = tenantId;
    }

    internal void Change(int sortOrder, TextBlockTranslations titles, TextBlockTranslations texts)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Textblock unberührt.
        var checkedSortOrder = TextBlockInput.SortOrder(sortOrder);
        var checkedTitles = TextBlockInput.Names(
            titles,
            TitleMaxLength,
            TextBlockGroup.BlockTitleRequiredRule,
            TextBlockGroup.BlockTitleTooLongRule,
            "Der Titel");
        var checkedTexts = TextBlockInput.RichBodies(texts, TextMaxLength, TextBlockGroup.BlockTextTooLongRule, "Der Text");

        SortOrder = checkedSortOrder;
        Title = checkedTitles.De;
        TitleFr = checkedTitles.Fr;
        TitleIt = checkedTitles.It;
        TitleEn = checkedTitles.En;
        Text = checkedTexts.De;
        TextFr = checkedTexts.Fr;
        TextIt = checkedTexts.It;
        TextEn = checkedTexts.En;
    }

    /// <summary>Ersetzt nur den Text in allen Sprachen; Sortierung und Titel bleiben unberührt.</summary>
    internal void ReplaceTexts(TextBlockTranslations texts)
    {
        // Zuerst prüfen, dann zuweisen: Ein abgelehnter Text lässt den Textblock unberührt.
        var checkedTexts = TextBlockInput.RichBodies(texts, TextMaxLength, TextBlockGroup.BlockTextTooLongRule, "Der Text");

        Text = checkedTexts.De;
        TextFr = checkedTexts.Fr;
        TextIt = checkedTexts.It;
        TextEn = checkedTexts.En;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }
}
