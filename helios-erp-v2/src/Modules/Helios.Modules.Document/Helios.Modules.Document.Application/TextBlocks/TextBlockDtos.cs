using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Application.TextBlocks;

/// <summary>
/// Ein Text in den vier Systemsprachen. Deutsch ist die Hauptsprache; eine Sprache ohne eigenen
/// Text ist leer. Dient der Maske «Textblock» zum Lesen und zum Schreiben: für den Namen einer
/// Gruppe und den Titel eines Textblocks (reiner Text) und für den Text eines Textblocks
/// (formatierter Text).
/// </summary>
public sealed record TextBlockTextsDto(string? De, string? Fr = null, string? It = null, string? En = null);

/// <summary>Textblock, wie die Maske «Textblock» ihn zeigt.</summary>
/// <param name="Title">Titel je Sprache, reiner Text.</param>
/// <param name="Text">
/// Text je Sprache als formatierter Text (<c>docs/druck/formatierte-texte.md</c>): ein geprüftes
/// HTML-Bruchstück; leer ist die leere Zeichenkette. Beim Schreiben wird jede Eingabe geprüft
/// (fremdes HTML wird bereinigt, reiner Text wird zu einem Absatz).
/// </param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record TextBlockDto(Guid Id, int SortOrder, TextBlockTextsDto Title, TextBlockTextsDto Text, uint Version);

/// <summary>Gruppe mit ihren nicht gelöschten Textblöcken, sortiert nach Sortierung und Titel.</summary>
/// <param name="DepartmentId">Bereich der Gruppe; <c>null</c>, wenn sie für alle Bereiche gilt.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record TextBlockGroupDto(
    Guid Id,
    Guid? DepartmentId,
    int SortOrder,
    TextBlockTextsDto Name,
    uint Version,
    IReadOnlyList<TextBlockDto> Blocks);

/// <summary>Textblock für die Auswahl in anderen Masken, in einer Sprache.</summary>
/// <param name="Title">Titel in der verlangten Sprache, ersatzweise auf Deutsch; reiner Text.</param>
/// <param name="Text">
/// Text in der verlangten Sprache, ersatzweise auf Deutsch (wenn der Text der Sprache kein
/// sichtbares Zeichen enthält), als formatierter Text. Er wird nur über die gemeinsame Anzeige
/// für formatierte Texte ausgegeben, nie unmittelbar als HTML.
/// </param>
/// <param name="TextPlain">
/// Derselbe Text als reiner Text mit <c>\n</c> als Zeilenumbruch (Absatz und Zeilenumbruch
/// werden zu <c>\n</c>, Aufzählungen zu «• », Nummerierungen zu «1. »): für Masken, deren Zielfeld
/// reiner Text ist, sowie für Listen und die Suche.
/// </param>
public sealed record TextBlockOptionDto(Guid Id, int SortOrder, string Title, string Text, string TextPlain);

/// <summary>Gruppe mit ihren Textblöcken für die Auswahl in anderen Masken, in einer Sprache.</summary>
/// <param name="DepartmentId">Bereich der Gruppe; <c>null</c>, wenn sie für alle Bereiche gilt.</param>
/// <param name="Name">Name in der verlangten Sprache, ersatzweise auf Deutsch.</param>
public sealed record TextBlockGroupOptionDto(
    Guid Id,
    Guid? DepartmentId,
    int SortOrder,
    string Name,
    IReadOnlyList<TextBlockOptionDto> Blocks);

internal static class TextBlockMapping
{
    public static TextBlockTranslations ToDomain(this TextBlockTextsDto? texts) =>
        texts is null ? TextBlockTranslations.None : new TextBlockTranslations(texts.De, texts.Fr, texts.It, texts.En);

    public static TextBlockTextsDto ToDto(this TextBlockTranslations texts) => new(texts.De, texts.Fr, texts.It, texts.En);

    public static TextBlockGroupDto ToDto(this TextBlockGroup group) =>
        new(
            group.Id.Value,
            group.DepartmentId,
            group.SortOrder,
            group.GetNames().ToDto(),
            group.Version,
            Sorted(group.ActiveBlocks)
                .Select(block => new TextBlockDto(
                    block.Id.Value,
                    block.SortOrder,
                    block.GetTitles().ToDto(),
                    block.GetTexts().ToDto(),
                    block.Version))
                .ToList());

    public static TextBlockGroupOptionDto ToOptionDto(this TextBlockGroup group, LanguageCode language) =>
        new(
            group.Id.Value,
            group.DepartmentId,
            group.SortOrder,
            group.GetNames().TextIn(language),
            Sorted(group.ActiveBlocks)
                .Select(block => block.ToOptionDto(language))
                .ToList());

    private static TextBlockOptionDto ToOptionDto(this TextBlock block, LanguageCode language)
    {
        // Titel: reiner Text. Text: formatierter Text; «leer» heisst hier «ohne sichtbares Zeichen».
        var text = block.GetTexts().RichTextIn(language);
        return new TextBlockOptionDto(
            block.Id.Value,
            block.SortOrder,
            block.GetTitles().TextIn(language),
            text,
            RichText.ToPlainText(text));
    }

    /// <summary>
    /// Nach der Sortierung wie im Altsystem (<c>usp_SYST_GetTextBlockGroup</c>: <c>ORDER BY intSort</c>);
    /// bei gleicher Sortierung nach dem deutschen Namen, damit die Reihenfolge feststeht.
    /// </summary>
    public static IEnumerable<TextBlockGroup> Sorted(IEnumerable<TextBlockGroup> groups) =>
        groups
            .OrderBy(group => group.SortOrder)
            .ThenBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => group.CreatedAt)
            .ThenBy(group => group.Id.Value);

    /// <summary>Nach der Sortierung wie im Altsystem (<c>usp_SYST_GetTextBlock</c>), dann nach dem deutschen Titel.</summary>
    private static IEnumerable<TextBlock> Sorted(IEnumerable<TextBlock> blocks) =>
        blocks
            .OrderBy(block => block.SortOrder)
            .ThenBy(block => block.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(block => block.CreatedAt)
            .ThenBy(block => block.Id.Value);
}
