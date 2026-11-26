using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Application.MailTexts;

/// <summary>Titel und Text eines Textblocks in einer Sprache.</summary>
/// <param name="Language">Sprache: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
/// <param name="Title">Titel als reiner Text, einzeilig.</param>
/// <param name="Body">
/// Text der Mail als formatierter Text nach <c>docs/druck/formatierte-texte.md</c> (geprüftes
/// HTML-Bruchstück) mit Platzhaltern <c>[[Name]]</c>. Die Oberfläche gibt ihn nur über ihre
/// gemeinsamen Komponenten aus.
/// </param>
public sealed record MailTextContentDto(string Language, string Title, string Body);

/// <summary>Textblock eines Mailtextes.</summary>
/// <param name="Texts">Die Texte aller vier Sprachen in fester Reihenfolge (de, fr, it, en), auch leere.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intMailTextDetailID</c>), nur für migrierte Zeilen.</param>
public sealed record MailTextBlockDto(Guid Id, int SortOrder, IReadOnlyList<MailTextContentDto> Texts, int? LegacyId);

/// <summary>Mailtext (Gruppe) mit seinen nicht gelöschten Textblöcken.</summary>
/// <param name="DepartmentId">Bereich, für den der Mailtext gilt; <c>null</c> = kein Bereich.</param>
/// <param name="Usage">Verwendung: <c>general</c> oder <c>quotationFollowUp</c>.</param>
/// <param name="DaysBack">Nachfass-Mail: Anzahl Tage nach dem Offertdatum.</param>
/// <param name="DiscountPercent">Nachfass-Mail: neuer Rabatt in Prozent.</param>
/// <param name="Blocks">Textblöcke nach Sortierung.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intMailTextID</c>), nur für migrierte Zeilen.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record MailTextDto(
    Guid Id,
    Guid? DepartmentId,
    int SortOrder,
    string Name,
    string Usage,
    int DaysBack,
    decimal DiscountPercent,
    IReadOnlyList<MailTextBlockDto> Blocks,
    int? LegacyId,
    uint Version);

/// <summary>Ein Platzhalter für die Hilfe in der Maske.</summary>
/// <param name="Token">Schreibweise im Text, z. B. <c>[[BriefAnrede]]</c>.</param>
public sealed record MailTextPlaceholderDto(
    string Name,
    string Token,
    string Description,
    bool InQuotationMail,
    bool InFollowUpMail);

/// <summary>
/// Eintrag der Auswahlliste für andere Masken: ein Textblock mit den Angaben seines Mailtextes
/// und den Texten in der gewünschten Sprache.
/// </summary>
/// <param name="MailTextId">Mailtext (Gruppe).</param>
/// <param name="BlockId">Textblock.</param>
/// <param name="DepartmentId">Bereich des Mailtextes; <c>null</c> = kein Bereich.</param>
/// <param name="Name">Name des Mailtextes.</param>
/// <param name="Usage">Verwendung: <c>general</c> oder <c>quotationFollowUp</c>.</param>
/// <param name="Language">Sprache, in der <paramref name="Title"/> und <paramref name="Body"/> geliefert werden.</param>
/// <param name="Title">Titel (reiner Text); fehlt er in der Sprache, der deutsche.</param>
/// <param name="Body">
/// Text als formatierter Text; fehlt er in der Sprache (kein sichtbares Zeichen), der deutsche.
/// Platzhalter sind nicht ersetzt.
/// </param>
/// <param name="IsTranslated">Titel und Text liegen in der gewünschten Sprache vor (kein Rückfall auf Deutsch).</param>
/// <param name="BodyPlain">
/// Derselbe Text wie <paramref name="Body"/> als reiner Text, ohne Formatierung (Absätze als
/// Zeilenumbruch), z. B. für eine Vorschau oder eine Suche. Platzhalter sind nicht ersetzt.
/// </param>
public sealed record MailTextOptionDto(
    Guid MailTextId,
    Guid BlockId,
    Guid? DepartmentId,
    string Name,
    string Usage,
    int DaysBack,
    decimal DiscountPercent,
    int SortOrder,
    int BlockSortOrder,
    string Language,
    string Title,
    string Body,
    bool IsTranslated,
    int? MailTextLegacyId,
    int? BlockLegacyId,
    string BodyPlain);

internal static class MailTextMapping
{
    public static MailTextDto ToDto(this MailText mailText) =>
        new(
            mailText.Id.Value,
            mailText.DepartmentId,
            mailText.SortOrder,
            mailText.Name,
            mailText.Usage.ToCode(),
            mailText.DaysBack,
            mailText.DiscountPercent,
            mailText.ActiveBlocks.Select(block => block.ToDto()).ToList(),
            mailText.LegacyId,
            mailText.Version);

    public static MailTextBlockDto ToDto(this MailTextBlock block) =>
        new(
            block.Id.Value,
            block.SortOrder,
            block.GetTexts().Select(text => new MailTextContentDto(text.Language.Value, text.Title, text.Body)).ToList(),
            block.LegacyId);

    public static MailTextPlaceholderDto ToDto(this MailTextPlaceholder placeholder) =>
        new(placeholder.Name, placeholder.Token, placeholder.Description, placeholder.InQuotationMail, placeholder.InFollowUpMail);

    public static MailTextOptionDto ToOption(this MailTextBlock block, MailText mailText, LanguageCode language)
    {
        var own = block.OwnContentIn(language);
        var content = block.ContentIn(language);
        return new MailTextOptionDto(
            mailText.Id.Value,
            block.Id.Value,
            mailText.DepartmentId,
            mailText.Name,
            mailText.Usage.ToCode(),
            mailText.DaysBack,
            mailText.DiscountPercent,
            mailText.SortOrder,
            block.SortOrder,
            language.Value,
            content.Title,
            content.Body,
            own.Title.Length > 0 && !RichText.IsEmpty(own.Body),
            mailText.LegacyId,
            block.LegacyId,
            RichText.ToPlainText(content.Body));
    }
}
