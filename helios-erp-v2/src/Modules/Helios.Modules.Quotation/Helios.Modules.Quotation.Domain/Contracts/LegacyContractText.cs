using System.Globalization;
using System.Text;

namespace Helios.Modules.Quotation.Domain.Contracts;

/// <summary>
/// Wandelt einen Text des Altsystems (RTF aus einem RichTextBox-Feld) in reinen Text.
/// </summary>
/// <remarks>
/// <para>
/// Das Altsystem erfasste den Vertragstext in einem RichTextBox-Feld und speicherte RTF
/// (Context <c>Contract</c>, Feld <c>rtxText</c>, Bindung <c>Rtf</c>). Erhalten bleiben die
/// Zeichen, die Absätze (als Zeilenumbruch) und die Tabulatoren; Schrift, Fett- und Kursivdruck,
/// Farbe, Einzüge, Bilder und Tabellenraster gehen verloren.
/// </para>
/// <para>
/// Der Vertragstext selbst ist seit der Einführung der formatierten Texte kein reiner Text mehr:
/// Die Übernahme der Verträge wandelt ihn mit <c>Helios.Shared.Domain.Text.LegacyRtf</c> und
/// behält fett, kursiv, unterstrichen und Listen. Dieser Wandler bleibt für alle Felder, die
/// reiner Text sind (der Titel eines Textblocks und die Texte anderer Übernahmen).
/// </para>
/// </remarks>
public static class LegacyContractText
{
    // Zeichen 0x80 bis 0x9F der Windows-Codepage 1252; alle übrigen Bytes entsprechen Latin-1.
    private const string Windows1252High =
        "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F"
        + "\u0090‘’“”•–—˜™š›œ\u009DžŸ";

    /// <summary>Gruppen, deren Inhalt kein Vertragstext ist (Schrift- und Farbtabellen, Bilder usw.).</summary>
    private static readonly HashSet<string> SkippedDestinations = new(StringComparer.Ordinal)
    {
        "fonttbl", "colortbl", "stylesheet", "info", "pict", "object", "objdata", "header", "headerl", "headerr",
        "headerf", "footer", "footerl", "footerr", "footerf", "footnote", "generator", "listtable",
        "listoverridetable", "revtbl", "rsidtbl", "filetbl", "themedata", "colorschememapping", "datastore",
        "latentstyles", "xmlnstbl", "fldinst", "bkmkstart", "bkmkend", "template", "operator", "author",
    };

    /// <summary>Gibt an, ob der Text des Altsystems RTF ist (beginnt mit <c>{\rtf</c>).</summary>
    public static bool IsRtf(string? source) =>
        (source ?? string.Empty).TrimStart().StartsWith(@"{\rtf", StringComparison.Ordinal);

    /// <summary>
    /// Liefert den reinen Text: RTF wird entfernt, Zeilenumbrüche sind <c>\n</c>, Leerraum am
    /// Zeilenende sowie am Anfang und Ende des Textes entfällt. Text, der kein RTF ist, bleibt
    /// bis auf diese Bereinigung unverändert.
    /// </summary>
    public static string ToPlainText(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return string.Empty;
        }

        return Tidy(IsRtf(source) ? FromRtf(source.TrimStart()) : source);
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

                    int? parameter = int.TryParse(
                        rtf.AsSpan(numberStart, index - numberStart),
                        NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture,
                        out var number)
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
