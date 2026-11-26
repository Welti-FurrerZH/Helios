using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Application.Templates;

/// <summary>
/// Ein Text einer Druckvorlage in den vier Systemsprachen. Eine Sprache ohne eigenen Text ist
/// leer. Formatierter Text (<c>docs/druck/formatierte-texte.md</c>): ein geprüftes
/// HTML-Bruchstück. Beim Schreiben wird jede Eingabe geprüft (fremdes HTML wird bereinigt,
/// reiner Text wird zu einem Absatz).
/// </summary>
public sealed record TemplateTextsDto(string? De, string? Fr = null, string? It = null, string? En = null);

/// <summary>Druckvorlage, wie die Maske «Druckvorlage» sie zeigt.</summary>
/// <remarks>
/// <c>DepartmentId</c>: Bereich oder <c>null</c> für alle Bereiche. <c>Usage</c>: <c>general</c>,
/// <c>quotation</c>, <c>order</c> oder <c>invoice</c>. <c>FileName</c>: Dateiname der
/// Berichtsdatei ohne Pfad. Vertrag, Mailtext und Dokument sind Ids anderer Masken.
/// <c>LegacyTextDocumentId</c>: alte Id des Dokuments, solange es nicht verknüpft ist.
/// <c>Version</c>: Versionsmarke für die Erkennung gleichzeitiger Änderungen.
/// <c>PrintLayoutId</c> (nachträglich angefügt): Drucklayout der Maske «Drucklayout»; <c>null</c> =
/// Vorgabe des Bereichs bzw. der Firma. Kann auf ein inzwischen gelöschtes Layout zeigen.
/// </remarks>
public sealed record TemplateDto(
    Guid Id,
    Guid? DepartmentId,
    string Name,
    string Usage,
    string FileName,
    Guid? ContractId,
    Guid? ContractBlockId,
    Guid? MailTextId,
    Guid? MailTextBlockId,
    Guid? TextDocumentId,
    int? LegacyTextDocumentId,
    TemplateTextsDto Body,
    TemplateTextsDto Advertisement,
    TemplateTextsDto Footer,
    TemplateTextsDto Closing,
    int? LegacyId,
    uint Version,
    Guid? PrintLayoutId = null);

/// <summary>Druckvorlage für die Auswahl in anderen Masken (Offerte, Auftrag, Rechnung), ohne die Texte.</summary>
/// <remarks>
/// <c>PrintLayoutId</c> (nachträglich angefügt): Drucklayout der Vorlage oder <c>null</c>. Das
/// wirksame Layout liefert <c>GetEffectivePrintLayout</c>.
/// </remarks>
public sealed record TemplateOptionDto(
    Guid Id,
    Guid? DepartmentId,
    string Name,
    string Usage,
    string FileName,
    Guid? ContractId,
    Guid? ContractBlockId,
    Guid? MailTextId,
    Guid? MailTextBlockId,
    Guid? TextDocumentId,
    int? LegacyId,
    Guid? PrintLayoutId = null);

/// <summary>
/// Inhalt einer Druckvorlage für den Druck eines Dokuments, in einer Sprache. Ist ein Text in
/// der Sprache nicht erfasst (er enthält kein sichtbares Zeichen), steht der deutsche.
/// </summary>
/// <remarks>
/// <c>Body</c>, <c>Advertisement</c>, <c>Footer</c> und <c>Closing</c> sind formatierter Text;
/// sie werden nur über die gemeinsame Anzeige für formatierte Texte ausgegeben, nie unmittelbar
/// als HTML. <c>BodyPlain</c>, <c>AdvertisementPlain</c>, <c>FooterPlain</c> und
/// <c>ClosingPlain</c> sind dieselben Texte als reiner Text mit <c>\n</c> als Zeilenumbruch
/// (Absatz und Zeilenumbruch werden zu <c>\n</c>, Aufzählungen zu «• », Nummerierungen zu
/// «1. »): für Ziele, die reiner Text sind.
/// </remarks>
public sealed record TemplateContentDto(
    Guid Id,
    Guid? DepartmentId,
    string Name,
    string Usage,
    string FileName,
    Guid? ContractId,
    Guid? ContractBlockId,
    Guid? MailTextId,
    Guid? MailTextBlockId,
    Guid? TextDocumentId,
    string Language,
    string Body,
    string Advertisement,
    string Footer,
    string Closing,
    string BodyPlain,
    string AdvertisementPlain,
    string FooterPlain,
    string ClosingPlain);

internal static class TemplateMapping
{
    public static TemplateTexts ToDomain(this TemplateTextsDto? texts) =>
        texts is null ? TemplateTexts.None : new TemplateTexts(texts.De, texts.Fr, texts.It, texts.En);

    public static TemplateTextsDto ToDto(this TemplateTexts texts) => new(texts.De, texts.Fr, texts.It, texts.En);

    public static TemplateDto ToDto(this Template template) =>
        new(
            template.Id.Value,
            template.DepartmentId,
            template.Name,
            template.Usage.ToCode(),
            template.FileName,
            template.ContractId,
            template.ContractBlockId,
            template.MailTextId,
            template.MailTextBlockId,
            template.TextDocumentId,
            template.LegacyTextDocumentId,
            template.GetBody().ToDto(),
            template.GetAdvertisement().ToDto(),
            template.GetFooter().ToDto(),
            template.GetClosing().ToDto(),
            template.LegacyId,
            template.Version,
            template.PrintLayoutId);

    public static TemplateOptionDto ToOptionDto(this Template template) =>
        new(
            template.Id.Value,
            template.DepartmentId,
            template.Name,
            template.Usage.ToCode(),
            template.FileName,
            template.ContractId,
            template.ContractBlockId,
            template.MailTextId,
            template.MailTextBlockId,
            template.TextDocumentId,
            template.LegacyId,
            template.PrintLayoutId);

    public static TemplateContentDto ToContentDto(this Template template, LanguageCode language)
    {
        // Je Text: die verlangte Sprache, ersatzweise Deutsch; daraus auch der reine Text.
        var body = template.GetBody().TextIn(language);
        var advertisement = template.GetAdvertisement().TextIn(language);
        var footer = template.GetFooter().TextIn(language);
        var closing = template.GetClosing().TextIn(language);

        return new TemplateContentDto(
            template.Id.Value,
            template.DepartmentId,
            template.Name,
            template.Usage.ToCode(),
            template.FileName,
            template.ContractId,
            template.ContractBlockId,
            template.MailTextId,
            template.MailTextBlockId,
            template.TextDocumentId,
            language.Value,
            body,
            advertisement,
            footer,
            closing,
            RichText.ToPlainText(body),
            RichText.ToPlainText(advertisement),
            RichText.ToPlainText(footer),
            RichText.ToPlainText(closing));
    }

    /// <summary>
    /// Nach der Bezeichnung; bei gleicher Bezeichnung nach Verwendung und Alter, damit die
    /// Reihenfolge feststeht. (Das Altsystem sortiert die Liste nicht.)
    /// </summary>
    public static IEnumerable<Template> Sorted(IEnumerable<Template> templates) =>
        templates
            .OrderBy(template => template.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(template => template.Usage)
            .ThenBy(template => template.CreatedAt)
            .ThenBy(template => template.Id.Value);
}
