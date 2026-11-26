using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;

namespace Helios.Shared.Printing.Tests;

/// <summary>
/// Liest ein erzeugtes PDF mit PDFsharp wieder ein und holt den Text je Seite heraus. Der Text
/// steht im PDF als Glyphennummern; die Tabelle <c>ToUnicode</c> jeder Schrift führt zurück zu
/// den Zeichen.
/// </summary>
internal sealed partial class PdfProbe : IDisposable
{
    /// <summary>Die Zeichen 0x80 bis 0x9F in WinAnsi; nicht belegte Stellen bleiben, wie sie sind.</summary>
    private static readonly char[] WinAnsiHigh =
    [
        '\x20AC', '\x0081', '\x201A', '\x0192', '\x201E', '\x2026', '\x2020', '\x2021',
        '\x02C6', '\x2030', '\x0160', '\x2039', '\x0152', '\x008D', '\x017D', '\x008F',
        '\x0090', '\x2018', '\x2019', '\x201C', '\x201D', '\x2022', '\x2013', '\x2014',
        '\x02DC', '\x2122', '\x0161', '\x203A', '\x0153', '\x009D', '\x017E', '\x0178',
    ];

    private readonly MemoryStream _stream;

    public PdfProbe(byte[] content)
    {
        _stream = new MemoryStream(content, writable: false);
        Document = PdfReader.Open(_stream, PdfDocumentOpenMode.Import);
    }

    public PdfDocument Document { get; }

    public int PageCount => Document.PageCount;

    /// <summary>Der Text einer Seite (ab 1) in der Reihenfolge der Ausgabe, ohne jeden Leerraum.</summary>
    public string PageText(int pageNumber) => Compact(RawPageText(pageNumber));

    /// <summary>Der Text aller Seiten, ohne jeden Leerraum.</summary>
    public string AllText()
    {
        var text = new StringBuilder();
        for (var page = 1; page <= PageCount; page++)
        {
            text.Append(PageText(page));
        }

        return text.ToString();
    }

    /// <summary>Entfernt jeden Leerraum: Das PDF setzt Wörter einzeln, Leerzeichen stehen nicht verlässlich darin.</summary>
    public static string Compact(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (!char.IsWhiteSpace(character))
            {
                result.Append(character);
            }
        }

        return result.ToString();
    }

    /// <summary>Wie oft ein Text (ohne Leerraum verglichen) auf einer Seite vorkommt.</summary>
    public int CountOnPage(int pageNumber, string text)
    {
        var page = PageText(pageNumber);
        var needle = Compact(text);
        var count = 0;
        for (var index = page.IndexOf(needle, StringComparison.Ordinal); index >= 0; index = page.IndexOf(needle, index + needle.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>Namen der eingebetteten Schriften einer Seite (<c>BaseFont</c>, mit Kürzel der Teilmenge).</summary>
    public IReadOnlyList<string> FontNames(int pageNumber)
    {
        var names = new List<string>();
        var fonts = Document.Pages[pageNumber - 1].Resources.Elements.GetDictionary("/Font");
        if (fonts is null)
        {
            return names;
        }

        foreach (var key in fonts.Elements.Keys)
        {
            var font = fonts.Elements.GetDictionary(key);
            var name = font?.Elements.GetName("/BaseFont");
            if (!string.IsNullOrEmpty(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>Anzahl Bilder in den Ressourcen einer Seite.</summary>
    public int ImageCount(int pageNumber)
    {
        var objects = Document.Pages[pageNumber - 1].Resources.Elements.GetDictionary("/XObject");
        if (objects is null)
        {
            return 0;
        }

        var count = 0;
        foreach (var key in objects.Elements.Keys)
        {
            if (objects.Elements.GetDictionary(key)?.Elements.GetName("/Subtype") == "/Image")
            {
                count++;
            }
        }

        return count;
    }

    public void Dispose()
    {
        Document.Dispose();
        _stream.Dispose();
    }

    private string RawPageText(int pageNumber)
    {
        var page = Document.Pages[pageNumber - 1];
        var maps = new Dictionary<string, Dictionary<int, string>>(StringComparer.Ordinal);
        var fonts = page.Resources.Elements.GetDictionary("/Font");
        if (fonts is not null)
        {
            foreach (var key in fonts.Elements.Keys)
            {
                var toUnicode = fonts.Elements.GetDictionary(key)?.Elements.GetDictionary("/ToUnicode");
                if (toUnicode?.Stream is { } stream)
                {
                    maps[key] = ParseToUnicode(Encoding.Latin1.GetString(stream.UnfilteredValue));
                }
            }
        }

        var text = new StringBuilder();
        Dictionary<int, string>? current = null;
        Collect(ContentReader.ReadContent(page), maps, ref current, text);
        return text.ToString();
    }

    private static void Collect(
        CSequence sequence,
        Dictionary<string, Dictionary<int, string>> maps,
        ref Dictionary<int, string>? current,
        StringBuilder text)
    {
        foreach (var item in sequence)
        {
            if (item is not COperator op)
            {
                continue;
            }

            switch (op.OpCode.OpCodeName)
            {
                case OpCodeName.Tf:
                    current = op.Operands.Count > 0 && op.Operands[0] is CName name && maps.TryGetValue(name.Name, out var map)
                        ? map
                        : null;
                    break;
                case OpCodeName.Tj:
                case OpCodeName.QuoteSingle:
                case OpCodeName.QuoteDouble:
                    foreach (var operand in op.Operands)
                    {
                        if (operand is CString single)
                        {
                            Decode(single.Value, current, text);
                        }
                    }

                    text.Append(' ');
                    break;
                case OpCodeName.TJ:
                    foreach (var operand in op.Operands)
                    {
                        if (operand is not CArray array)
                        {
                            continue;
                        }

                        foreach (var element in array)
                        {
                            if (element is CString part)
                            {
                                Decode(part.Value, current, text);
                            }
                        }
                    }

                    text.Append(' ');
                    break;
            }
        }
    }

    private static void Decode(string raw, Dictionary<int, string>? map, StringBuilder text)
    {
        if (map is null)
        {
            // Schrift ohne ToUnicode: ein Byte je Zeichen in WinAnsi (Windows-1252). Von Latin-1
            // weicht nur der Bereich 0x80 bis 0x9F ab.
            foreach (var character in raw)
            {
                text.Append(character is >= '\x0080' and <= '\x009F' ? WinAnsiHigh[character - 0x80] : character);
            }

            return;
        }

        // Zwei Bytes je Glyphe (Identity-H).
        for (var index = 0; index + 1 < raw.Length; index += 2)
        {
            var glyph = (raw[index] << 8) | raw[index + 1];
            text.Append(map.TryGetValue(glyph, out var characters) ? characters : "\xFFFD");
        }
    }

    private static Dictionary<int, string> ParseToUnicode(string cmap)
    {
        var map = new Dictionary<int, string>();
        foreach (Match block in BfCharBlock().Matches(cmap))
        {
            foreach (Match pair in HexPair().Matches(block.Groups[1].Value))
            {
                map[Hex(pair.Groups[1].Value)] = HexText(pair.Groups[2].Value);
            }
        }

        foreach (Match block in BfRangeBlock().Matches(cmap))
        {
            foreach (Match range in HexTriple().Matches(block.Groups[1].Value))
            {
                var first = Hex(range.Groups[1].Value);
                var last = Hex(range.Groups[2].Value);
                var start = Hex(range.Groups[3].Value);
                for (var glyph = first; glyph <= last; glyph++)
                {
                    map[glyph] = char.ConvertFromUtf32(start + (glyph - first));
                }
            }
        }

        return map;
    }

    private static int Hex(string hex) => int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static string HexText(string hex)
    {
        var bytes = Convert.FromHexString(hex.Length % 2 == 0 ? hex : "0" + hex);
        return Encoding.BigEndianUnicode.GetString(bytes);
    }

    [GeneratedRegex(@"beginbfchar(.*?)endbfchar", RegexOptions.Singleline)]
    private static partial Regex BfCharBlock();

    [GeneratedRegex(@"beginbfrange(.*?)endbfrange", RegexOptions.Singleline)]
    private static partial Regex BfRangeBlock();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>")]
    private static partial Regex HexPair();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>")]
    private static partial Regex HexTriple();
}
