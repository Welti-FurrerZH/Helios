namespace Helios.Shared.Printing;

/// <summary>Feste Texte des Drucks in der Sprache des Dokuments.</summary>
/// <param name="Language">Sprachkürzel, wie es ins PDF geschrieben wird: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
/// <param name="PageWord">Text vor der Seitenzahl, z. B. <c>Seite</c>.</param>
/// <param name="OfWord">Text zwischen Seitenzahl und Anzahl Seiten, z. B. <c>von</c>.</param>
internal sealed record PrintLabels(string Language, string PageWord, string OfWord)
{
    private static readonly PrintLabels German = new("de", "Seite", "von");
    private static readonly PrintLabels French = new("fr", "Page", "sur");
    private static readonly PrintLabels Italian = new("it", "Pagina", "di");
    private static readonly PrintLabels English = new("en", "Page", "of");

    /// <summary>
    /// Die Texte zu einer Sprache. Massgebend sind die ersten zwei Buchstaben (<c>fr-CH</c> ist
    /// <c>fr</c>); eine unbekannte oder leere Sprache ergibt Deutsch.
    /// </summary>
    public static PrintLabels For(string? language)
    {
        var code = (language ?? string.Empty).Trim();
        if (code.Length > 2 && (code[2] == '-' || code[2] == '_'))
        {
            code = code[..2];
        }

        return code.ToLowerInvariant() switch
        {
            "fr" => French,
            "it" => Italian,
            "en" => English,
            _ => German,
        };
    }

    /// <summary>«Seite 2 von 5» mit festen Zahlen; für Tests und Beschriftungen.</summary>
    public string PageOf(int page, int pages) => $"{PageWord} {page} {OfWord} {pages}";
}
