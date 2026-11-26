using System.Globalization;
using System.Text;

namespace Helios.Shared.Domain.Text;

/// <summary>Ergebnis der Umwandlung eines Textes aus dem Altsystem.</summary>
/// <param name="RichText">Formatierter Text nach <c>docs/druck/formatierte-texte.md</c>, Abschnitt 1.</param>
/// <param name="WasRtf">Die Quelle war RTF.</param>
/// <param name="LostFormatting">
/// Arten von Formatierung, die in der Quelle vorkamen und im Ergebnis fehlen, z. B. «Schriftfarbe»,
/// «Schriftart», «Schriftgrösse», «Ausrichtung», «Tabelle», «Bild». Sortiert, ohne Doppelte.
/// </param>
/// <param name="HadPictures">Die Quelle enthielt Bilder; sie fehlen im Ergebnis.</param>
public sealed record LegacyRichText(
    string RichText,
    bool WasRtf,
    IReadOnlyList<string> LostFormatting,
    bool HadPictures);

/// <summary>
/// Wandelt einen Text des Altsystems (RTF aus einem RichTextBox-Feld, vereinzelt HTML oder reiner
/// Text) in formatierten Text.
/// </summary>
/// <remarks>
/// Erhalten bleiben die Zeichen (Windows-1252 über <c>\'hh</c>, Unicode über <c>\uN</c>), Absätze,
/// Zeilenumbrüche, Tabulatoren, fett, kursiv, unterstrichen, Aufzählungen und Nummerierungen sowie
/// die Adresse eines Links (in Klammern hinter dem Linktext). Fett, kursiv und unterstrichen gelten
/// wie in RTF je Gruppe und enden mit ihr. Schriftart, Schriftgrösse, Farbe, Ausrichtung,
/// Tabellenraster und Bilder gehen verloren und werden gemeldet.
/// </remarks>
public static class LegacyRtf
{
    /// <summary>Gruppen, deren Inhalt kein Text ist (Formatvorlagen, Kopf- und Fusszeilen usw.).</summary>
    private static readonly HashSet<string> SkippedDestinations = new(StringComparer.Ordinal)
    {
        "stylesheet", "info", "pict", "object", "objdata", "header", "headerl", "headerr", "headerf", "footer",
        "footerl", "footerr", "footerf", "footnote", "generator", "listtable", "listoverridetable", "revtbl",
        "rsidtbl", "filetbl", "themedata", "colorschememapping", "datastore", "latentstyles", "xmlnstbl",
        "bkmkstart", "bkmkend", "template", "operator", "author", "nonshppict",
    };

    /// <summary>Marken, an denen HTML erkannt wird.</summary>
    private static readonly HashSet<string> HtmlTags = new(StringComparer.Ordinal)
    {
        "html", "head", "body", "p", "div", "br", "span", "b", "i", "u", "font", "ul", "ol", "li", "table", "tr",
        "td", "th", "h1", "h2", "h3", "h4", "h5", "h6", "a", "strong", "em", "img", "script", "style",
    };

    private enum Destination
    {
        Text,
        Skip,
        FieldInstruction,
        FontTable,
        ColorTable,
        ListMarker,
        ListDefinition,
    }

    private enum FontKind
    {
        Symbol,
        Wingdings,
    }

    /// <summary>Gibt an, ob der Text des Altsystems RTF ist (beginnt mit <c>{\rtf</c>).</summary>
    public static bool IsRtf(string? source) =>
        source is not null && source.AsSpan().TrimStart().StartsWith(@"{\rtf", StringComparison.Ordinal);

    /// <summary>
    /// RTF, HTML oder reiner Text aus dem Altsystem wird formatierter Text. Wirft keine Ausnahme,
    /// auch nicht bei beschädigter Quelle.
    /// </summary>
    public static LegacyRichText ToRichText(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return new LegacyRichText(string.Empty, WasRtf: false, [], HadPictures: false);
        }

        if (IsRtf(source))
        {
            return new RtfReader(source.TrimStart()).Convert();
        }

        if (LooksLikeHtml(source))
        {
            return FromHtml(source);
        }

        return new LegacyRichText(RichText.FromPlainText(Tidy(source)), WasRtf: false, [], HadPictures: false);
    }

    private static LegacyRichText FromHtml(string html)
    {
        var lost = new SortedSet<string>(StringComparer.Ordinal);
        var pictures = Contains(html, "<img");
        if (pictures)
        {
            lost.Add("Bild");
        }

        if (Contains(html, "<table"))
        {
            lost.Add("Tabelle");
        }

        if (Contains(html, "href"))
        {
            lost.Add("Link");
        }

        if (Contains(html, "font-family") || Contains(html, "face="))
        {
            lost.Add("Schriftart");
        }

        if (Contains(html, "font-size") || (Contains(html, "<font") && Contains(html, "size=")))
        {
            lost.Add("Schriftgrösse");
        }

        if (Contains(html, "background") || Contains(html, "bgcolor"))
        {
            lost.Add("Hintergrundfarbe");
        }

        if (HasTextColor(html))
        {
            lost.Add("Schriftfarbe");
        }

        if (Contains(html, "text-align") || Contains(html, "align="))
        {
            lost.Add("Ausrichtung");
        }

        return new LegacyRichText(RichText.SanitizeLegacyHtml(html), WasRtf: false, lost.ToList(), pictures);
    }

    private static bool Contains(string text, string value) => text.Contains(value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Eine Angabe <c>color</c>, die nicht zu <c>background-color</c> gehört.</summary>
    private static bool HasTextColor(string html)
    {
        var search = 0;
        while (search < html.Length)
        {
            var found = html.IndexOf("color", search, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
            {
                return false;
            }

            var after = found + 5;
            while (after < html.Length && html[after] == ' ')
            {
                after++;
            }

            var isProperty = after < html.Length && html[after] is ':' or '=';
            var isBackground = found > 0 && (html[found - 1] == '-' || char.IsAsciiLetter(html[found - 1]));
            if (isProperty && !isBackground)
            {
                return true;
            }

            search = found + 5;
        }

        return false;
    }

    /// <summary>Der Text enthält mindestens eine vollständige, bekannte HTML-Marke.</summary>
    private static bool LooksLikeHtml(string text)
    {
        var lastClose = text.LastIndexOf('>');
        var search = 0;
        while (search < lastClose)
        {
            var open = text.IndexOf('<', search);
            if (open < 0)
            {
                return false;
            }

            var index = open + 1;
            if (index < text.Length && text[index] == '/')
            {
                index++;
            }

            var nameStart = index;
            while (index < text.Length && index - nameStart < 8 && char.IsAsciiLetterOrDigit(text[index]))
            {
                index++;
            }

            if (index > nameStart
                && index < text.Length
                && !char.IsAsciiLetterOrDigit(text[index])
                && lastClose >= index
                && HtmlTags.Contains(text[nameStart..index].ToLowerInvariant()))
            {
                return true;
            }

            search = open + 1;
        }

        return false;
    }

    /// <summary>
    /// Reiner Text des Altsystems: Leerraum am Zeilenende sowie am Anfang und Ende des Textes
    /// entfällt, Steuerzeichen entfallen (wie in den Wandlern nach reinem Text).
    /// </summary>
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

    /// <summary>Zustand einer RTF-Gruppe; er gilt bis zur schliessenden Klammer.</summary>
    private readonly record struct State(
        Destination Destination,
        int UnicodeSkip,
        bool Bold,
        bool Italic,
        bool Underline,
        int Font,
        int FontSize,
        int Color);

    /// <summary>Ein Feld (<c>\field</c>), meist ein Link: Anweisung und sichtbarer Text.</summary>
    private sealed class Field(int depth)
    {
        public int Depth { get; } = depth;

        public StringBuilder Instruction { get; } = new();

        public StringBuilder Shown { get; } = new();
    }

    /// <summary>Liest ein RTF-Dokument in einem Durchgang, ohne Rekursion.</summary>
    private sealed class RtfReader(string rtf)
    {
        private readonly RichTextBuilder _builder = new();
        private readonly SortedSet<string> _lost = new(StringComparer.Ordinal);
        private readonly Stack<State> _stack = new();
        private readonly Stack<Field> _fields = new();
        private readonly Dictionary<int, FontKind> _specialFonts = [];
        private readonly List<bool> _colored = [];
        private readonly HashSet<int> _usedFonts = [];
        private readonly HashSet<int> _usedSizes = [];
        private readonly StringBuilder _fontName = new();
        private readonly StringBuilder _marker = new();
        private State _state = new(Destination.Text, 1, false, false, false, -1, -1, 0);

        // Ziel vor einem «\*»: Das folgende Steuerwort entscheidet, ob die Gruppe doch gelesen wird.
        private Destination? _afterStar;

        // Nach \uN folgen Ersatzzeichen für Programme ohne Unicode; sie gehören nicht zum Text.
        private int _pendingSkip;
        private int _defaultFont = -1;
        private int _fontEntry = -1;
        private bool _fontEntrySymbolCharset;
        private int _red = -1;
        private int _green = -1;
        private int _blue = -1;

        // Eigenschaften des Absatzes; sie gelten bis \pard und nicht je Gruppe.
        private RichTextListKind _paragraphList;
        private bool _listParagraph;
        private bool _markerSeen;
        private bool _manualBullet;
        private bool _atParagraphStart = true;
        private bool _heldBullet;
        private int _heldFlags;
        private bool _skipMarkerSpace;
        private char _highSurrogate;
        private bool _pictures;
        private bool _colorLost;
        private int _seenFont = int.MinValue;
        private int _seenSize = int.MinValue;

        private int Flags =>
            (_state.Bold ? RichTextBuilder.Bold : 0)
            | (_state.Italic ? RichTextBuilder.Italic : 0)
            | (_state.Underline ? RichTextBuilder.Underline : 0);

        public LegacyRichText Convert()
        {
            var index = 0;
            while (index < rtf.Length)
            {
                var current = rtf[index];
                switch (current)
                {
                    case '{':
                        _stack.Push(_state);
                        _pendingSkip = 0;
                        _afterStar = null;
                        index++;
                        break;

                    case '}':
                        if (_stack.Count > 0)
                        {
                            _state = _stack.Pop();
                        }

                        _pendingSkip = 0;
                        _afterStar = null;
                        index++;
                        CloseFields();
                        break;

                    case '\r' or '\n' or '\0':
                        // Zeilenumbrüche der Datei selbst haben in RTF keine Bedeutung.
                        index++;
                        break;

                    case '\\':
                        index = ReadControl(index + 1);
                        break;

                    default:
                        _afterStar = null;
                        Emit(current);
                        index++;
                        break;
                }
            }

            FlushHeld();
            if (_builder.HasOpenLine)
            {
                EndParagraph();
            }

            if (_usedFonts.Count > 1)
            {
                _lost.Add("Schriftart");
            }

            if (_usedSizes.Count > 1)
            {
                _lost.Add("Schriftgrösse");
            }

            return new LegacyRichText(_builder.ToHtml(), WasRtf: true, _lost.ToList(), _pictures);
        }

        private static bool IsBullet(char character) =>
            character is '\x2022' or '\x00B7' or '\x25AA' or '\x25A0' or '\x25CF' or '\x27A2' or '\x2713' or '\x2756';

        /// <summary>Zeichen einer Symbolschrift, soweit sie als Aufzählungszeichen vorkommen.</summary>
        private static char MapSymbol(FontKind kind, char character, out bool mapped)
        {
            mapped = true;
            if (kind == FontKind.Symbol)
            {
                if (character == '\x00B7')
                {
                    return '\x2022';
                }
            }
            else
            {
                switch (character)
                {
                    case '\x00A7':
                        return '\x25AA';
                    case 'n':
                        return '\x25A0';
                    case 'l':
                        return '\x25CF';
                    case '\x0178':
                        return '\x2022';
                    case '\x00D8':
                        return '\x27A2';
                    case '\x00FC':
                        return '\x2713';
                    case 'v':
                        return '\x2756';
                    default:
                        break;
                }
            }

            mapped = false;
            return character;
        }

        /// <summary>Die Adresse aus der Anweisung <c>HYPERLINK "…"</c>, sonst <c>null</c>.</summary>
        private static string? HyperlinkAddress(string instruction)
        {
            var keyword = instruction.IndexOf("HYPERLINK", StringComparison.OrdinalIgnoreCase);
            if (keyword < 0)
            {
                return null;
            }

            var open = instruction.IndexOf('"', keyword);
            if (open < 0)
            {
                return null;
            }

            var close = instruction.IndexOf('"', open + 1);
            return close < 0 ? null : instruction[(open + 1)..close].Trim();
        }

        private static RichTextListKind GuessKind(string marker)
        {
            marker = marker.Trim();
            if (marker.Length == 0)
            {
                return RichTextListKind.Bullet;
            }

            var numbered = char.IsAsciiDigit(marker[0])
                || (marker.Length >= 2 && char.IsAsciiLetter(marker[0]) && marker[1] is '.' or ')');
            return numbered ? RichTextListKind.Numbered : RichTextListKind.Bullet;
        }

        /// <summary>Verarbeitet, was hinter einem Rückstrich steht, und liefert die Stelle dahinter.</summary>
        private int ReadControl(int index)
        {
            if (index >= rtf.Length)
            {
                return index;
            }

            var next = rtf[index];
            if (!char.IsAsciiLetter(next))
            {
                index++;
                switch (next)
                {
                    case '\\' or '{' or '}':
                        _afterStar = null;
                        Emit(next);
                        break;
                    case '\'':
                        _afterStar = null;
                        if (index + 1 < rtf.Length
                            && byte.TryParse(rtf.AsSpan(index, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
                        {
                            index += 2;
                            Emit(LegacyCodePage.Decode(code));
                        }

                        break;
                    case '*':
                        // «Ignorierbares Ziel»: Angaben für Programme, die sie kennen; in der Regel kein Text.
                        _afterStar = _state.Destination;
                        _state = _state with { Destination = Destination.Skip };
                        break;
                    case '~':
                        _afterStar = null;
                        Emit('\x00A0');
                        break;
                    case '_':
                        _afterStar = null;
                        Emit('-');
                        break;
                    case '\r' or '\n':
                        // Ein Rückstrich vor dem Zeilenende bedeutet \par.
                        _afterStar = null;
                        _pendingSkip = 0;
                        if (_state.Destination == Destination.Text)
                        {
                            EndParagraph();
                        }

                        break;
                    default:
                        _afterStar = null;
                        break;
                }

                return index;
            }

            var wordStart = index;
            while (index < rtf.Length && char.IsAsciiLetter(rtf[index]))
            {
                index++;
            }

            var word = rtf[wordStart..index];
            int? parameter = null;
            var negative = false;
            if (index + 1 < rtf.Length && rtf[index] == '-' && char.IsAsciiDigit(rtf[index + 1]))
            {
                // Ein einzelnes Minuszeichen gehört nicht zum Steuerwort.
                negative = true;
                index++;
            }

            if (index < rtf.Length && char.IsAsciiDigit(rtf[index]))
            {
                var value = 0;
                while (index < rtf.Length && char.IsAsciiDigit(rtf[index]))
                {
                    if (value < 100_000_000)
                    {
                        value = (value * 10) + (rtf[index] - '0');
                    }

                    index++;
                }

                parameter = negative ? -value : value;
            }

            // Ein Leerzeichen nach dem Steuerwort ist dessen Abschluss und kein Text.
            if (index < rtf.Length && rtf[index] == ' ')
            {
                index++;
            }

            var outer = _afterStar;
            _afterStar = null;
            switch (word)
            {
                case "uc":
                    _state = _state with { UnicodeSkip = Math.Max(parameter ?? 1, 0) };
                    return index;
                case "u" when parameter is { } unicode:
                    // RTF schreibt Zeichen über 32767 als negative Zahl.
                    _pendingSkip = 0;
                    Route(unchecked((char)(unicode < 0 ? unicode + 65536 : unicode)));
                    _pendingSkip = _state.UnicodeSkip;
                    return index;
                case "bin" when parameter is > 0:
                    return parameter.Value >= rtf.Length - index ? rtf.Length : index + parameter.Value;
                case "pict":
                    _lost.Add("Bild");
                    _pictures = true;
                    break;
                default:
                    break;
            }

            if (_state.Destination == Destination.Text || outer == Destination.Text)
            {
                if (SwitchDestination(word))
                {
                    return index;
                }
            }

            switch (_state.Destination)
            {
                case Destination.Text:
                    TextWord(word, parameter);
                    break;
                case Destination.FontTable:
                    if (word == "f")
                    {
                        _fontEntry = parameter ?? -1;
                        _fontEntrySymbolCharset = false;
                    }
                    else if (word == "fcharset" && parameter == 2)
                    {
                        _fontEntrySymbolCharset = true;
                    }

                    break;
                case Destination.ColorTable:
                    if (word == "red")
                    {
                        _red = parameter ?? 0;
                    }
                    else if (word == "green")
                    {
                        _green = parameter ?? 0;
                    }
                    else if (word == "blue")
                    {
                        _blue = parameter ?? 0;
                    }

                    break;
                case Destination.ListDefinition:
                    if (word == "pnlvlblt")
                    {
                        _paragraphList = RichTextListKind.Bullet;
                    }
                    else if (word is "pnlvlbody" or "pndec" or "pnucltr" or "pnlcltr" or "pnucrm" or "pnlcrm" or "pnord" or "pncard")
                    {
                        _paragraphList = RichTextListKind.Numbered;
                    }

                    break;
                default:
                    break;
            }

            return index;
        }

        /// <summary>Steuerwörter, die bestimmen, wohin der Inhalt der Gruppe gehört.</summary>
        private bool SwitchDestination(string word)
        {
            Destination destination;
            switch (word)
            {
                case "fonttbl":
                    destination = Destination.FontTable;
                    break;
                case "colortbl":
                    destination = Destination.ColorTable;
                    _red = -1;
                    _green = -1;
                    _blue = -1;
                    break;
                case "pntext" or "listtext":
                    // Das Aufzählungszeichen für Programme, die Listen nicht kennen: kein Text.
                    destination = Destination.ListMarker;
                    _markerSeen = true;
                    _marker.Clear();
                    break;
                case "pn":
                    destination = Destination.ListDefinition;
                    break;
                case "fldinst":
                    destination = _fields.Count > 0 ? Destination.FieldInstruction : Destination.Skip;
                    break;
                case "object":
                    _lost.Add("Objekt");
                    destination = Destination.Skip;
                    break;
                default:
                    if (!SkippedDestinations.Contains(word))
                    {
                        return false;
                    }

                    destination = Destination.Skip;
                    break;
            }

            _state = _state with { Destination = destination };
            return true;
        }

        private void TextWord(string word, int? parameter)
        {
            switch (word)
            {
                case "par" or "sect" or "page" or "row":
                    _pendingSkip = 0;
                    EndParagraph();
                    break;
                case "line":
                    _pendingSkip = 0;
                    FlushHeld();
                    _atParagraphStart = false;
                    _builder.LineBreak();
                    break;
                case "tab" or "cell":
                    EmitAlways('\t');
                    break;
                case "emdash":
                    EmitAlways('\x2014');
                    break;
                case "endash":
                    EmitAlways('\x2013');
                    break;
                case "lquote":
                    EmitAlways('\x2018');
                    break;
                case "rquote":
                    EmitAlways('\x2019');
                    break;
                case "ldblquote":
                    EmitAlways('\x201C');
                    break;
                case "rdblquote":
                    EmitAlways('\x201D');
                    break;
                case "bullet":
                    EmitAlways('\x2022');
                    break;
                case "emspace" or "enspace" or "qmspace":
                    EmitAlways(' ');
                    break;
                case "pard":
                    _paragraphList = RichTextListKind.None;
                    _listParagraph = false;
                    break;
                case "plain":
                    _state = _state with { Bold = false, Italic = false, Underline = false, Font = _defaultFont, FontSize = -1, Color = 0 };
                    break;
                case "b":
                    _state = _state with { Bold = parameter != 0 };
                    break;
                case "i":
                    _state = _state with { Italic = parameter != 0 };
                    break;
                case "ul" or "uldb" or "ulw" or "uld" or "uldash" or "ulth" or "ulwave":
                    _state = _state with { Underline = parameter != 0 };
                    break;
                case "ulnone":
                    _state = _state with { Underline = false };
                    break;
                case "f":
                    _state = _state with { Font = parameter ?? -1 };
                    break;
                case "fs":
                    _state = _state with { FontSize = parameter ?? -1 };
                    break;
                case "cf":
                    _state = _state with { Color = parameter ?? 0 };
                    break;
                case "deff":
                    _defaultFont = parameter ?? -1;
                    if (_state.Font < 0)
                    {
                        _state = _state with { Font = _defaultFont };
                    }

                    break;
                case "ls" when parameter is > 0:
                    _listParagraph = true;
                    break;
                case "strike" when parameter != 0:
                    _lost.Add("durchgestrichen");
                    break;
                case "super" or "sub":
                    _lost.Add("hoch-/tiefgestellt");
                    break;
                case "highlight" or "cb" when parameter is > 0:
                    _lost.Add("Hintergrundfarbe");
                    break;
                case "qc" or "qr" or "qj":
                    _lost.Add("Ausrichtung");
                    break;
                case "trowd":
                    _lost.Add("Tabelle");
                    break;
                case "field":
                    // Tiefe der Gruppe, die das Feld umschliesst.
                    _fields.Push(new Field(_stack.Count));
                    break;
                default:
                    break;
            }
        }

        /// <summary>Ein Zeichen der Quelle; als Ersatzzeichen nach <c>\uN</c> entfällt es.</summary>
        private void Emit(char character)
        {
            if (_pendingSkip > 0)
            {
                _pendingSkip--;
            }
            else
            {
                Route(character);
            }
        }

        /// <summary>Ein Zeichen, das ein Steuerwort selbst bedeutet (Tabulator, Sonderzeichen).</summary>
        private void EmitAlways(char character)
        {
            _pendingSkip = 0;
            Route(character);
        }

        private void Route(char character)
        {
            switch (_state.Destination)
            {
                case Destination.Text:
                    Output(character);
                    break;
                case Destination.FieldInstruction:
                    if (_fields.Count > 0 && _fields.Peek().Instruction.Length < 2048)
                    {
                        _fields.Peek().Instruction.Append(character);
                    }

                    break;
                case Destination.FontTable:
                    FontTableChar(character);
                    break;
                case Destination.ColorTable:
                    if (character == ';')
                    {
                        // Ohne Angabe: die Standardfarbe. Schwarz gilt nicht als Farbe.
                        _colored.Add(_red > 0 || _green > 0 || _blue > 0);
                        _red = -1;
                        _green = -1;
                        _blue = -1;
                    }

                    break;
                case Destination.ListMarker:
                    if (_marker.Length < 16)
                    {
                        _marker.Append(character);
                    }

                    break;
                default:
                    break;
            }
        }

        private void FontTableChar(char character)
        {
            if (character != ';')
            {
                if (_fontName.Length < 64)
                {
                    _fontName.Append(character);
                }

                return;
            }

            var name = _fontName.ToString().Trim();
            _fontName.Clear();
            if (name.StartsWith("Wingdings", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Webdings", StringComparison.OrdinalIgnoreCase))
            {
                _specialFonts[_fontEntry] = FontKind.Wingdings;
            }
            else if (_fontEntrySymbolCharset || name.StartsWith("Symbol", StringComparison.OrdinalIgnoreCase))
            {
                _specialFonts[_fontEntry] = FontKind.Symbol;
            }

            _fontEntrySymbolCharset = false;
        }

        /// <summary>Ein Zeichen des sichtbaren Textes.</summary>
        private void Output(char character)
        {
            if (_specialFonts.Count > 0 && _specialFonts.TryGetValue(_state.Font, out var kind))
            {
                character = MapSymbol(kind, character, out var mapped);
                if (!mapped && !RichTextBuilder.IsInvisible(character))
                {
                    _lost.Add("Symbolschrift");
                }
            }

            if (character is '\xF0B7' or '\xF0A7')
            {
                // Aufzählungszeichen der Symbolschrift, als Unicode-Zeichen des privaten Bereichs geschrieben.
                character = '\x2022';
            }

            if (char.IsHighSurrogate(character))
            {
                _highSurrogate = character;
                return;
            }

            var high = _highSurrogate;
            _highSurrogate = '\0';
            if (char.IsLowSurrogate(character))
            {
                if (high == '\0')
                {
                    return;
                }
            }
            else
            {
                high = '\0';
            }

            if (_atParagraphStart)
            {
                _atParagraphStart = false;
                if (IsBullet(character))
                {
                    // Vielleicht ein von Hand gesetztes Aufzählungszeichen: Das nächste Zeichen entscheidet.
                    _heldBullet = true;
                    _heldFlags = Flags;
                    return;
                }
            }
            else if (_heldBullet)
            {
                _heldBullet = false;
                if (character is '\t' or ' ' or '\x00A0')
                {
                    _manualBullet = true;
                    _skipMarkerSpace = true;
                    return;
                }

                WriteHeld();
            }
            else if (_skipMarkerSpace)
            {
                if (character is '\t' or ' ' or '\x00A0')
                {
                    return;
                }

                _skipMarkerSpace = false;
            }

            Write(high, character);
        }

        private void Write(char high, char character)
        {
            if (!RichTextBuilder.IsInvisible(character))
            {
                NoteAppearance();
            }

            _builder.SetFormat(Flags);
            Span<char> text = stackalloc char[2];
            var length = 0;
            if (high != '\0')
            {
                text[length++] = high;
            }

            text[length++] = character;
            _builder.Text(text[..length]);
            foreach (var field in _fields)
            {
                if (field.Shown.Length < 512)
                {
                    field.Shown.Append(text[..length]);
                }
            }
        }

        private void WriteHeld()
        {
            _builder.SetFormat(_heldFlags);
            _builder.Text("\x2022");
        }

        private void FlushHeld()
        {
            if (_heldBullet)
            {
                _heldBullet = false;
                WriteHeld();
            }
        }

        /// <summary>Hält fest, mit welcher Schrift, Grösse und Farbe sichtbarer Text vorkommt.</summary>
        private void NoteAppearance()
        {
            if (_state.Font != _seenFont)
            {
                _seenFont = _state.Font;
                if (!_specialFonts.ContainsKey(_state.Font))
                {
                    _usedFonts.Add(_state.Font);
                }
            }

            if (_state.FontSize != _seenSize)
            {
                _seenSize = _state.FontSize;
                _usedSizes.Add(_state.FontSize);
            }

            if (!_colorLost && _state.Color > 0 && (_state.Color >= _colored.Count || _colored[_state.Color]))
            {
                _colorLost = true;
                _lost.Add("Schriftfarbe");
            }
        }

        private void EndParagraph()
        {
            FlushHeld();
            _highSurrogate = '\0';
            var kind = _paragraphList;
            if (kind == RichTextListKind.None && (_markerSeen || _listParagraph || _manualBullet))
            {
                kind = GuessKind(_marker.ToString());
            }

            _builder.EndParagraph(kind);
            _marker.Clear();
            _markerSeen = false;
            _manualBullet = false;
            _skipMarkerSpace = false;
            _atParagraphStart = true;
        }

        private void CloseFields()
        {
            // Ein Feld endet mit der Gruppe, in der es begonnen hat.
            while (_fields.Count > 0 && _stack.Count < _fields.Peek().Depth)
            {
                var field = _fields.Pop();
                var address = HyperlinkAddress(field.Instruction.ToString());
                if (address is null || _state.Destination != Destination.Text)
                {
                    continue;
                }

                _lost.Add("Link");
                var bare = address.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? address[7..] : address;
                if (bare.Length == 0 || field.Shown.ToString().Contains(bare, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Der sichtbare Text nennt die Adresse nicht: Sie bleibt in Klammern dahinter erhalten.
                foreach (var character in " (" + address + ")")
                {
                    Output(character);
                }
            }
        }
    }
}
