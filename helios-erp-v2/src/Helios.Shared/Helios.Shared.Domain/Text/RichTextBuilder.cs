using System.Globalization;
using System.Text;

namespace Helios.Shared.Domain.Text;

/// <summary>Art eines Blockelements der Quelle; sie bestimmt, was an seinen Grenzen geschieht.</summary>
internal enum RichTextSourceBlock
{
    /// <summary><c>p</c> und <c>div</c>: ein Absatz; ohne jeden Inhalt eine Leerzeile.</summary>
    Paragraph,

    /// <summary>Überschrift: ein Absatz, dessen Text fett ist.</summary>
    Heading,

    /// <summary>Jedes andere Blockelement: nur eine Absatzgrenze.</summary>
    Other,
}

/// <summary>Art einer Liste.</summary>
internal enum RichTextListKind
{
    /// <summary>Keine Liste: ein gewöhnlicher Absatz.</summary>
    None,

    /// <summary>Aufzählung (<c>ul</c>).</summary>
    Bullet,

    /// <summary>Nummerierung (<c>ol</c>).</summary>
    Numbered,
}

/// <summary>
/// Baut einen formatierten Text in seiner Normalform auf. Die Quelle (HTML-Zerleger, RTF-Leser,
/// reiner Text) meldet nur Ereignisse; ausgegeben werden ausschliesslich die hier fest
/// hinterlegten Marken und maskierter Text. Darum kann kein Element und kein Attribut der Quelle
/// in das Ergebnis gelangen.
/// </summary>
/// <remarks>
/// Dieselbe Logik steht in <c>web/src/lib/richText.ts</c>; beide Seiten müssen dieselbe
/// Normalform liefern. Wer hier etwas ändert, ändert es auch dort.
/// </remarks>
internal sealed class RichTextBuilder
{
    internal const int Bold = 1;
    internal const int Italic = 2;
    internal const int Underline = 4;

    // Feste Reihenfolge der Verschachtelung: strong aussen, dann em, dann u.
    private static readonly int[] Order = [Bold, Italic, Underline];
    private static readonly string[] OpenTags = ["<strong>", "<em>", "<u>"];
    private static readonly string[] CloseTags = ["</strong>", "</em>", "</u>"];

    private readonly List<Block> _blocks = [];
    private readonly List<Frame> _frames = [];
    private readonly StringBuilder _pending = new();
    private int _pendingFlags;
    private Block? _list;
    private int _listDepth;
    private bool _inItem;
    private List<Run>? _line;
    private bool _lineVisible;
    private bool _lineBreaks;
    private bool _lineExplicit;
    private bool _needBreak;
    private int _bold;
    private int _italic;
    private int _underline;
    private int _produced;
    private bool _finished;

    /// <summary>Es gibt Inhalt, der noch zu keinem Absatz und keinem Eintrag gehört.</summary>
    internal bool HasOpenLine => _line is not null || _pending.Length > 0;

    private int Flags => (_bold > 0 ? Bold : 0) | (_italic > 0 ? Italic : 0) | (_underline > 0 ? Underline : 0);

    /// <summary>Zeichen, die in keinem Text stehen: Steuerzeichen ausser Tabulator und Zeilenumbruch.</summary>
    internal static bool IsDropped(char character) =>
        (character < 0x20 && character != '\t' && character != '\n') || (character >= 0x7F && character <= 0x9F);

    /// <summary>Zeichen ohne sichtbare Wirkung (Leerraum, geschütztes Leerzeichen, Trennhilfen).</summary>
    internal static bool IsInvisible(char character) =>
        character <= 0x20
        || character == 0xA0
        || character == 0xAD
        || character == 0x1680
        || (character >= 0x2000 && character <= 0x200F)
        || (character >= 0x2028 && character <= 0x202F)
        || (character >= 0x205F && character <= 0x2064)
        || character == 0x3000
        || character == 0xFEFF;

    /// <summary>Maskiert <c>&amp;</c>, <c>&lt;</c> und <c>&gt;</c>; alle anderen Zeichen bleiben.</summary>
    internal static void AppendEncoded(StringBuilder target, ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            var special = text.IndexOfAny('&', '<', '>');
            if (special < 0)
            {
                target.Append(text);
                return;
            }

            target.Append(text[..special]);
            target.Append(text[special] switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                _ => "&gt;",
            });
            text = text[(special + 1)..];
        }
    }

    /// <summary>Text der Quelle; Zeichenreferenzen sind bereits aufgelöst.</summary>
    internal void Text(ReadOnlySpan<char> text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\r')
            {
                character = '\n';
            }

            if (char.IsHighSurrogate(character))
            {
                // Nur vollständige Paare; ein einzelnes halbes Zeichen liesse sich nicht speichern.
                if (index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
                {
                    Append(character, text[index + 1]);
                    index++;
                }

                continue;
            }

            if (char.IsLowSurrogate(character) || IsDropped(character))
            {
                continue;
            }

            Append(character, '\0');
        }
    }

    /// <summary>Zeilenumbruch im Absatz (<c>br</c>).</summary>
    internal void LineBreak()
    {
        if (_needBreak)
        {
            AddBreak();
            _needBreak = false;
        }

        AddBreak();
    }

    /// <summary>Beginn einer Auszeichnung (<see cref="Bold"/>, <see cref="Italic"/>, <see cref="Underline"/>).</summary>
    internal void StartFormat(int flag)
    {
        switch (flag)
        {
            case Bold:
                _bold++;
                break;
            case Italic:
                _italic++;
                break;
            case Underline:
                _underline++;
                break;
            default:
                break;
        }
    }

    /// <summary>Ende einer Auszeichnung.</summary>
    internal void EndFormat(int flag)
    {
        switch (flag)
        {
            case Bold:
                _bold = Math.Max(0, _bold - 1);
                break;
            case Italic:
                _italic = Math.Max(0, _italic - 1);
                break;
            case Underline:
                _underline = Math.Max(0, _underline - 1);
                break;
            default:
                break;
        }
    }

    /// <summary>Setzt die Auszeichnung als Ganzes (Quellen mit Zustand statt Elementen, z. B. RTF).</summary>
    internal void SetFormat(int flags)
    {
        _bold = (flags & Bold) != 0 ? 1 : 0;
        _italic = (flags & Italic) != 0 ? 1 : 0;
        _underline = (flags & Underline) != 0 ? 1 : 0;
    }

    /// <summary>Beginn eines Blockelements.</summary>
    internal void EnterBlock(RichTextSourceBlock kind)
    {
        if (_inItem)
        {
            // Im Eintrag einer Liste gibt es keine Absätze: Die Grenze wird ein Zeilenumbruch.
            _needBreak = _lineVisible;
        }
        else
        {
            FlushLine();
            CloseImplicitList();
        }

        _frames.Add(new Frame(kind, _produced));
        if (kind == RichTextSourceBlock.Heading)
        {
            _bold++;
        }
    }

    /// <summary>Ende des zuletzt begonnenen Blockelements.</summary>
    internal void LeaveBlock()
    {
        if (_frames.Count == 0)
        {
            return;
        }

        var frame = _frames[^1];
        _frames.RemoveAt(_frames.Count - 1);
        if (frame.Kind == RichTextSourceBlock.Heading)
        {
            _bold = Math.Max(0, _bold - 1);
        }

        if (_inItem)
        {
            _needBreak = _lineVisible;
            return;
        }

        FlushLine();
        CloseImplicitList();
        if (frame.Kind == RichTextSourceBlock.Paragraph && frame.Produced == _produced && _list is null)
        {
            // Ein Absatz ohne jeden Inhalt ist eine Leerzeile.
            AddParagraph([]);
        }
    }

    /// <summary>Beginn einer Liste. Eine Liste in einer Liste wird in die äussere eingeebnet.</summary>
    internal void EnterList(bool numbered)
    {
        if (!_lineVisible)
        {
            // Ein Eintrag, der nur eine weitere Liste umschliesst, ist kein leerer Eintrag.
            _lineExplicit = false;
        }

        FlushLine();
        if (_listDepth == 0 || _list is null)
        {
            _list = new Block(isList: true, numbered);
        }

        _listDepth++;
        _inItem = false;
    }

    /// <summary>Ende einer Liste.</summary>
    internal void LeaveList()
    {
        FlushLine();
        if (_listDepth > 0)
        {
            _listDepth--;
        }

        _inItem = false;
        if (_listDepth == 0)
        {
            _list = null;
        }
    }

    /// <summary>Beginn eines Eintrags. Ohne umgebende Liste entsteht eine Aufzählung.</summary>
    internal void EnterItem()
    {
        FlushLine();
        _list ??= new Block(isList: true, numbered: false);
        _inItem = true;
        _line = [];
        _lineExplicit = true;
    }

    /// <summary>Ende eines Eintrags.</summary>
    internal void LeaveItem()
    {
        FlushLine();
        _inItem = false;
    }

    /// <summary>
    /// Schliesst den laufenden Absatz einer Quelle, die erst am Ende des Absatzes weiss, ob er ein
    /// Eintrag einer Liste ist (RTF). Ein Absatz ohne sichtbares Zeichen ist eine Leerzeile, ein
    /// solcher Eintrag entfällt. Leerraum am Ende des Absatzes entfällt.
    /// </summary>
    internal void EndParagraph(RichTextListKind kind)
    {
        var line = TakeLine(out var visible, out _, out _);
        if (kind == RichTextListKind.None)
        {
            _list = null;
            AddParagraph(visible && line is not null ? Trim(line, trailingSpaces: true) : []);
            return;
        }

        var numbered = kind == RichTextListKind.Numbered;
        if (_list is null || _list.Numbered != numbered)
        {
            _list = new Block(isList: true, numbered);
        }

        if (visible && line is not null)
        {
            AddItem(Trim(line, trailingSpaces: true));
        }
    }

    /// <summary>Wahr, wenn der Text kein sichtbares Zeichen enthält.</summary>
    internal bool IsEmpty()
    {
        Finish();
        return _blocks.Count == 0;
    }

    /// <summary>Der formatierte Text in Normalform.</summary>
    internal string ToHtml()
    {
        Finish();
        if (_blocks.Count == 0)
        {
            return string.Empty;
        }

        var html = new StringBuilder();
        foreach (var block in _blocks)
        {
            if (!block.IsList)
            {
                html.Append("<p>");
                AppendInline(html, block.Lines[0]);
                html.Append("</p>");
                continue;
            }

            html.Append(block.Numbered ? "<ol>" : "<ul>");
            foreach (var item in block.Lines)
            {
                html.Append("<li>");
                AppendInline(html, item);
                html.Append("</li>");
            }

            html.Append(block.Numbered ? "</ol>" : "</ul>");
        }

        return html.ToString();
    }

    /// <summary>Der reine Text: je Absatz und Eintrag eine Zeile, <c>br</c> als Zeilenumbruch.</summary>
    internal string ToPlainText()
    {
        Finish();
        var text = new StringBuilder();
        var first = true;
        foreach (var block in _blocks)
        {
            var number = 0;
            foreach (var line in block.Lines)
            {
                if (!first)
                {
                    text.Append('\n');
                }

                first = false;
                if (block.IsList)
                {
                    number++;
                    text.Append(block.Numbered ? number.ToString(CultureInfo.InvariantCulture) + ". " : "\x2022 ");
                }

                foreach (var run in line)
                {
                    if (run.Text is null)
                    {
                        text.Append('\n');
                    }
                    else
                    {
                        text.Append(run.Text);
                    }
                }
            }
        }

        return text.ToString();
    }

    /// <summary>Das Lesemodell: je Absatz und je Eintrag ein Block mit entmaskiertem Text.</summary>
    internal IReadOnlyList<RichTextBlock> ToBlocks()
    {
        Finish();
        var result = new List<RichTextBlock>();
        foreach (var block in _blocks)
        {
            var number = 0;
            foreach (var line in block.Lines)
            {
                var runs = new List<RichTextRun>(line.Count);
                foreach (var run in line)
                {
                    if (run.Text is null)
                    {
                        runs.Add(new RichTextRun(string.Empty, false, false, false, IsLineBreak: true));
                        continue;
                    }

                    var bold = (run.Flags & Bold) != 0;
                    var italic = (run.Flags & Italic) != 0;
                    var underline = (run.Flags & Underline) != 0;
                    if (runs.Count > 0
                        && runs[^1] is { IsLineBreak: false } previous
                        && previous.Bold == bold
                        && previous.Italic == italic
                        && previous.Underline == underline)
                    {
                        runs[^1] = previous with { Text = previous.Text + run.Text };
                        continue;
                    }

                    runs.Add(new RichTextRun(run.Text, bold, italic, underline, IsLineBreak: false));
                }

                if (!block.IsList)
                {
                    result.Add(new RichTextBlock(RichTextBlockKind.Paragraph, 0, runs));
                }
                else if (block.Numbered)
                {
                    number++;
                    result.Add(new RichTextBlock(RichTextBlockKind.NumberedItem, number, runs));
                }
                else
                {
                    result.Add(new RichTextBlock(RichTextBlockKind.BulletItem, 0, runs));
                }
            }
        }

        return result;
    }

    private static void AppendInline(StringBuilder html, List<Run> runs)
    {
        var open = 0;
        var nextText = -1;
        for (var index = 0; index < runs.Count; index++)
        {
            var run = runs[index];
            if (run.Text is null)
            {
                // Über einen Zeilenumbruch hinweg bleibt nur offen, was der folgende Text auch trägt.
                if (nextText <= index)
                {
                    nextText = index + 1;
                    while (nextText < runs.Count && runs[nextText].Text is null)
                    {
                        nextText++;
                    }
                }

                var kept = Keep(open, nextText < runs.Count ? runs[nextText].Flags : 0);
                Switch(html, open, kept);
                open = kept;
                html.Append("<br>");
                continue;
            }

            if (run.Flags != open)
            {
                Switch(html, open, run.Flags);
                open = run.Flags;
            }

            AppendEncoded(html, run.Text);
        }

        Switch(html, open, 0);
    }

    /// <summary>Die Marken, die beim Wechsel der Auszeichnung offen bleiben können.</summary>
    private static int Keep(int from, int to)
    {
        var keep = 0;
        foreach (var flag in Order)
        {
            if ((from & flag) != (to & flag))
            {
                break;
            }

            keep |= from & flag;
        }

        return keep;
    }

    /// <summary>Schliesst und öffnet Marken so, dass die feste Reihenfolge der Verschachtelung gilt.</summary>
    private static void Switch(StringBuilder html, int from, int to)
    {
        var keep = Keep(from, to);
        for (var index = Order.Length - 1; index >= 0; index--)
        {
            if ((from & Order[index]) != 0 && (keep & Order[index]) == 0)
            {
                html.Append(CloseTags[index]);
            }
        }

        for (var index = 0; index < Order.Length; index++)
        {
            if ((to & Order[index]) != 0 && (keep & Order[index]) == 0)
            {
                html.Append(OpenTags[index]);
            }
        }
    }

    /// <summary>
    /// Bereinigt die Ränder eines Absatzes mit sichtbarem Inhalt: Am Anfang entfällt Leerraum bis
    /// und mit dem letzten Zeilenumbruch, am Ende alles ab dem ersten Zeilenumbruch (Zeichen oder
    /// <c>br</c>), dem nur noch Leerraum folgt. Leerzeichen und Tabulatoren ohne Umbruch bleiben.
    /// </summary>
    private static List<Run> Trim(List<Run> line, bool trailingSpaces)
    {
        var cutRun = -1;
        var cutChar = 0;
        for (var runIndex = line.Count - 1; runIndex >= 0; runIndex--)
        {
            var text = line[runIndex].Text;
            if (text is null)
            {
                cutRun = runIndex;
                cutChar = 0;
                continue;
            }

            var index = text.Length - 1;
            for (; index >= 0; index--)
            {
                var character = text[index];
                if (character == '\n')
                {
                    cutRun = runIndex;
                    cutChar = index;
                }
                else if (character != ' ' && character != '\t')
                {
                    break;
                }
            }

            if (index >= 0)
            {
                break;
            }
        }

        if (cutRun >= 0)
        {
            line.RemoveRange(cutRun + 1, line.Count - cutRun - 1);
            var cut = line[cutRun];
            if (cutChar > 0 && cut.Text is not null)
            {
                line[cutRun] = cut with { Text = cut.Text[..cutChar] };
            }
            else
            {
                line.RemoveAt(cutRun);
            }
        }

        while (trailingSpaces && line.Count > 0)
        {
            var last = line[^1];
            if (last.Text is null)
            {
                break;
            }

            var trimmed = last.Text.TrimEnd(' ', '\t');
            if (trimmed.Length == 0)
            {
                line.RemoveAt(line.Count - 1);
                continue;
            }

            line[^1] = last with { Text = trimmed };
            break;
        }

        cutRun = -1;
        cutChar = 0;
        for (var runIndex = 0; runIndex < line.Count; runIndex++)
        {
            var text = line[runIndex].Text;
            if (text is null)
            {
                break;
            }

            var index = 0;
            for (; index < text.Length; index++)
            {
                var character = text[index];
                if (character == '\n')
                {
                    cutRun = runIndex;
                    cutChar = index + 1;
                }
                else if (character != ' ' && character != '\t')
                {
                    break;
                }
            }

            if (index < text.Length)
            {
                break;
            }
        }

        if (cutRun >= 0)
        {
            var cut = line[cutRun];
            if (cut.Text is not null)
            {
                line[cutRun] = cut with { Text = cut.Text[cutChar..] };
            }

            line.RemoveRange(0, cutRun);
        }

        line.RemoveAll(static run => run.Text is { Length: 0 });
        return line;
    }

    private void Append(char character, char lowSurrogate)
    {
        if (_needBreak)
        {
            if (character is ' ' or '\t' or '\n')
            {
                // Leerraum zwischen zwei Blöcken eines Eintrags gehört zu keinem von beiden.
                return;
            }

            AddBreak();
            _needBreak = false;
        }

        var flags = Flags;
        if (_pending.Length > 0 && _pendingFlags != flags)
        {
            ClosePending();
        }

        _line ??= [];
        _pendingFlags = flags;
        _pending.Append(character);
        if (lowSurrogate != '\0')
        {
            _pending.Append(lowSurrogate);
        }

        if (!_lineVisible && !IsInvisible(character))
        {
            _lineVisible = true;
        }
    }

    private void AddBreak()
    {
        ClosePending();
        _line ??= [];
        _line.Add(new Run(null, 0));
        _lineBreaks = true;
    }

    private void ClosePending()
    {
        if (_pending.Length == 0)
        {
            return;
        }

        _line ??= [];
        _line.Add(new Run(_pending.ToString(), _pendingFlags));
        _pending.Clear();
    }

    private List<Run>? TakeLine(out bool visible, out bool breaks, out bool explicitItem)
    {
        ClosePending();
        var line = _line;
        visible = _lineVisible;
        breaks = _lineBreaks;
        explicitItem = _lineExplicit;
        _line = null;
        _lineVisible = false;
        _lineBreaks = false;
        _lineExplicit = false;
        _needBreak = false;
        return line;
    }

    /// <summary>Schliesst den laufenden Absatz oder Eintrag.</summary>
    private void FlushLine()
    {
        var line = TakeLine(out var visible, out var breaks, out var explicitItem);
        if (line is null)
        {
            return;
        }

        if (_list is not null && _listDepth == 0 && !explicitItem)
        {
            // Inhalt hinter einem Eintrag ohne umgebende Liste: Er beendet diese Aufzählung.
            if (!visible && !breaks)
            {
                return;
            }

            _list = null;
        }

        if (_list is not null)
        {
            if (visible)
            {
                AddItem(Trim(line, trailingSpaces: false));
            }
            else if (explicitItem)
            {
                AddItem([]);
            }

            return;
        }

        if (visible)
        {
            AddParagraph(Trim(line, trailingSpaces: false));
        }
        else if (breaks)
        {
            AddParagraph([]);
        }
    }

    private void CloseImplicitList()
    {
        if (_listDepth == 0)
        {
            _list = null;
        }
    }

    private void AddParagraph(List<Run> runs)
    {
        var block = new Block(isList: false, numbered: false);
        block.Lines.Add(runs);
        _blocks.Add(block);
        _produced++;
    }

    private void AddItem(List<Run> runs)
    {
        if (_list is null)
        {
            return;
        }

        if (_list.Lines.Count == 0)
        {
            _blocks.Add(_list);
        }

        _list.Lines.Add(runs);
        _produced++;
    }

    /// <summary>Schliesst den Text ab: Leere Absätze und leere Einträge am Ende entfallen.</summary>
    private void Finish()
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        FlushLine();
        for (var index = _blocks.Count - 1; index >= 0; index--)
        {
            var lines = _blocks[index].Lines;
            while (lines.Count > 0 && lines[^1].Count == 0)
            {
                lines.RemoveAt(lines.Count - 1);
            }

            if (lines.Count > 0)
            {
                break;
            }

            _blocks.RemoveAt(index);
        }
    }

    /// <summary>Ein Stück Text mit einheitlicher Auszeichnung; ohne Text ein Zeilenumbruch.</summary>
    private readonly record struct Run(string? Text, int Flags);

    /// <summary>Ein begonnenes Blockelement und die Zahl der bis dahin entstandenen Absätze.</summary>
    private readonly record struct Frame(RichTextSourceBlock Kind, int Produced);

    /// <summary>Ein Absatz (genau eine Zeile) oder eine Liste (je Eintrag eine Zeile).</summary>
    private sealed class Block(bool isList, bool numbered)
    {
        public bool IsList { get; } = isList;

        public bool Numbered { get; } = numbered;

        public List<List<Run>> Lines { get; } = [];
    }
}
