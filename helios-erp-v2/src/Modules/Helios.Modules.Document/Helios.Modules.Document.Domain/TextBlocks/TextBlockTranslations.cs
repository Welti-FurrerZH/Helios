using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Domain.TextBlocks;

/// <summary>
/// Ein Text der Textblockverwaltung in den vier Systemsprachen: der Name einer Gruppe, der
/// Titel eines Textblocks oder sein Text.
/// </summary>
/// <remarks>
/// <para>
/// Im Altsystem tragen <c>tblTextBlockGroup</c> und <c>tblTextBlock</c> nur Textschlüssel; die
/// Texte liegen je Sprache in <c>tblTextDetail</c>. Sie bleiben je Sprache erhalten, weil die
/// Textblöcke in Dokumente eingefügt werden, die in der Sprache des Kunden gedruckt werden.
/// Deutsch ist die Hauptsprache; die übrigen Sprachen dürfen leer bleiben.
/// </para>
/// <para>
/// Name und Titel sind reiner Text (<see cref="TextIn"/>). Der Text eines Textblocks ist
/// formatierter Text; für ihn gilt <see cref="RichTextIn"/>.
/// </para>
/// </remarks>
public readonly record struct TextBlockTranslations
{
    private readonly string? _de;
    private readonly string? _fr;
    private readonly string? _it;
    private readonly string? _en;

    public TextBlockTranslations(string? de, string? fr = null, string? it = null, string? en = null)
    {
        _de = de;
        _fr = fr;
        _it = it;
        _en = en;
    }

    /// <summary>Kein Text in keiner Sprache.</summary>
    public static TextBlockTranslations None => default;

    public string De => _de ?? string.Empty;

    public string Fr => _fr ?? string.Empty;

    public string It => _it ?? string.Empty;

    public string En => _en ?? string.Empty;

    /// <summary>Der in genau dieser Sprache erfasste Text, ohne Rückfall auf Deutsch.</summary>
    public string OwnTextIn(LanguageCode language) => language.Value switch
    {
        "fr" => Fr,
        "it" => It,
        "en" => En,
        _ => De,
    };

    /// <summary>
    /// Reiner Text (Name, Titel) in der gewünschten Sprache; ist dort nichts erfasst, der deutsche.
    /// </summary>
    public string TextIn(LanguageCode language)
    {
        var own = OwnTextIn(language);
        return own.Length > 0 ? own : De;
    }

    /// <summary>
    /// Formatierter Text (der Text eines Textblocks) in der gewünschten Sprache; enthält er dort
    /// kein sichtbares Zeichen (<see cref="RichText.IsEmpty"/>), der deutsche.
    /// </summary>
    public string RichTextIn(LanguageCode language)
    {
        var own = OwnTextIn(language);
        return RichText.IsEmpty(own) ? De : own;
    }
}
