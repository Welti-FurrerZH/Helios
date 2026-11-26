using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Helios.Modules.SystemAdmin.Domain.Notices;

/// <summary>Form, in der ein Text des Altsystems vorliegt.</summary>
public enum LegacyTextFormat
{
    /// <summary>Reiner Text.</summary>
    Plain,

    /// <summary>Rich Text Format (beginnt mit <c>{\rtf</c>).</summary>
    Rtf,

    /// <summary>HTML-Markup.</summary>
    Html,
}

/// <summary>
/// Wandelt den Text einer Mitteilung des Altsystems in reinen Text.
/// </summary>
/// <remarks>
/// Das Altsystem erfasste den Text in einem RichTextBox-Feld (RTF) und wandelte ihn zur Anzeige
/// in HTML. Mitteilungen werden hier ausschliesslich als reiner Text gespeichert und gezeigt;
/// die Datenübernahme entfernt deshalb jede Formatierung. Erhalten bleiben die Zeichen, die
/// Absätze (als Zeilenumbruch) und die Tabulatoren; Schrift, Farbe, Bilder und Tabellenraster
/// gehen verloren.
/// </remarks>
public static class LegacyNoticeText
{
    // Zeichen 0x80 bis 0x9F der Windows-Codepage 1252; alle übrigen Bytes entsprechen Latin-1.
    private const string Windows1252High =
        "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F"
        + "\u0090‘’“”•–—˜™š›œ\u009DžŸ";

    /// <summary>Gruppen, deren Inhalt kein Text der Mitteilung ist (Schrift- und Farbtabellen, Bilder usw.).</summary>
    private static readonly HashSet<string> SkippedDestinations = new(StringComparer.Ordinal)
    {
        "fonttbl", "colortbl", "stylesheet", "info", "pict", "object", "objdata", "header", "headerl", "headerr",
        "headerf", "footer", "footerl", "footerr", "footerf", "footnote", "generator", "listtable",
        "listoverridetable", "revtbl", "rsidtbl", "filetbl", "themedata", "colorschememapping", "datastore",
        "latentstyles", "xmlnstbl", "fldinst", "bkmkstart", "bkmkend", "template", "operator", "author",
    };

    private static readonly Regex HtmlTag = new(
        @"<\s*/?\s*(html|head|body|p|div|br|span|b|i|u|font|ul|ol|li|table|tr|td|th|h[1-6]|a|strong|em|img|script|style)\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    private static readonly Regex HtmlHiddenBlock = new(
        @"<\s*(script|style|head)\b[^>]*>.*?<\s*/\s*\1\s*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline,
        TimeSpan.FromSeconds(2));

    private static readonly Regex HtmlLineBreak = new(
        @"<\s*br\b[^>]*>|<\s*/\s*(p|div|li|tr|h[1-6])\s*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    private static readonly Regex HtmlAnyTag = new(
        @"<[^>]*>",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    /// <summary>Erkennt die Form eines Textes des Altsystems.</summary>
    public static LegacyTextFormat Detect(string? source)
    {
        var text = (source ?? string.Empty).TrimStart();
        if (text.StartsWith(@"{\rtf", StringComparison.Ordinal))
        {
            return LegacyTextFormat.Rtf;
        }

        return HtmlTag.IsMatch(text) ? LegacyTextFormat.Html : LegacyTextFormat.Plain;
    }

    /// <summary>
    /// Liefert den reinen Text: RTF und HTML werden entfernt, Zeilenumbrüche sind <c>\n</c>,
    /// Leerraum am Zeilenende sowie am Anfang und Ende des Textes entfällt.
    /// </summary>
    public static string ToPlainText(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return string.Empty;
        }

        var text = Detect(source) switch
        {
            LegacyTextFormat.Rtf => FromRtf(source.TrimStart()),
            LegacyTextFormat.Html => FromHtml(source),
            _ => source,
        };

        return Tidy(text);
    }

    private static string FromHtml(string html)
    {
        var text = HtmlHiddenBlock.Replace(html, string.Empty);
        text = text.Replace("\r", string.Empty, StringComparison.Ordinal).Replace('\n', ' ');
        text = HtmlLineBreak.Replace(text, "\n");
        text = HtmlAnyTag.Replace(text, string.Empty);
        return WebUtility.HtmlDecode(text);
    }

    /// <summary>Zustand einer RTF-Gruppe; er gilt bis zur schliessenden Klammer.</summary>
    private readonly record struct RtfState(bool Skip, int UnicodeSkip);

    private static string FromRtf(string rtf)
    {
        var output = new StringBuilder(rtf.Length);
        var stack = new Stack<RtfState>();
        var state = new RtfState(Skip: false, UnicodeSkip: 1);

        // Nach \uN folgen Ersatzzeichen für Programme ohne Unicode; sie gehören nicht zum Text.
        var pendingSkip = 0;
        var index = 0;

        void Emit(char character)
        {
            if (pendingSkip > 0)
            {
                pendingSkip--;
            }
            else if (!state.Skip)
            {
                output.Append(character);
            }
        }

        void EmitAlways(string text)
        {
            pendingSkip = 0;
            if (!state.Skip)
            {
                output.Append(text);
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
                                state = state with { Skip = true };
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

                    if (SkippedDestinations.Contains(word))
                    {
                        state = state with { Skip = true };
                        break;
                    }

                    switch (word)
                    {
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
}
