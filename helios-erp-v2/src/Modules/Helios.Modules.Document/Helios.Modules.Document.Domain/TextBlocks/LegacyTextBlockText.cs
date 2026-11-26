using System.Globalization;
using System.Text;

namespace Helios.Modules.Document.Domain.TextBlocks;

/// <summary>
/// Wandelt einen Text der Textblockverwaltung des Altsystems in reinen Text.
/// </summary>
/// <remarks>
/// <para>
/// Das Altsystem erfasste den Text eines Textblocks in einem RichTextBox-Feld und speicherte
/// ihn als RTF (<c>TextBlock.resolved.xml</c>: <c>rtxText</c>, Bindung <c>'Rtf'</c>). Dieser
/// Wandler dient den Feldern, die reiner Text bleiben (Name einer Gruppe, Titel eines
/// Textblocks, Bezeichnungen anderer Masken): Er entfernt jede Formatierung. Erhalten bleiben
/// die Zeichen, die Absätze (als Zeilenumbruch) und die Tabulatoren; Schrift, Schriftgrad,
/// Fett/Kursiv/Unterstrichen, Farbe, Ausrichtung, Einzüge, Aufzählungszeichen der
/// Listenformatierung, Bilder und Tabellenraster gehen verloren.
/// </para>
/// <para>
/// Der Text eines Textblocks und die Texte einer Druckvorlage sind formatierter Text; sie
/// wandelt die Datenübernahme mit <c>Helios.Shared.Domain.Text.LegacyRtf.ToRichText</c>.
/// </para>
/// <para>
/// Ein Text, der nicht mit <c>{\rtf</c> beginnt, gilt als reiner Text und bleibt bis auf
/// Zeilenenden und Leerraum am Rand unverändert.
/// </para>
/// </remarks>
public static class LegacyTextBlockText
{
    // Zeichen 0x80 bis 0x9F der Windows-Codepage 1252; alle übrigen Bytes entsprechen Latin-1.
    private const string Windows1252High =
        "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F"
        + "\u0090‘’“”•–—˜™š›œ\u009DžŸ";

    /// <summary>Gruppen, deren Inhalt kein Text ist (Schrift- und Farbtabellen, Bilder usw.).</summary>
    private static readonly HashSet<string> SkippedDestinations = new(StringComparer.Ordinal)
    {
        "fonttbl", "colortbl", "stylesheet", "info", "pict", "object", "objdata", "header", "headerl", "headerr",
        "headerf", "footer", "footerl", "footerr", "footerf", "footnote", "generator", "listtable",
        "listoverridetable", "revtbl", "rsidtbl", "filetbl", "themedata", "colorschememapping", "datastore",
        "latentstyles", "xmlnstbl", "fldinst", "bkmkstart", "bkmkend", "template", "operator", "author",
    };

    /// <summary>Der Text liegt als RTF vor (beginnt mit <c>{\rtf</c>).</summary>
    public static bool IsRtf(string? source) =>
        (source ?? string.Empty).TrimStart().StartsWith(@"{\rtf", StringComparison.Ordinal);

    /// <summary>
    /// Liefert den reinen Text: RTF wird entfernt, Zeilenumbrüche sind <c>\n</c>, Leerraum am
    /// Zeilenende sowie am Anfang und Ende des Textes entfällt.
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

                    if (char.IsAsciiLetter(rtf[index]))
                    {
                        index = ControlWord(rtf, index, output, ref state, ref pendingSkip);
                    }
                    else
                    {
                        index = ControlSymbol(rtf, index, output, ref state, ref pendingSkip);
                    }

                    break;

                default:
                    Emit(output, state, ref pendingSkip, current);
                    index++;
                    break;
            }
        }

        return output.ToString();
    }

    /// <summary>Ein Zeichen des Textes; als Ersatzzeichen nach <c>\uN</c> entfällt es.</summary>
    private static void Emit(StringBuilder output, RtfState state, ref int pendingSkip, char character)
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

    /// <summary>Text, den ein Steuerwort selbst bedeutet (Absatz, Tabulator, Sonderzeichen).</summary>
    private static void EmitAlways(StringBuilder output, RtfState state, ref int pendingSkip, string text)
    {
        pendingSkip = 0;
        if (!state.Skip)
        {
            output.Append(text);
        }
    }

    /// <summary>Verarbeitet ein Steuerzeichen (<c>\'hh</c>, <c>\~</c>, <c>\{</c> usw.) ab <paramref name="index"/>.</summary>
    private static int ControlSymbol(string rtf, int index, StringBuilder output, ref RtfState state, ref int pendingSkip)
    {
        var symbol = rtf[index];
        index++;
        switch (symbol)
        {
            case '\\' or '{' or '}':
                Emit(output, state, ref pendingSkip, symbol);
                break;
            case '\'':
                if (index + 1 < rtf.Length
                    && byte.TryParse(rtf.AsSpan(index, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                {
                    index += 2;
                    Emit(output, state, ref pendingSkip, DecodeWindows1252(code));
                }

                break;
            case '*':
                // «Ignorierbares Ziel»: Angaben für Programme, die sie kennen; kein Text.
                state = state with { Skip = true };
                break;
            case '~':
                Emit(output, state, ref pendingSkip, ' ');
                break;
            case '_':
                Emit(output, state, ref pendingSkip, '-');
                break;
            case '\r' or '\n':
                EmitAlways(output, state, ref pendingSkip, "\n");
                break;
            default:
                break;
        }

        return index;
    }

    /// <summary>Verarbeitet ein Steuerwort (<c>\par</c>, <c>\u8364</c> usw.) ab <paramref name="index"/>.</summary>
    private static int ControlWord(string rtf, int index, StringBuilder output, ref RtfState state, ref int pendingSkip)
    {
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
            return index;
        }

        switch (word)
        {
            case "par" or "line" or "sect" or "page" or "row":
                EmitAlways(output, state, ref pendingSkip, "\n");
                break;
            case "tab" or "cell":
                EmitAlways(output, state, ref pendingSkip, "\t");
                break;
            case "emdash":
                EmitAlways(output, state, ref pendingSkip, "—");
                break;
            case "endash":
                EmitAlways(output, state, ref pendingSkip, "–");
                break;
            case "lquote":
                EmitAlways(output, state, ref pendingSkip, "‘");
                break;
            case "rquote":
                EmitAlways(output, state, ref pendingSkip, "’");
                break;
            case "ldblquote":
                EmitAlways(output, state, ref pendingSkip, "“");
                break;
            case "rdblquote":
                EmitAlways(output, state, ref pendingSkip, "”");
                break;
            case "bullet":
                EmitAlways(output, state, ref pendingSkip, "•");
                break;
            case "emspace" or "enspace" or "qmspace":
                EmitAlways(output, state, ref pendingSkip, " ");
                break;
            case "uc":
                state = state with { UnicodeSkip = Math.Max(parameter ?? 1, 0) };
                break;
            case "u" when parameter is { } unicode:
                // RTF schreibt Zeichen über 32767 als negative Zahl.
                EmitAlways(output, state, ref pendingSkip, ((char)(unicode < 0 ? unicode + 65536 : unicode)).ToString());
                pendingSkip = state.UnicodeSkip;
                break;
            case "bin" when parameter is > 0:
                index = Math.Min(rtf.Length, index + parameter.Value);
                break;
            default:
                break;
        }

        return index;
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
