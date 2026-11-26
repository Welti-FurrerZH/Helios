using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Item.Domain.Items;

/// <summary>
/// Ein Text eines Artikels in den vier Systemsprachen: seine Bezeichnung oder seine Beschreibung.
/// </summary>
/// <remarks>
/// Im Altsystem trägt <c>tblItem</c> nur Textschlüssel (<c>intText1_tx_key</c>,
/// <c>intText2_tx_key</c>); die Texte liegen je Sprache in <c>tblTextDetail</c>. Sie bleiben je
/// Sprache erhalten, weil Offerten und Rechnungen in der Sprache des Kunden gedruckt werden
/// (Entscheid C-025). Deutsch ist die Hauptsprache; die übrigen Sprachen dürfen leer bleiben,
/// dann gilt beim Lesen der deutsche Text.
/// </remarks>
public readonly record struct ItemTranslations
{
    private readonly string? _de;
    private readonly string? _fr;
    private readonly string? _it;
    private readonly string? _en;

    public ItemTranslations(string? de, string? fr = null, string? it = null, string? en = null)
    {
        _de = de;
        _fr = fr;
        _it = it;
        _en = en;
    }

    /// <summary>Kein Text in keiner Sprache.</summary>
    public static ItemTranslations None => default;

    public string De => _de ?? string.Empty;

    public string Fr => _fr ?? string.Empty;

    public string It => _it ?? string.Empty;

    public string En => _en ?? string.Empty;

    /// <summary>Der in genau dieser Sprache erfasste Text, ohne Rückgriff auf Deutsch.</summary>
    public string OwnTextIn(LanguageCode language) => language.Value switch
    {
        "fr" => Fr,
        "it" => It,
        "en" => En,
        _ => De,
    };

    /// <summary>Der Text in der gewünschten Sprache; ist dort nichts erfasst, der deutsche Text.</summary>
    public string TextIn(LanguageCode language)
    {
        var own = OwnTextIn(language);
        return own.Length > 0 ? own : De;
    }

    /// <summary>
    /// Ob <see cref="TextIn"/> ohne Rückgriff auskommt: In der Sprache ist ein eigener Text
    /// erfasst, oder es gibt auch auf Deutsch keinen. Für Deutsch gilt das immer.
    /// </summary>
    public bool IsTranslatedIn(LanguageCode language) => OwnTextIn(language).Length > 0 || De.Length == 0;
}
