using System.Text;

namespace Helios.Shared.Domain.Text;

/// <summary>
/// Formatierter Text: ein HTML-Bruchstück mit festem, kleinem Vorrat an Elementen
/// (<c>p</c>, <c>br</c>, <c>strong</c>, <c>em</c>, <c>u</c>, <c>ul</c>, <c>ol</c>, <c>li</c>) ohne
/// jedes Attribut. Festlegung: <c>docs/druck/formatierte-texte.md</c>.
/// </summary>
/// <remarks>
/// Die Prüfung übernimmt nichts aus der Eingabe: Sie liest sie und schreibt das Ergebnis neu, nur
/// mit den erlaubten Marken und maskiertem Text. Das ist die Sperre gegen eingeschleustes HTML.
/// Keine der Methoden wirft eine Ausnahme, gleich welche Eingabe sie erhält.
/// </remarks>
public static class RichText
{
    /// <summary>Prüft und normalisiert nach Abschnitt 1 und 2 der Festlegung. <c>null</c> ergibt <c>""</c>.</summary>
    public static string Sanitize(string? html) =>
        string.IsNullOrEmpty(html) ? string.Empty : Read(html, linkAddresses: false).ToHtml();

    /// <summary>
    /// Reiner Text wird formatierter Text: je Zeile ein Absatz, Zeichen maskiert. Text ohne
    /// sichtbares Zeichen ergibt <c>""</c>; Leerzeilen am Ende entfallen.
    /// </summary>
    public static string FromPlainText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new RichTextBuilder();
        var start = 0;
        for (var index = 0; index <= text.Length; index++)
        {
            if (index < text.Length && text[index] != '\n' && text[index] != '\r')
            {
                continue;
            }

            builder.EnterBlock(RichTextSourceBlock.Paragraph);
            builder.Text(text.AsSpan(start, index - start));
            builder.LeaveBlock();
            if (index + 1 < text.Length && text[index] == '\r' && text[index + 1] == '\n')
            {
                index++;
            }

            start = index + 1;
        }

        return builder.ToHtml();
    }

    /// <summary>
    /// Formatierter Text wird reiner Text: Absatz und <c>br</c> werden Zeilenumbruch (<c>\n</c>),
    /// Einträge einer Aufzählung beginnen mit «• », die einer Nummerierung mit «1. »;
    /// Zeichenreferenzen sind aufgelöst.
    /// </summary>
    public static string ToPlainText(string? richText) =>
        string.IsNullOrEmpty(richText) ? string.Empty : Read(richText, linkAddresses: false).ToPlainText();

    /// <summary>Wahr, wenn kein sichtbares Zeichen enthalten ist.</summary>
    public static bool IsEmpty(string? richText) =>
        string.IsNullOrEmpty(richText) || Read(richText, linkAddresses: false).IsEmpty();

    /// <summary>
    /// Maskiert einen Wert (<c>&amp;</c>, <c>&lt;</c>, <c>&gt;</c>), damit er in einen formatierten
    /// Text eingesetzt werden kann.
    /// </summary>
    public static string Encode(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var result = new StringBuilder(value.Length + 16);
        RichTextBuilder.AppendEncoded(result, value);
        return result.ToString();
    }

    /// <summary>
    /// Lesemodell für die Ausgabe ausserhalb des Browsers (z. B. PDF-Druck). Die Eingabe wird
    /// zuerst wie in <see cref="Sanitize"/> geprüft. Je Absatz und je Eintrag einer Liste entsteht
    /// ein Block; der Text der Stücke ist entmaskiert. Leerer Text ergibt eine leere Liste.
    /// </summary>
    public static IReadOnlyList<RichTextBlock> Parse(string? richText) =>
        string.IsNullOrEmpty(richText) ? [] : Read(richText, linkAddresses: false).ToBlocks();

    /// <summary>
    /// Liest HTML aus dem Altsystem; die Adresse eines Links bleibt in Klammern hinter dem Linktext.
    /// </summary>
    internal static string SanitizeLegacyHtml(string html) => Read(html, linkAddresses: true).ToHtml();

    private static RichTextBuilder Read(string html, bool linkAddresses)
    {
        var builder = new RichTextBuilder();
        RichTextHtmlReader.Read(html, builder, linkAddresses);
        return builder;
    }
}
