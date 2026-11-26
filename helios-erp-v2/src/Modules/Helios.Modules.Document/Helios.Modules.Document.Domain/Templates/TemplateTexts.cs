using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Domain.Templates;

/// <summary>
/// Ein Text einer Druckvorlage in den vier Systemsprachen (Haupttext, Werbetext, Fusstext oder
/// Grussformel), je als formatierter Text.
/// </summary>
/// <remarks>
/// Im Altsystem trägt <c>tblTemplate</c> nur Textschlüssel (<c>intText1_tx_key</c> bis
/// <c>intText4_tx_key</c>); die Texte liegen je Sprache in <c>tblTextDetail</c>. Sie bleiben je
/// Sprache erhalten, weil das Dokument in der Sprache des Kunden gedruckt wird. Deutsch ist die
/// Hauptsprache; jede Sprache darf leer bleiben.
/// </remarks>
public readonly record struct TemplateTexts
{
    private readonly string? _de;
    private readonly string? _fr;
    private readonly string? _it;
    private readonly string? _en;

    public TemplateTexts(string? de, string? fr = null, string? it = null, string? en = null)
    {
        _de = de;
        _fr = fr;
        _it = it;
        _en = en;
    }

    /// <summary>Kein Text in keiner Sprache.</summary>
    public static TemplateTexts None => default;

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
    /// Der Text in der gewünschten Sprache; enthält er dort kein sichtbares Zeichen
    /// (<see cref="RichText.IsEmpty"/>), der deutsche Text.
    /// </summary>
    public string TextIn(LanguageCode language)
    {
        var own = OwnTextIn(language);
        return RichText.IsEmpty(own) ? De : own;
    }
}
