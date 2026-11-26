namespace Helios.Shared.Domain.Text;

/// <summary>Art eines Blocks im Lesemodell eines formatierten Textes.</summary>
public enum RichTextBlockKind
{
    /// <summary>Absatz (<c>p</c>).</summary>
    Paragraph,

    /// <summary>Eintrag einer Aufzählung (<c>ul</c>/<c>li</c>).</summary>
    BulletItem,

    /// <summary>Eintrag einer Nummerierung (<c>ol</c>/<c>li</c>).</summary>
    NumberedItem,
}

/// <summary>Ein Stück Text mit einheitlicher Auszeichnung oder ein Zeilenumbruch.</summary>
/// <param name="Text">Entmaskierter Text; bei einem Zeilenumbruch leer.</param>
/// <param name="Bold">Fett.</param>
/// <param name="Italic">Kursiv.</param>
/// <param name="Underline">Unterstrichen.</param>
/// <param name="IsLineBreak">Zeilenumbruch im Absatz (<c>br</c>).</param>
public sealed record RichTextRun(string Text, bool Bold, bool Italic, bool Underline, bool IsLineBreak);

/// <summary>Ein Absatz oder ein Eintrag einer Liste.</summary>
/// <param name="Kind">Art des Blocks.</param>
/// <param name="Number">Laufende Nummer ab 1 je Nummerierung, sonst 0.</param>
/// <param name="Runs">Inhalt; leer bei einem leeren Absatz.</param>
public sealed record RichTextBlock(RichTextBlockKind Kind, int Number, IReadOnlyList<RichTextRun> Runs);
