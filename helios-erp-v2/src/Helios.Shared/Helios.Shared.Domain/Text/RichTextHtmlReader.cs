using System.Net;
using System.Text;

namespace Helios.Shared.Domain.Text;

/// <summary>
/// Zerlegt beliebiges HTML und meldet dem <see cref="RichTextBuilder"/>, was davon Text, Absatz,
/// Liste oder Auszeichnung ist. Der Zerleger ist nachsichtig (nicht geschlossene, falsch
/// verschachtelte und abgeschnittene Marken), arbeitet ohne Rekursion in einem Durchgang und wirft
/// keine Ausnahme. Er gibt selbst nichts aus: Was er nicht kennt, kann nicht ins Ergebnis gelangen.
/// </summary>
internal sealed class RichTextHtmlReader
{
    /// <summary>Alle Elemente mit eigener Bedeutung; jedes andere entfällt, sein Inhalt bleibt.</summary>
    private static readonly Dictionary<string, ElementKind> Elements = new(StringComparer.Ordinal)
    {
        ["b"] = ElementKind.Bold,
        ["strong"] = ElementKind.Bold,
        ["i"] = ElementKind.Italic,
        ["em"] = ElementKind.Italic,
        ["u"] = ElementKind.Underline,
        ["br"] = ElementKind.Break,
        ["p"] = ElementKind.Paragraph,
        ["div"] = ElementKind.Paragraph,
        ["h1"] = ElementKind.Heading,
        ["h2"] = ElementKind.Heading,
        ["h3"] = ElementKind.Heading,
        ["h4"] = ElementKind.Heading,
        ["h5"] = ElementKind.Heading,
        ["h6"] = ElementKind.Heading,
        ["blockquote"] = ElementKind.Block,
        ["pre"] = ElementKind.Block,
        ["listing"] = ElementKind.Block,
        ["table"] = ElementKind.Block,
        ["caption"] = ElementKind.Block,
        ["thead"] = ElementKind.Block,
        ["tbody"] = ElementKind.Block,
        ["tfoot"] = ElementKind.Block,
        ["tr"] = ElementKind.Block,
        ["td"] = ElementKind.Block,
        ["th"] = ElementKind.Block,
        ["address"] = ElementKind.Block,
        ["article"] = ElementKind.Block,
        ["aside"] = ElementKind.Block,
        ["section"] = ElementKind.Block,
        ["header"] = ElementKind.Block,
        ["footer"] = ElementKind.Block,
        ["nav"] = ElementKind.Block,
        ["main"] = ElementKind.Block,
        ["figure"] = ElementKind.Block,
        ["figcaption"] = ElementKind.Block,
        ["form"] = ElementKind.Block,
        ["fieldset"] = ElementKind.Block,
        ["legend"] = ElementKind.Block,
        ["dl"] = ElementKind.Block,
        ["dt"] = ElementKind.Block,
        ["dd"] = ElementKind.Block,
        ["center"] = ElementKind.Block,
        ["details"] = ElementKind.Block,
        ["summary"] = ElementKind.Block,
        ["hgroup"] = ElementKind.Block,
        ["dialog"] = ElementKind.Block,
        ["hr"] = ElementKind.Rule,
        ["ul"] = ElementKind.BulletList,
        ["menu"] = ElementKind.BulletList,
        ["dir"] = ElementKind.BulletList,
        ["ol"] = ElementKind.NumberedList,
        ["li"] = ElementKind.Item,
        ["script"] = ElementKind.RawDropped,
        ["style"] = ElementKind.RawDropped,
        ["iframe"] = ElementKind.RawDropped,
        ["title"] = ElementKind.RawDropped,
        ["textarea"] = ElementKind.RawDecoded,
        ["xmp"] = ElementKind.RawLiteral,
        ["noembed"] = ElementKind.RawLiteral,
        ["noframes"] = ElementKind.RawLiteral,
        ["object"] = ElementKind.Dropped,
        ["svg"] = ElementKind.Dropped,
        ["math"] = ElementKind.Dropped,
        ["template"] = ElementKind.Dropped,
        ["head"] = ElementKind.Head,
    };

    /// <summary>Namen, die ein Browser auch ohne abschliessenden Strichpunkt auflöst.</summary>
    private static readonly HashSet<string> LegacyReferences = new(
        ("AElig Aacute Acirc Agrave Aring Atilde Auml Ccedil ETH Eacute Ecirc Egrave Euml Iacute Icirc Igrave Iuml "
         + "Ntilde Oacute Ocirc Ograve Oslash Otilde Ouml THORN Uacute Ucirc Ugrave Uuml Yacute aacute acirc acute "
         + "aelig agrave amp aring atilde auml brvbar ccedil cedil cent copy curren deg divide eacute ecirc egrave "
         + "eth euml frac12 frac14 frac34 gt iacute icirc iexcl igrave iquest iuml laquo lt macr micro middot nbsp "
         + "not ntilde oacute ocirc ograve ordf ordm oslash otilde ouml para plusmn pound quot raquo reg sect shy "
         + "sup1 sup2 sup3 szlig thorn times uacute ucirc ugrave uml uuml yacute yen yuml AMP LT GT QUOT COPY REG")
        .Split(' '),
        StringComparer.Ordinal);

    private readonly string _html;
    private readonly RichTextBuilder _builder;
    private readonly bool _linkAddresses;
    private readonly List<OpenElement> _open = [];
    private readonly Dictionary<string, int> _openCount = new(StringComparer.Ordinal);
    private int _boldOpen;
    private int _italicOpen;
    private int _underlineOpen;
    private int _paragraphsInScope;
    private int _itemsInScope;
    private string? _skipName;
    private int _skipDepth;
    private string? _linkAddress;
    private StringBuilder? _linkText;

    private RichTextHtmlReader(string html, RichTextBuilder builder, bool linkAddresses)
    {
        _html = html;
        _builder = builder;
        _linkAddresses = linkAddresses;
    }

    private enum ElementKind
    {
        Unknown,
        Bold,
        Italic,
        Underline,
        Break,
        Paragraph,
        Heading,
        Block,
        Rule,
        BulletList,
        NumberedList,
        Item,

        /// <summary>Inhalt ist kein Markup und entfällt (<c>script</c>, <c>style</c> …).</summary>
        RawDropped,

        /// <summary>Inhalt ist Text mit Zeichenreferenzen (<c>textarea</c>).</summary>
        RawDecoded,

        /// <summary>Inhalt ist wörtlicher Text (<c>xmp</c> …).</summary>
        RawLiteral,

        /// <summary>Entfällt samt Inhalt; gleichnamige Elemente darin werden mitgezählt.</summary>
        Dropped,

        /// <summary><c>head</c>: entfällt samt Inhalt bis <c>&lt;/head&gt;</c> oder <c>&lt;body&gt;</c>.</summary>
        Head,
    }

    /// <summary>
    /// Liest <paramref name="html"/> in den <paramref name="builder"/>.
    /// Mit <paramref name="linkAddresses"/> bleibt die Adresse eines Links in Klammern hinter dem
    /// Linktext erhalten (Übernahme aus dem Altsystem).
    /// </summary>
    internal static void Read(string html, RichTextBuilder builder, bool linkAddresses) =>
        new RichTextHtmlReader(html, builder, linkAddresses).Run();

    /// <summary>Löst die Zeichenreferenz am Anfang von <paramref name="text"/> auf; 0, wenn dort keine steht.</summary>
    internal static int DecodeReference(ReadOnlySpan<char> text, out string decoded)
    {
        decoded = string.Empty;
        if (text.Length < 2 || text[0] != '&')
        {
            return 0;
        }

        if (text[1] == '#')
        {
            var index = 2;
            var hex = index < text.Length && (text[index] is 'x' or 'X');
            if (hex)
            {
                index++;
            }

            var digitsStart = index;
            var value = 0;
            for (; index < text.Length; index++)
            {
                var digit = DigitValue(text[index], hex);
                if (digit < 0)
                {
                    break;
                }

                if (value <= 0x10FFFF)
                {
                    value = (value * (hex ? 16 : 10)) + digit;
                }
            }

            if (index == digitsStart)
            {
                return 0;
            }

            if (index < text.Length && text[index] == ';')
            {
                index++;
            }

            decoded = FromCodePoint(value);
            return index;
        }

        var end = 1;
        while (end < text.Length && end <= 32 && char.IsAsciiLetterOrDigit(text[end]))
        {
            end++;
        }

        var nameLength = end - 1;
        if (nameLength == 0)
        {
            return 0;
        }

        if (end < text.Length && text[end] == ';' && DecodeNamed(text.Slice(1, nameLength)) is { } named)
        {
            decoded = named;
            return end + 1;
        }

        for (var length = Math.Min(nameLength, 6); length >= 2; length--)
        {
            var name = text.Slice(1, length).ToString();
            if (LegacyReferences.Contains(name) && DecodeNamed(name) is { } legacy)
            {
                decoded = legacy;
                return length + 1;
            }
        }

        return 0;
    }

    private static string? DecodeNamed(ReadOnlySpan<char> name)
    {
        switch (name)
        {
            case "AMP":
                return "&";
            case "LT":
                return "<";
            case "GT":
                return ">";
            case "QUOT":
                return "\"";
            case "COPY":
                return "\x00A9";
            case "REG":
                return "\x00AE";
            default:
                break;
        }

        var reference = string.Concat("&", name, ";");
        var result = WebUtility.HtmlDecode(reference);
        return result.Length < reference.Length ? result : null;
    }

    private static int DigitValue(char character, bool hex)
    {
        if (character is >= '0' and <= '9')
        {
            return character - '0';
        }

        if (!hex)
        {
            return -1;
        }

        return character switch
        {
            >= 'a' and <= 'f' => character - 'a' + 10,
            >= 'A' and <= 'F' => character - 'A' + 10,
            _ => -1,
        };
    }

    private static string FromCodePoint(int value)
    {
        if (value == 0 || value > 0x10FFFF || (value >= 0xD800 && value <= 0xDFFF))
        {
            return "\xFFFD";
        }

        if (value >= 0x80 && value <= 0x9F)
        {
            // Wie im Browser: Diese Nummern meinen die Zeichen der Windows-Codepage 1252.
            return LegacyCodePage.Decode((byte)value).ToString();
        }

        return char.ConvertFromUtf32(value);
    }

    private static bool IsSpace(char character) => character is ' ' or '\t' or '\n' or '\r' or '\f';

    private static bool IsNameEnd(char character) => IsSpace(character) || character is '/' or '>';

    /// <summary>Name einer Marke in Kleinbuchstaben; zu lange Namen sind unbekannt.</summary>
    private static string LowerName(ReadOnlySpan<char> name)
    {
        if (name.Length > 16)
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[16];
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            buffer[index] = character is >= 'A' and <= 'Z' ? (char)(character + 32) : character;
        }

        return new string(buffer[..name.Length]);
    }

    private static bool EqualsLower(ReadOnlySpan<char> text, string lowerName)
    {
        if (text.Length != lowerName.Length)
        {
            return false;
        }

        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if ((character is >= 'A' and <= 'Z' ? (char)(character + 32) : character) != lowerName[index])
            {
                return false;
            }
        }

        return true;
    }

    private static ElementKind KindOf(string name) => Elements.GetValueOrDefault(name, ElementKind.Unknown);

    private void Run()
    {
        var position = 0;
        while (position < _html.Length)
        {
            var markup = _html.IndexOf('<', position);
            if (markup < 0)
            {
                EmitText(position, _html.Length);
                break;
            }

            if (markup > position)
            {
                EmitText(position, markup);
            }

            position = ReadMarkup(markup);
        }

        while (_open.Count > 0)
        {
            Pop();
        }

        CloseLink();
    }

    /// <summary>Verarbeitet, was bei <c>&lt;</c> beginnt, und liefert die Stelle dahinter.</summary>
    private int ReadMarkup(int start)
    {
        var length = _html.Length;
        if (start + 1 >= length)
        {
            Send("<");
            return length;
        }

        var next = _html[start + 1];
        if (char.IsAsciiLetter(next))
        {
            return ReadStartTag(start);
        }

        switch (next)
        {
            case '/':
                if (start + 2 >= length)
                {
                    Send("</");
                    return length;
                }

                if (char.IsAsciiLetter(_html[start + 2]))
                {
                    return ReadEndTag(start);
                }

                return _html[start + 2] == '>' ? start + 3 : SkipToGreater(start + 2);
            case '!':
                return string.CompareOrdinal(_html, start, "<!--", 0, 4) == 0 ? SkipComment(start + 4) : SkipToGreater(start + 2);
            case '?':
                return SkipToGreater(start + 2);
            default:
                // Ein einzelnes «<» ist Text.
                Send("<");
                return start + 1;
        }
    }

    private int SkipToGreater(int from)
    {
        var end = from < _html.Length ? _html.IndexOf('>', from) : -1;
        return end < 0 ? _html.Length : end + 1;
    }

    /// <summary>Ein Kommentar endet bei <c>--&gt;</c> (oder <c>--!&gt;</c>); fehlt das Ende, reicht er bis zum Schluss.</summary>
    private int SkipComment(int from)
    {
        var length = _html.Length;
        if (from < length && _html[from] == '>')
        {
            return from + 1;
        }

        if (from + 1 < length && _html[from] == '-' && _html[from + 1] == '>')
        {
            return from + 2;
        }

        var search = from;
        while (search < length)
        {
            var dashes = _html.IndexOf("--", search, StringComparison.Ordinal);
            if (dashes < 0)
            {
                return length;
            }

            if (dashes + 2 < length && _html[dashes + 2] == '>')
            {
                return dashes + 3;
            }

            if (dashes + 3 < length && _html[dashes + 2] == '!' && _html[dashes + 3] == '>')
            {
                return dashes + 4;
            }

            search = dashes + 1;
        }

        return length;
    }

    /// <summary>
    /// Liest eine Marke ab ihrem Namen bis und mit <c>&gt;</c>. Werte in Anführungszeichen dürfen
    /// <c>&gt;</c> enthalten. Liefert -1, wenn die Marke abgeschnitten ist.
    /// </summary>
    private int ScanTag(int nameStart, bool wantAddress, out string name, out bool selfClosing, out string? address)
    {
        var text = _html;
        var length = text.Length;
        var index = nameStart;
        while (index < length && !IsNameEnd(text[index]))
        {
            index++;
        }

        name = LowerName(text.AsSpan(nameStart, index - nameStart));
        selfClosing = false;
        address = null;
        while (true)
        {
            while (index < length && (IsSpace(text[index]) || text[index] == '/'))
            {
                selfClosing = text[index] == '/' && index + 1 < length && text[index + 1] == '>';
                index++;
            }

            if (index >= length)
            {
                return -1;
            }

            if (text[index] == '>')
            {
                return index + 1;
            }

            selfClosing = false;
            var attributeStart = index;
            index++;
            while (index < length && !IsSpace(text[index]) && text[index] is not ('/' or '>' or '='))
            {
                index++;
            }

            var attributeLength = index - attributeStart;
            while (index < length && IsSpace(text[index]))
            {
                index++;
            }

            if (index >= length || text[index] != '=')
            {
                continue;
            }

            index++;
            while (index < length && IsSpace(text[index]))
            {
                index++;
            }

            if (index >= length)
            {
                return -1;
            }

            int valueStart;
            int valueEnd;
            var quote = text[index];
            if (quote is '"' or '\'')
            {
                valueStart = index + 1;
                valueEnd = valueStart < length ? text.IndexOf(quote, valueStart) : -1;
                if (valueEnd < 0)
                {
                    return -1;
                }

                index = valueEnd + 1;
            }
            else
            {
                valueStart = index;
                while (index < length && !IsSpace(text[index]) && text[index] != '>')
                {
                    index++;
                }

                valueEnd = index;
            }

            if (wantAddress
                && address is null
                && attributeLength == 4
                && EqualsLower(text.AsSpan(attributeStart, 4), "href"))
            {
                address = DecodeAll(text.AsSpan(valueStart, valueEnd - valueStart));
            }
        }
    }

    private int ReadStartTag(int start)
    {
        var end = ScanTag(start + 1, _linkAddresses, out var name, out var selfClosing, out var address);
        if (end < 0)
        {
            // Abgeschnittene Marke: Sie und alles dahinter entfällt.
            return _html.Length;
        }

        var kind = KindOf(name);
        if (_skipDepth > 0)
        {
            if (kind is ElementKind.RawDropped or ElementKind.RawDecoded or ElementKind.RawLiteral)
            {
                return ReadRawText(name, kind, end);
            }

            if (_skipName == "head" && name == "body")
            {
                _skipDepth = 0;
            }
            else if (name == _skipName && !selfClosing)
            {
                _skipDepth++;
            }

            return end;
        }

        switch (kind)
        {
            case ElementKind.Bold:
                _boldOpen++;
                _builder.StartFormat(RichTextBuilder.Bold);
                break;
            case ElementKind.Italic:
                _italicOpen++;
                _builder.StartFormat(RichTextBuilder.Italic);
                break;
            case ElementKind.Underline:
                _underlineOpen++;
                _builder.StartFormat(RichTextBuilder.Underline);
                break;
            case ElementKind.Break:
                _builder.LineBreak();
                break;
            case ElementKind.RawDropped or ElementKind.RawDecoded or ElementKind.RawLiteral:
                return ReadRawText(name, kind, end);
            case ElementKind.Dropped:
                // svg und math dürfen sich selbst schliessen («<svg/>»); dann gibt es keinen Inhalt.
                if (!(selfClosing && name is "svg" or "math"))
                {
                    _skipName = name;
                    _skipDepth = 1;
                }

                break;
            case ElementKind.Head:
                _skipName = name;
                _skipDepth = 1;
                break;
            case ElementKind.Rule:
                CloseParagraph();
                _builder.EnterBlock(RichTextSourceBlock.Other);
                _builder.LeaveBlock();
                break;
            case ElementKind.Paragraph or ElementKind.Block or ElementKind.BulletList or ElementKind.NumberedList:
                CloseParagraph();
                Push(name, kind);
                break;
            case ElementKind.Heading:
                CloseParagraph();
                if (_open.Count > 0 && _open[^1].Kind == ElementKind.Heading)
                {
                    // Überschriften stehen nicht ineinander.
                    Pop();
                }

                Push(name, kind);
                break;
            case ElementKind.Item:
                if (_itemsInScope > 0)
                {
                    // Ein neuer Eintrag beendet den vorherigen derselben Liste.
                    PopTo("li");
                }

                CloseParagraph();
                Push(name, kind);
                break;
            default:
                if (_linkAddresses && name == "a")
                {
                    CloseLink();
                    if (address is not null)
                    {
                        _linkAddress = address.Trim();
                        _linkText = new StringBuilder();
                    }
                }

                break;
        }

        return end;
    }

    private int ReadEndTag(int start)
    {
        var end = ScanTag(start + 2, wantAddress: false, out var name, out _, out _);
        if (end < 0)
        {
            return _html.Length;
        }

        if (_skipDepth > 0)
        {
            if (name == _skipName)
            {
                _skipDepth--;
            }

            return end;
        }

        switch (KindOf(name))
        {
            case ElementKind.Bold:
                if (_boldOpen > 0)
                {
                    _boldOpen--;
                    _builder.EndFormat(RichTextBuilder.Bold);
                }

                break;
            case ElementKind.Italic:
                if (_italicOpen > 0)
                {
                    _italicOpen--;
                    _builder.EndFormat(RichTextBuilder.Italic);
                }

                break;
            case ElementKind.Underline:
                if (_underlineOpen > 0)
                {
                    _underlineOpen--;
                    _builder.EndFormat(RichTextBuilder.Underline);
                }

                break;
            case ElementKind.Break:
                // «</br>» gilt wie im Browser als Zeilenumbruch.
                _builder.LineBreak();
                break;
            case ElementKind.Paragraph when name == "p":
                if (_paragraphsInScope > 0)
                {
                    PopTo("p");
                }
                else
                {
                    // «</p>» ohne Anfang ist wie im Browser ein leerer Absatz.
                    _builder.EnterBlock(RichTextSourceBlock.Paragraph);
                    _builder.LeaveBlock();
                }

                break;
            case ElementKind.Item:
                if (_itemsInScope > 0)
                {
                    PopTo("li");
                }

                break;
            case ElementKind.Paragraph or ElementKind.Heading or ElementKind.Block or ElementKind.BulletList or ElementKind.NumberedList:
                if (_openCount.GetValueOrDefault(name) > 0)
                {
                    PopTo(name);
                }

                break;
            default:
                if (_linkAddresses && name == "a")
                {
                    CloseLink();
                }

                break;
        }

        return end;
    }

    /// <summary>
    /// Inhalt eines Elements, in dem keine Marken gelten: Er reicht bis zur Endmarke desselben
    /// Namens, sonst bis zum Schluss. Je nach Element entfällt er oder ist Text.
    /// </summary>
    private int ReadRawText(string name, ElementKind kind, int contentStart)
    {
        var length = _html.Length;
        var contentEnd = length;
        var next = length;
        var search = contentStart;
        while (search < length)
        {
            var close = _html.IndexOf("</", search, StringComparison.Ordinal);
            if (close < 0)
            {
                break;
            }

            var nameStart = close + 2;
            var nameEnd = nameStart + name.Length;
            if (nameEnd <= length
                && EqualsLower(_html.AsSpan(nameStart, name.Length), name)
                && (nameEnd == length || IsNameEnd(_html[nameEnd])))
            {
                contentEnd = close;
                var tagEnd = ScanTag(nameStart, wantAddress: false, out _, out _, out _);
                next = tagEnd < 0 ? length : tagEnd;
                break;
            }

            search = nameStart;
        }

        if (_skipDepth > 0 || contentEnd <= contentStart)
        {
            return next;
        }

        switch (kind)
        {
            case ElementKind.RawDecoded:
                EmitText(contentStart, contentEnd);
                break;
            case ElementKind.RawLiteral:
                var block = name == "xmp";
                if (block)
                {
                    CloseParagraph();
                    _builder.EnterBlock(RichTextSourceBlock.Other);
                }

                SendRaw(_html.AsSpan(contentStart, contentEnd - contentStart));
                if (block)
                {
                    _builder.LeaveBlock();
                }

                break;
            default:
                break;
        }

        return next;
    }

    private void Push(string name, ElementKind kind)
    {
        var savedParagraphs = -1;
        var savedItems = -1;
        if (name is "table" or "td" or "th" or "caption")
        {
            // Eine Tabelle trennt: Ein Absatz ausserhalb wird von Marken darin nicht beendet.
            savedParagraphs = _paragraphsInScope;
            savedItems = _itemsInScope;
            _paragraphsInScope = 0;
            _itemsInScope = 0;
        }
        else if (kind is ElementKind.BulletList or ElementKind.NumberedList)
        {
            savedItems = _itemsInScope;
            _itemsInScope = 0;
        }

        // Wie im Browser: Eine Auszeichnung, die in einer Tabellenzelle offen bleibt, endet mit der Zelle.
        var savedFormats = name is "td" or "th" or "caption" ? new FormatCounts(_boldOpen, _italicOpen, _underlineOpen) : (FormatCounts?)null;
        _open.Add(new OpenElement(name, kind, savedParagraphs, savedItems, savedFormats));
        _openCount[name] = _openCount.GetValueOrDefault(name) + 1;
        switch (kind)
        {
            case ElementKind.BulletList:
                _builder.EnterList(numbered: false);
                break;
            case ElementKind.NumberedList:
                _builder.EnterList(numbered: true);
                break;
            case ElementKind.Item:
                _itemsInScope++;
                _builder.EnterItem();
                break;
            case ElementKind.Heading:
                _builder.EnterBlock(RichTextSourceBlock.Heading);
                break;
            case ElementKind.Paragraph:
                if (name == "p")
                {
                    _paragraphsInScope++;
                }

                _builder.EnterBlock(RichTextSourceBlock.Paragraph);
                break;
            default:
                _builder.EnterBlock(RichTextSourceBlock.Other);
                break;
        }
    }

    private void Pop()
    {
        var element = _open[^1];
        _open.RemoveAt(_open.Count - 1);
        _openCount[element.Name] = _openCount.GetValueOrDefault(element.Name) - 1;
        if (element.SavedFormats is { } formats)
        {
            for (; _boldOpen > formats.Bold; _boldOpen--)
            {
                _builder.EndFormat(RichTextBuilder.Bold);
            }

            for (; _italicOpen > formats.Italic; _italicOpen--)
            {
                _builder.EndFormat(RichTextBuilder.Italic);
            }

            for (; _underlineOpen > formats.Underline; _underlineOpen--)
            {
                _builder.EndFormat(RichTextBuilder.Underline);
            }
        }

        switch (element.Kind)
        {
            case ElementKind.BulletList or ElementKind.NumberedList:
                _builder.LeaveList();
                break;
            case ElementKind.Item:
                _itemsInScope--;
                _builder.LeaveItem();
                break;
            default:
                if (element.Name == "p")
                {
                    _paragraphsInScope--;
                }

                _builder.LeaveBlock();
                break;
        }

        if (element.SavedParagraphs >= 0)
        {
            _paragraphsInScope = element.SavedParagraphs;
        }

        if (element.SavedItems >= 0)
        {
            _itemsInScope = element.SavedItems;
        }
    }

    /// <summary>Schliesst alle Elemente bis und mit dem innersten namens <paramref name="name"/>.</summary>
    private void PopTo(string name)
    {
        while (_open.Count > 0)
        {
            var found = _open[^1].Name == name;
            Pop();
            if (found)
            {
                return;
            }
        }
    }

    /// <summary>Ein Blockelement beendet einen offenen Absatz (<c>p</c>), auch ohne dessen Endmarke.</summary>
    private void CloseParagraph()
    {
        if (_paragraphsInScope > 0)
        {
            PopTo("p");
        }
    }

    private void CloseLink()
    {
        var address = _linkAddress;
        var shown = _linkText;
        _linkAddress = null;
        _linkText = null;
        if (string.IsNullOrEmpty(address)
            || shown is null
            || address.StartsWith('#')
            || address.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var bare = address.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? address[7..] : address;
        if (bare.Length == 0 || shown.ToString().Contains(bare, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Der sichtbare Text nennt die Adresse nicht: Sie bleibt in Klammern dahinter erhalten.
        _builder.Text(" (" + address + ")");
    }

    /// <summary>Text zwischen zwei Marken: Zeichenreferenzen werden aufgelöst.</summary>
    private void EmitText(int start, int end)
    {
        if (_skipDepth > 0)
        {
            return;
        }

        var text = _html.AsSpan(start, end - start);
        while (!text.IsEmpty)
        {
            var reference = text.IndexOf('&');
            if (reference < 0)
            {
                SendRaw(text);
                return;
            }

            if (reference > 0)
            {
                SendRaw(text[..reference]);
            }

            text = text[reference..];
            var used = DecodeReference(text, out var decoded);
            if (used == 0)
            {
                Send("&");
                text = text[1..];
            }
            else
            {
                Send(decoded);
                text = text[used..];
            }
        }
    }

    /// <summary>Löst alle Zeichenreferenzen eines Attributwerts auf.</summary>
    private static string DecodeAll(ReadOnlySpan<char> text)
    {
        var result = new StringBuilder(text.Length);
        while (!text.IsEmpty)
        {
            var reference = text.IndexOf('&');
            if (reference < 0)
            {
                result.Append(text);
                break;
            }

            result.Append(text[..reference]);
            text = text[reference..];
            var used = DecodeReference(text, out var decoded);
            if (used == 0)
            {
                result.Append('&');
                text = text[1..];
            }
            else
            {
                result.Append(decoded);
                text = text[used..];
            }
        }

        return result.ToString();
    }

    /// <summary>Text der Quelle, wie er dasteht; ein Zeilenende aus CR und LF ist ein Zeilenumbruch.</summary>
    private void SendRaw(ReadOnlySpan<char> text)
    {
        var start = 0;
        for (var index = 0; index + 1 < text.Length; index++)
        {
            if (text[index] == '\r' && text[index + 1] == '\n')
            {
                Send(text[start..index]);
                start = index + 1;
            }
        }

        Send(text[start..]);
    }

    private void Send(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return;
        }

        _builder.Text(text);
        if (_linkText is { Length: < 512 } shown)
        {
            shown.Append(text.Length > 512 ? text[..512] : text);
        }
    }

    /// <summary>Ein offenes Element und die Zähler, die es beim Schliessen wiederherstellt (-1: keine).</summary>
    private readonly record struct OpenElement(
        string Name,
        ElementKind Kind,
        int SavedParagraphs,
        int SavedItems,
        FormatCounts? SavedFormats);

    /// <summary>Zahl der offenen Auszeichnungen beim Beginn einer Tabellenzelle.</summary>
    private readonly record struct FormatCounts(int Bold, int Italic, int Underline);
}

/// <summary>Zeichen 0x80 bis 0x9F der Windows-Codepage 1252; alle übrigen Bytes entsprechen Latin-1.</summary>
internal static class LegacyCodePage
{
    private const string High =
        "\x20AC\x0081\x201A\x0192\x201E\x2026\x2020\x2021\x02C6\x2030\x0160\x2039\x0152\x008D\x017D\x008F"
        + "\x0090\x2018\x2019\x201C\x201D\x2022\x2013\x2014\x02DC\x2122\x0161\x203A\x0153\x009D\x017E\x0178";

    /// <summary>Das Zeichen zu einem Byte der Codepage 1252.</summary>
    internal static char Decode(byte code) => code is >= 0x80 and <= 0x9F ? High[code - 0x80] : (char)code;
}
