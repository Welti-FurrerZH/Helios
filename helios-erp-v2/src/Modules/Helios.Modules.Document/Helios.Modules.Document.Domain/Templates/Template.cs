using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Document.Domain.Templates;

/// <summary>Die Angaben einer Druckvorlage, wie die Maske sie erfasst.</summary>
/// <param name="DepartmentId">Bereich der Vorlage (Modul Systemverwaltung); leer für alle Bereiche.</param>
/// <param name="Name">Bezeichnung; unter ihr steht die Vorlage zur Auswahl.</param>
/// <param name="Usage">Dokument, für das die Vorlage zur Auswahl steht.</param>
/// <param name="FileName">Dateiname der Berichtsdatei ohne Pfad; darf leer sein.</param>
/// <param name="ContractId">Vertrag (Modul Offerten); leer, wenn die Vorlage keinen Vertrag druckt.</param>
/// <param name="ContractBlockId">Textblock dieses Vertrags.</param>
/// <param name="MailTextId">Mailtext (Modul Offerten) für den Versand des Dokuments.</param>
/// <param name="MailTextBlockId">Textblock dieses Mailtextes.</param>
/// <param name="TextDocumentId">Dokument der Maske «Dokumente», das die Berichtsdatei beschreibt.</param>
/// <param name="Body">Haupttext (Altsystem: Register «Word Vorlage»).</param>
/// <param name="Advertisement">Werbetext.</param>
/// <param name="Footer">Fusstext (Altsystem: Register «Fusstext Logos»).</param>
/// <param name="Closing">Grussformel.</param>
/// <param name="PrintLayoutId">
/// Drucklayout (Briefkopf) der Maske «Drucklayout»; leer = Vorgabe des Bereichs, sonst der Firma.
/// Nachträglich angefügt; wer es nicht angibt, setzt kein Layout.
/// </param>
public sealed record TemplateSettings(
    Guid? DepartmentId,
    string? Name,
    TemplateUsage Usage,
    string? FileName,
    Guid? ContractId,
    Guid? ContractBlockId,
    Guid? MailTextId,
    Guid? MailTextBlockId,
    Guid? TextDocumentId,
    TemplateTexts Body,
    TemplateTexts Advertisement,
    TemplateTexts Footer,
    TemplateTexts Closing,
    Guid? PrintLayoutId = null);

/// <summary>
/// Druckvorlage: legt je Bereich und Dokument fest, mit welcher Berichtsdatei, welchen Texten,
/// welchem Vertrag und welchem Mailtext ein Dokument gedruckt und verschickt wird
/// (Altsystem: <c>tblTemplate</c>, Maske «Druckvorlage»).
/// </summary>
/// <remarks>
/// <para>
/// Im Altsystem wählt der Benutzer beim Druck der Offerte eine Vorlage
/// (<c>usp_COMM_GetTemplate</c>); der Druck liest danach ihre Texte, den Vertragstext, den
/// Mailtext und den Dateinamen der Berichtsdatei (<c>usp_COMM_LL_GetTemplate</c>).
/// </para>
/// <para>
/// Vertrag und Mailtext gehören zum Modul Offerten, der Bereich zur Systemverwaltung: Sie werden
/// hier nur als Id geführt. Die Berichtsdatei selbst (List &amp; Label) liegt nicht in der
/// Datenbank; geführt wird ihr Dateiname. Im Altsystem steht er am verknüpften Dokument
/// (<c>tblTextDocument.strFilename</c>).
/// </para>
/// <para>
/// Die vier Texte sind formatierter Text (<c>docs/druck/formatierte-texte.md</c>): je ein
/// HTML-Bruchstück mit einem festen, kleinen Vorrat an Elementen (Absatz, Zeilenumbruch, fett,
/// kursiv, unterstrichen, Aufzählung, Nummerierung), ohne Attribute. Jede Eingabe läuft durch
/// die Prüfung (<see cref="RichText.Sanitize"/>); gespeichert wird nur ihr Ergebnis. Das
/// Altsystem erfasste die Texte als RTF; die Datenübernahme wandelt sie in formatierten Text.
/// </para>
/// </remarks>
public sealed class Template : AuditableEntity<TemplateId>
{
    public const int NameMaxLength = 200;

    public const int FileNameMaxLength = 255;

    /// <summary>
    /// Höchstlänge eines Textes je Sprache. Sie gilt für die gespeicherte Zeichenkette, also für
    /// den formatierten Text samt seinen Elementen. Das Altsystem begrenzte die Texte nicht.
    /// </summary>
    public const int TextMaxLength = 100_000;

    public const string NameRequiredRule = "document.template.name_required";
    public const string NameTooLongRule = "document.template.name_too_long";
    public const string UsageInvalidRule = "document.template.usage_invalid";
    public const string FileNameTooLongRule = "document.template.file_name_too_long";
    public const string FileNameInvalidRule = "document.template.file_name_invalid";
    public const string ReferenceInvalidRule = "document.template.reference_invalid";
    public const string ContractBlockWithoutContractRule = "document.template.contract_block_without_contract";
    public const string MailTextBlockWithoutMailTextRule = "document.template.mail_text_block_without_mail_text";
    public const string TextTooLongRule = "document.template.text_too_long";

    /// <summary>Das gewählte Dokument gibt es in der Maske «Dokumente» nicht (mehr); geprüft vom Anwendungsfall.</summary>
    public const string TextDocumentNotFoundRule = "document.template.text_document_not_found";

    /// <summary>Das gewählte Drucklayout gibt es in der Maske «Drucklayout» nicht (mehr); geprüft vom Anwendungsfall.</summary>
    public const string PrintLayoutNotFoundRule = "document.template.print_layout_not_found";

    /// <summary>Zeichen, die in einem Dateinamen unter Windows nicht vorkommen dürfen.</summary>
    private const string ForbiddenFileNameCharacters = "\\/:*?\"<>|";

    private Template(TemplateId id)
        : base(id)
    {
    }

    private Template()
    {
    }

    /// <summary>
    /// Bereich, zu dem die Vorlage gehört (Id aus dem Modul Systemverwaltung); leer, wenn sie
    /// für alle Bereiche gilt (Altsystem: <c>intCompDepID = 0</c>).
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Bezeichnung, einzeilig.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Bezeichnung in Grossbuchstaben. Über sie ist die Bezeichnung je Verwendung und Bereich
    /// ohne Rücksicht auf Gross- und Kleinschreibung eindeutig (siehe <see cref="NormalizeNameKey"/>).
    /// </summary>
    public string NameKey { get; private set; } = string.Empty;

    /// <summary>Dokument, für das die Vorlage zur Auswahl steht.</summary>
    public TemplateUsage Usage { get; private set; }

    /// <summary>Dateiname der Berichtsdatei ohne Pfad (z. B. <c>Offerte.lst</c>); leer, wenn keiner erfasst ist.</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>Vertrag aus dem Modul Offerten (Altsystem: <c>intContractID</c>).</summary>
    public Guid? ContractId { get; private set; }

    /// <summary>Textblock des Vertrags (Altsystem: <c>intContractDetailID</c>).</summary>
    public Guid? ContractBlockId { get; private set; }

    /// <summary>Mailtext aus dem Modul Offerten (Altsystem: <c>intMailTextID</c>).</summary>
    public Guid? MailTextId { get; private set; }

    /// <summary>Textblock des Mailtextes (Altsystem: <c>intMailTextDetailID</c>).</summary>
    public Guid? MailTextBlockId { get; private set; }

    /// <summary>
    /// Dokument der Maske «Dokumente» (Altsystem: <c>intTextDocumentID</c>). Kein Fremdschlüssel:
    /// Ein später gelöschtes Dokument bleibt hier stehen und gilt als nicht mehr verfügbar.
    /// </summary>
    public Guid? TextDocumentId { get; private set; }

    /// <summary>
    /// Schlüssel des Dokuments im Altsystem (<c>tblTemplate.intTextDocumentID</c>), nur für
    /// migrierte Zeilen. Über ihn lässt sich <see cref="TextDocumentId"/> nachtragen, sobald die
    /// Dokumente übernommen sind.
    /// </summary>
    public int? LegacyTextDocumentId { get; private set; }

    /// <summary>
    /// Drucklayout (Briefkopf, Ränder, Schrift) der Maske «Drucklayout»; leer, wenn die Vorgabe des
    /// Bereichs bzw. der Firma gilt. Kein Fremdschlüssel: Ein später gelöschtes Layout bleibt hier
    /// stehen; der Druck nimmt dann die Vorgabe.
    /// </summary>
    public Guid? PrintLayoutId { get; private set; }

    /// <summary>
    /// Haupttext auf Deutsch: formatierter Text in der geprüften Form; leer ist die leere
    /// Zeichenkette. Dasselbe gilt für alle vier Texte in allen Sprachen.
    /// </summary>
    public string Body { get; private set; } = string.Empty;

    public string BodyFr { get; private set; } = string.Empty;

    public string BodyIt { get; private set; } = string.Empty;

    public string BodyEn { get; private set; } = string.Empty;

    /// <summary>Werbetext auf Deutsch.</summary>
    public string Advertisement { get; private set; } = string.Empty;

    public string AdvertisementFr { get; private set; } = string.Empty;

    public string AdvertisementIt { get; private set; } = string.Empty;

    public string AdvertisementEn { get; private set; } = string.Empty;

    /// <summary>Fusstext auf Deutsch.</summary>
    public string Footer { get; private set; } = string.Empty;

    public string FooterFr { get; private set; } = string.Empty;

    public string FooterIt { get; private set; } = string.Empty;

    public string FooterEn { get; private set; } = string.Empty;

    /// <summary>Grussformel auf Deutsch.</summary>
    public string Closing { get; private set; } = string.Empty;

    public string ClosingFr { get; private set; } = string.Empty;

    public string ClosingIt { get; private set; } = string.Empty;

    public string ClosingEn { get; private set; } = string.Empty;

    /// <summary>Schlüssel im Altsystem (<c>tblTemplate.intTemplateID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// Legt eine Vorlage an. Die beiden alten Schlüssel (Vorlage und verknüpftes Dokument) setzt
    /// nur die Datenübernahme.
    /// </summary>
    public static Template Create(TemplateId id, TemplateSettings settings, int? legacyId = null, int? legacyTextDocumentId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Druckvorlage darf nicht leer sein.", nameof(id));
        }

        var template = new Template(id) { LegacyId = legacyId, LegacyTextDocumentId = legacyTextDocumentId };
        template.Change(settings);
        return template;
    }

    public TemplateTexts GetBody() => new(Body, BodyFr, BodyIt, BodyEn);

    public TemplateTexts GetAdvertisement() => new(Advertisement, AdvertisementFr, AdvertisementIt, AdvertisementEn);

    public TemplateTexts GetFooter() => new(Footer, FooterFr, FooterIt, FooterEn);

    public TemplateTexts GetClosing() => new(Closing, ClosingFr, ClosingIt, ClosingEn);

    /// <summary>Ändert alle Angaben der Vorlage.</summary>
    public void Change(TemplateSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Vorlage unberührt.
        var name = NormalizeName(settings.Name);
        if (name.Length == 0)
        {
            throw new BusinessRuleViolationException(NameRequiredRule, "Die Bezeichnung ist erforderlich.");
        }

        if (name.Length > NameMaxLength)
        {
            throw new BusinessRuleViolationException(
                NameTooLongRule,
                $"Die Bezeichnung darf höchstens {NameMaxLength} Zeichen lang sein.");
        }

        if (!Enum.IsDefined(settings.Usage))
        {
            throw new BusinessRuleViolationException(UsageInvalidRule, "Die Verwendung ist ungültig.");
        }

        var fileName = CheckFileName(settings.FileName);

        EnsureReference(settings.DepartmentId, "Der Bereich");
        EnsureReference(settings.ContractId, "Der Vertrag");
        EnsureReference(settings.ContractBlockId, "Der Textblock des Vertrags");
        EnsureReference(settings.MailTextId, "Der Mailtext");
        EnsureReference(settings.MailTextBlockId, "Der Textblock des Mailtextes");
        EnsureReference(settings.TextDocumentId, "Das Dokument");
        EnsureReference(settings.PrintLayoutId, "Das Drucklayout");

        if (settings.ContractBlockId is not null && settings.ContractId is null)
        {
            throw new BusinessRuleViolationException(
                ContractBlockWithoutContractRule,
                "Ein Textblock des Vertrags kann nur zusammen mit dem Vertrag gewählt werden.");
        }

        if (settings.MailTextBlockId is not null && settings.MailTextId is null)
        {
            throw new BusinessRuleViolationException(
                MailTextBlockWithoutMailTextRule,
                "Ein Textblock des Mailtextes kann nur zusammen mit dem Mailtext gewählt werden.");
        }

        var body = CheckTexts(settings.Body, "Der Haupttext");
        var advertisement = CheckTexts(settings.Advertisement, "Der Werbetext");
        var footer = CheckTexts(settings.Footer, "Der Fusstext");
        var closing = CheckTexts(settings.Closing, "Die Grussformel");

        DepartmentId = settings.DepartmentId;
        Name = name;
        NameKey = name.ToUpperInvariant();
        Usage = settings.Usage;
        FileName = fileName;
        ContractId = settings.ContractId;
        ContractBlockId = settings.ContractBlockId;
        MailTextId = settings.MailTextId;
        MailTextBlockId = settings.MailTextBlockId;
        TextDocumentId = settings.TextDocumentId;
        PrintLayoutId = settings.PrintLayoutId;

        AssignTexts(body, advertisement, footer, closing);
    }

    /// <summary>
    /// Nur für die Datenübernahme: trägt das Dokument nach, auf das die alte Nummer
    /// (<see cref="LegacyTextDocumentId"/>) zeigt. Die übrigen Angaben bleiben unberührt.
    /// </summary>
    public void LinkTextDocument(Guid textDocumentId)
    {
        EnsureReference(textDocumentId, "Das Dokument");
        TextDocumentId = textDocumentId;
    }

    /// <summary>
    /// Nur für die Datenübernahme: ersetzt die vier Texte in allen Sprachen, um die Formatierung
    /// des Altsystems nachzutragen. Die übrigen Angaben bleiben unberührt.
    /// </summary>
    public void ReplaceTexts(TemplateTexts body, TemplateTexts advertisement, TemplateTexts footer, TemplateTexts closing)
    {
        // Zuerst alles prüfen, dann zuweisen: Ein abgelehnter Text lässt die Vorlage unberührt.
        var checkedBody = CheckTexts(body, "Der Haupttext");
        var checkedAdvertisement = CheckTexts(advertisement, "Der Werbetext");
        var checkedFooter = CheckTexts(footer, "Der Fusstext");
        var checkedClosing = CheckTexts(closing, "Die Grussformel");

        AssignTexts(checkedBody, checkedAdvertisement, checkedFooter, checkedClosing);
    }

    /// <summary>
    /// Bringt einen Text in die Form, in der eine Vorlage ihn speichert: geprüfter formatierter
    /// Text (<see cref="RichText.Sanitize"/>); ohne sichtbares Zeichen
    /// (<see cref="RichText.IsEmpty"/>) die leere Zeichenkette. Fremdes HTML wird auf den
    /// erlaubten Vorrat zurückgeführt, reiner Text wird zu einem Absatz. Die Höchstlänge prüft
    /// erst das Setzen.
    /// </summary>
    public static string NormalizeText(string? text)
    {
        var checkedText = RichText.Sanitize(text);
        return RichText.IsEmpty(checkedText) ? string.Empty : checkedText;
    }

    /// <summary>
    /// Bringt eine Bezeichnung in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche
    /// und mehrfacher Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Vergleichsschlüssel einer Bezeichnung: normalisiert und in Grossbuchstaben.</summary>
    public static string NormalizeNameKey(string? name) => NormalizeName(name).ToUpperInvariant();

    /// <summary>
    /// Ein Dateiname ohne Pfad ist zulässig, wenn er höchstens <see cref="FileNameMaxLength"/>
    /// Zeichen lang ist und weder Pfadtrenner noch andere unter Windows verbotene Zeichen enthält.
    /// Der leere Dateiname ist zulässig.
    /// </summary>
    public static bool IsValidFileName(string? fileName)
    {
        var text = (fileName ?? string.Empty).Trim();
        return text.Length <= FileNameMaxLength && !HasForbiddenCharacter(text);
    }

    private static string CheckFileName(string? fileName)
    {
        var text = (fileName ?? string.Empty).Trim();
        if (text.Length > FileNameMaxLength)
        {
            throw new BusinessRuleViolationException(
                FileNameTooLongRule,
                $"Der Dateiname darf höchstens {FileNameMaxLength} Zeichen lang sein.");
        }

        if (HasForbiddenCharacter(text))
        {
            throw new BusinessRuleViolationException(
                FileNameInvalidRule,
                "Der Dateiname darf keinen Pfad und keines der Zeichen \\ / : * ? \" < > | enthalten.");
        }

        return text;
    }

    private static bool HasForbiddenCharacter(string text) =>
        text.Any(character => char.IsControl(character) || ForbiddenFileNameCharacters.Contains(character));

    private static void EnsureReference(Guid? id, string what)
    {
        if (id == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                ReferenceInvalidRule,
                $"{what} ist ungültig. Ohne Auswahl bleibt das Feld leer.");
        }
    }

    /// <summary>
    /// Formatierter Text je Sprache: Jede Sprache wird geprüft und in die gespeicherte Form
    /// gebracht (<see cref="NormalizeText"/>) und hält die Höchstlänge ein. Die Höchstlänge gilt
    /// für die gespeicherte Zeichenkette, also einschliesslich der Formatierung. Ein leerer Text
    /// ist zulässig.
    /// </summary>
    private static TemplateTexts CheckTexts(TemplateTexts texts, string what)
    {
        var cleaned = new TemplateTexts(
            NormalizeText(texts.De),
            NormalizeText(texts.Fr),
            NormalizeText(texts.It),
            NormalizeText(texts.En));
        EnsureTextLength(cleaned.De, what, string.Empty);
        EnsureTextLength(cleaned.Fr, what, " (Französisch)");
        EnsureTextLength(cleaned.It, what, " (Italienisch)");
        EnsureTextLength(cleaned.En, what, " (Englisch)");
        return cleaned;
    }

    private static void EnsureTextLength(string text, string what, string language)
    {
        if (text.Length > TextMaxLength)
        {
            throw new BusinessRuleViolationException(
                TextTooLongRule,
                $"{what}{language} ist zu lang: Mit der Formatierung sind höchstens {TextMaxLength} Zeichen möglich.");
        }
    }

    /// <summary>Weist die vier bereits geprüften Texte zu.</summary>
    private void AssignTexts(TemplateTexts body, TemplateTexts advertisement, TemplateTexts footer, TemplateTexts closing)
    {
        Body = body.De;
        BodyFr = body.Fr;
        BodyIt = body.It;
        BodyEn = body.En;
        Advertisement = advertisement.De;
        AdvertisementFr = advertisement.Fr;
        AdvertisementIt = advertisement.It;
        AdvertisementEn = advertisement.En;
        Footer = footer.De;
        FooterFr = footer.Fr;
        FooterIt = footer.It;
        FooterEn = footer.En;
        Closing = closing.De;
        ClosingFr = closing.Fr;
        ClosingIt = closing.It;
        ClosingEn = closing.En;
    }
}
