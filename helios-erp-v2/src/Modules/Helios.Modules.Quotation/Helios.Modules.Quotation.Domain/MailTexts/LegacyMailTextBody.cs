using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Helios.Modules.Quotation.Domain.MailTexts;

/// <summary>Form, in der der Text eines Textblocks im Altsystem vorliegt.</summary>
public enum LegacyMailTextFormat
{
    /// <summary>Reiner Text.</summary>
    Plain,

    /// <summary>Rich Text Format (beginnt mit <c>{\rtf</c>).</summary>
    Rtf,

    /// <summary>HTML-Markup.</summary>
    Html,
}

/// <summary>Ergebnis der Umwandlung eines Textes des Altsystems.</summary>
/// <param name="Text">Reiner Text; Zeilenumbrüche sind <c>\n</c>.</param>
/// <param name="Format">Form der Quelle.</param>
/// <param name="LostFormatting">
/// Arten von Formatierung, die in der Quelle vorkamen und im reinen Text fehlen (z. B. «fett»).
/// Leer, wenn nichts Sichtbares verloren ging.
/// </param>
public sealed record LegacyMailTextConversion(string Text, LegacyMailTextFormat Format, IReadOnlyList<string> LostFormatting);

/// <summary>
/// Wandelt den Text eines Mailtextes des Altsystems (RTF aus einem RichTextBox-Feld) in reinen
/// Text und hält fest, welche Formatierung dabei verloren geht.
/// </summary>
/// <remarks>
/// <para>
/// Das Altsystem verschickte die Mail als HTML: Es wandelte das RTF mit einer Fremdkomponente
/// (<c>clsConverter.RtfToHtml</c>) und ersetzte danach die Platzhalter. Dieser Wandler liefert
/// reinen Text. Erhalten bleiben die Zeichen, die Absätze (als Zeilenumbruch), die Tabulatoren,
/// Aufzählungszeichen und die Adresse eines Links (in spitzen Klammern hinter dem Linktext).
/// Schrift, Farbe, Auszeichnung, Ausrichtung, Bilder und Tabellenraster gehen verloren und
/// werden in <see cref="LegacyMailTextConversion.LostFormatting"/> genannt.
/// </para>
/// <para>
/// Der Text der Mail selbst ist seit der Einführung der formatierten Texte kein reiner Text
/// mehr: Die Übernahme der Mailtexte wandelt ihn mit <c>Helios.Shared.Domain.Text.LegacyRtf</c>
/// und behält fett, kursiv, unterstrichen und Listen. Dieser Wandler bleibt für den Titel
/// (reiner Text) und für die Erkennung der Form der Quelle (<see cref="Detect"/>).
/// </para>
/// </remarks>
public static partial class LegacyMailTextBody
{
    // Zeichen 0x80 bis 0x9F der Windows-Codepage 1252; alle übrigen Bytes entsprechen Latin-1.
    private const string Windows1252High =
        "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F"
        + "\u0090‘’“”•–—˜™š›œ\u009DžŸ";

    /// <summary>Gruppen, deren Inhalt kein Text der Mail ist (Schrift- und Farbtabellen, Bilder usw.).</summary>
    private static readonly HashSet<string> SkippedDestinations = new(StringComparer.Ordinal)
    {
        "fonttbl", "colortbl", "stylesheet", "info", "pict", "object", "objdata", "header", "headerl", "headerr",
        "headerf", "footer", "footerl", "footerr", "footerf", "footnote", "generator", "listtable",
        "listoverridetable", "revtbl", "rsidtbl", "filetbl", "themedata", "colorschememapping", "datastore",
        "latentstyles", "xmlnstbl", "bkmkstart", "bkmkend", "template", "operator", "author",
    };

    /// <summary>Erkennt die Form eines Textes des Altsystems.</summary>
    public static LegacyMailTextFormat Detect(string? source)
    {
        var text = (source ?? string.Empty).TrimStart();
        if (text.StartsWith(@"{\rtf", StringComparison.Ordinal))
        {
            return LegacyMailTextFormat.Rtf;
        }

        return HtmlTagRegex().IsMatch(text) ? LegacyMailTextFormat.Html : LegacyMailTextFormat.Plain;
    }

    /// <summary>Liefert den reinen Text und die Arten der verlorenen Formatierung.</summary>
    public static LegacyMailTextConversion Convert(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return new LegacyMailTextConversion(string.Empty, LegacyMailTextFormat.Plain, []);
        }

        var format = Detect(source);
        var lost = new SortedSet<string>(StringComparer.Ordinal);
        var text = format switch
        {
            LegacyMailTextFormat.Rtf => FromRtf(source.TrimStart(), lost),
            LegacyMailTextFormat.Html => FromHtml(source, lost),
            _ => source,
        };

        return new LegacyMailTextConversion(Tidy(text), format, lost.ToList());
    }

    /// <summary>Liefert nur den reinen Text.</summary>
    public static string ToPlainText(string? source) => Convert(source).Text;

    private static string FromHtml(string html, SortedSet<string> lost)
    {
        if (HtmlFormattingRegex().IsMatch(html))
        {
            lost.Add("HTML-Auszeichnung");
        }

        var text = HtmlHiddenBlockRegex().Replace(html, string.Empty);
        text = text.Replace("\r", string.Empty, StringComparison.Ordinal).Replace('\n', ' ');
        text = HtmlLineBreakRegex().Replace(text, "\n");
        text = HtmlAnyTagRegex().Replace(text, string.Empty);
        return WebUtility.HtmlDecode(text);
    }

    private enum Destination
    {
        Text,
        Skip,
        FieldInstruction,
    }

    /// <summary>Zustand einer RTF-Gruppe; er gilt bis zur schliessenden Klammer.</summary>
    private readonly record struct RtfState(Destination Destination, int UnicodeSkip);

    /// <summary>Ein Feld (<c>\field</c>), meist ein Link: Anweisung und Beginn des sichtbaren Textes.</summary>
    private sealed class RtfField(int depth, int outputStart)
    {
        public int Depth { get; } = depth;

        public int OutputStart { get; } = outputStart;

        public StringBuilder Instruction { get; } = new();
    }

    private static string FromRtf(string rtf, SortedSet<string> lost)
    {
        var output = new StringBuilder(rtf.Length);
        var stack = new Stack<RtfState>();
        var fields = new Stack<RtfField>();
        var state = new RtfState(Destination.Text, UnicodeSkip: 1);
        var fontSizes = new HashSet<int>();

        // Nach \uN folgen Ersatzzeichen für Programme ohne Unicode; sie gehören nicht zum Text.
        var pendingSkip = 0;
        var index = 0;

        void Append(string text)
        {
            switch (state.Destination)
            {
                case Destination.Text:
                    output.Append(text);
                    break;
                case Destination.FieldInstruction when fields.Count > 0:
                    fields.Peek().Instruction.Append(text);
                    break;
                default:
                    break;
            }
        }

        void Emit(char character)
        {
            if (pendingSkip > 0)
            {
                pendingSkip--;
            }
            else
            {
                Append(character.ToString());
            }
        }

        void EmitAlways(string text)
        {
            pendingSkip = 0;
            Append(text);
        }

        void CloseFields()
        {
            // Ein Feld endet mit der Gruppe, in der es begonnen hat.
            while (fields.Count > 0 && stack.Count < fields.Peek().Depth)
            {
                var field = fields.Pop();
                var link = HyperlinkRegex().Match(field.Instruction.ToString());
                if (!link.Success || state.Destination != Destination.Text)
                {
                    continue;
                }

                var address = link.Groups[1].Value.Trim();
                var shown = output.ToString(field.OutputStart, output.Length - field.OutputStart);
                var bare = address.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? address[7..] : address;
                if (address.Length > 0 && !shown.Contains(bare, StringComparison.OrdinalIgnoreCase))
                {
                    // Der sichtbare Text nennt die Adresse nicht: Sie bleibt hinter dem Text erhalten.
                    output.Append(" <").Append(address).Append('>');
                    lost.Add("Link (Adresse steht hinter dem Text)");
                }
            }
        }

        while (index < rtf.Length)
        {
            var current = rtf[index];
            switch (current)
            {
                case '{':
                    stack.Push(state);
                    pendingSkip = 0;
                    index++;
                    break;

                case '}':
                    if (stack.Count > 0)
                    {
                        state = stack.Pop();
                    }

                    pendingSkip = 0;
                    index++;
                    CloseFields();
                    break;

                case '\r' or '\n' or '\0':
                    // Zeilenumbrüche der Datei selbst haben in RTF keine Bedeutung.
                    index++;
                    break;

                case '\\':
                    index++;
                    if (index >= rtf.Length)
                    {
                        break;
                    }

                    var next = rtf[index];
                    if (!char.IsAsciiLetter(next))
                    {
                        index++;
                        switch (next)
                        {
                            case '\\' or '{' or '}':
                                Emit(next);
                                break;
                            case '\'':
                                if (index + 1 < rtf.Length
                                    && byte.TryParse(rtf.AsSpan(index, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                                {
                                    index += 2;
                                    Emit(DecodeWindows1252(code));
                                }

                                break;
                            case '*':
                                // «Ignorierbares Ziel»: Angaben für Programme, die sie kennen; kein Text.
                                // Die Anweisung eines Feldes folgt als Steuerwort und hebt das wieder auf.
                                state = state with { Destination = Destination.Skip };
                                break;
                            case '~':
                                Emit(' ');
                                break;
                            case '_':
                                Emit('-');
                                break;
                            case '\r' or '\n':
                                EmitAlways("\n");
                                break;
                            default:
                                break;
                        }

                        break;
                    }

                    var wordStart = index;
                    while (index < rtf.Length && char.IsAsciiLetter(rtf[index]))
                    {
                        index++;
                    }

                    var word = rtf[wordStart..index];
                    var numberStart = index;
                    if (index < rtf.Length && rtf[index] == '-')
                    {
                        index++;
                    }

                    while (index < rtf.Length && char.IsAsciiDigit(rtf[index]))
                    {
                        index++;
                    }

                    int? parameter = int.TryParse(rtf.AsSpan(numberStart, index - numberStart), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
                        ? number
                        : null;
                    if (parameter is null)
                    {
                        // Ein einzelnes Minuszeichen gehört nicht zum Steuerwort.
                        index = numberStart;
                    }

                    // Ein Leerzeichen nach dem Steuerwort ist dessen Abschluss und kein Text.
                    if (index < rtf.Length && rtf[index] == ' ')
                    {
                        index++;
                    }

                    if (word == "pict")
                    {
                        lost.Add("Bild");
                    }

                    if (SkippedDestinations.Contains(word))
                    {
                        state = state with { Destination = Destination.Skip };
                        break;
                    }

                    var visible = state.Destination == Destination.Text;
                    switch (word)
                    {
                        case "field":
                            // Tiefe der Gruppe, die das Feld umschliesst.
                            fields.Push(new RtfField(stack.Count, output.Length));
                            break;
                        case "fldinst":
                            state = state with { Destination = fields.Count > 0 ? Destination.FieldInstruction : Destination.Skip };
                            break;
                        case "par" or "line" or "sect" or "page" or "row":
                            EmitAlways("\n");
                            break;
                        case "tab" or "cell":
                            EmitAlways("\t");
                            break;
                        case "emdash":
                            EmitAlways("—");
                            break;
                        case "endash":
                            EmitAlways("–");
                            break;
                        case "lquote":
                            EmitAlways("‘");
                            break;
                        case "rquote":
                            EmitAlways("’");
                            break;
                        case "ldblquote":
                            EmitAlways("“");
                            break;
                        case "rdblquote":
                            EmitAlways("”");
                            break;
                        case "bullet":
                            EmitAlways("•");
                            break;
                        case "emspace" or "enspace" or "qmspace":
                            EmitAlways(" ");
                            break;
                        case "uc":
                            state = state with { UnicodeSkip = Math.Max(parameter ?? 1, 0) };
                            break;
                        case "u" when parameter is { } unicode:
                            // RTF schreibt Zeichen über 32767 als negative Zahl.
                            EmitAlways(((char)(unicode < 0 ? unicode + 65536 : unicode)).ToString());
                            pendingSkip = state.UnicodeSkip;
                            break;
                        case "bin" when parameter is > 0:
                            index = Math.Min(rtf.Length, index + parameter.Value);
                            break;
                        case "b" when visible && parameter != 0:
                            lost.Add("fett");
                            break;
                        case "i" when visible && parameter != 0:
                            lost.Add("kursiv");
                            break;
                        case "ul" or "uldb" or "ulw" when visible && parameter != 0:
                            lost.Add("unterstrichen");
                            break;
                        case "strike" when visible && parameter != 0:
                            lost.Add("durchgestrichen");
                            break;
                        case "cf" when visible && parameter is > 0:
                            lost.Add("Schriftfarbe");
                            break;
                        case "highlight" or "cb" when visible && parameter is > 0:
                            lost.Add("Hintergrundfarbe");
                            break;
                        case "qc" or "qr" or "qj" when visible:
                            lost.Add("Ausrichtung");
                            break;
                        case "trowd" when visible:
                            lost.Add("Tabelle");
                            break;
                        case "fs" when visible && parameter is { } size:
                            fontSizes.Add(size);
                            break;
                        default:
                            break;
                    }

                    break;

                default:
                    Emit(current);
                    index++;
                    break;
            }
        }

        if (fontSizes.Count > 1)
        {
            lost.Add("Schriftgrösse");
        }

        return output.ToString();
    }

    private static char DecodeWindows1252(byte code) =>
        code is >= 0x80 and <= 0x9F ? Windows1252High[code - 0x80] : (char)code;

    private static string Tidy(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var builder = new StringBuilder(text.Length);
        foreach (var line in lines)
        {
            foreach (var character in line.TrimEnd())
            {
                if (character == '\t' || !char.IsControl(character))
                {
                    builder.Append(character);
                }
            }

            builder.Append('\n');
        }

        return builder.ToString().Trim();
    }

    [GeneratedRegex(
        @"<\s*/?\s*(html|head|body|p|div|br|span|b|i|u|font|ul|ol|li|table|tr|td|th|h[1-6]|a|strong|em|img|script|style)\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(
        @"<\s*(b|i|u|font|strong|em|img|table|a|h[1-6]|ul|ol)\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000)]
    private static partial Regex HtmlFormattingRegex();

    [GeneratedRegex(
        @"<\s*(script|style|head)\b[^>]*>.*?<\s*/\s*\1\s*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline,
        matchTimeoutMilliseconds: 2000)]
    private static partial Regex HtmlHiddenBlockRegex();

    [GeneratedRegex(
        @"<\s*br\b[^>]*>|<\s*/\s*(p|div|li|tr|h[1-6])\s*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000)]
    private static partial Regex HtmlLineBreakRegex();

    [GeneratedRegex(@"<[^>]*>", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex HtmlAnyTagRegex();

    [GeneratedRegex(@"HYPERLINK\s+""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex HyperlinkRegex();
}
