namespace Helios.Shared.Application.Printing;

/// <summary>Ausrichtung einer Tabellenspalte.</summary>
public enum PrintAlignment
{
    /// <summary>Linksbündig.</summary>
    Left,

    /// <summary>Zentriert.</summary>
    Center,

    /// <summary>Rechtsbündig (Zahlen).</summary>
    Right,
}

/// <summary>Art einer Tabellenzeile.</summary>
public enum PrintRowStyle
{
    /// <summary>Gewöhnliche Zeile.</summary>
    Normal,

    /// <summary>Titel einer Gruppe: fett über die ganze Breite; ausgegeben wird die erste Zelle.</summary>
    GroupHeader,

    /// <summary>Zwischensumme: mit Linie darüber.</summary>
    Subtotal,

    /// <summary>Total: fett, mit Linie darüber und doppelter Linie darunter.</summary>
    Total,
}

/// <summary>Ein Baustein des Inhalts. Die Bausteine stehen im Fluss untereinander.</summary>
public abstract record PrintBlock;

/// <summary>Überschrift (reiner Text).</summary>
/// <param name="Text">Der Text.</param>
/// <param name="Level">1 = Betreff oder Titel, 2 und 3 = Zwischentitel.</param>
public sealed record PrintHeading(string Text, int Level = 1) : PrintBlock;

/// <summary>Formatierter Text nach <c>docs/druck/formatierte-texte.md</c>.</summary>
/// <param name="RichText">Der formatierte Text, höchstens 1 MB.</param>
public sealed record PrintRichText(string RichText) : PrintBlock;

/// <summary>Zweispaltige Liste aus Bezeichnung und Wert.</summary>
/// <param name="Lines">Die Zeilen.</param>
public sealed record PrintKeyValues(IReadOnlyList<PrintInfoLine> Lines) : PrintBlock;

/// <summary>
/// Tabelle. Die Kopfzeile ist fett mit Linie darunter. Zellen sind reiner Text; Zahlen kommen
/// fertig formatiert und stehen in rechtsbündigen Spalten. Eine Zeile wird nie auf zwei Seiten
/// verteilt.
/// </summary>
/// <param name="Columns">Die Spalten.</param>
/// <param name="Rows">Die Zeilen; je Dokument höchstens 5'000.</param>
/// <param name="RepeatHeaderOnEachPage">Kopfzeile auf jeder Folgeseite wiederholen.</param>
public sealed record PrintTable(
    IReadOnlyList<PrintTableColumn> Columns,
    IReadOnlyList<PrintTableRow> Rows,
    bool RepeatHeaderOnEachPage = true) : PrintBlock;

/// <summary>Spalte einer Tabelle.</summary>
/// <param name="Header">Text der Kopfzeile.</param>
/// <param name="WidthMm">Breite; 0 = die Spalte teilt sich den Rest der Breite mit den anderen Spalten ohne Breite.</param>
/// <param name="Alignment">Ausrichtung der Kopfzeile und der Zellen.</param>
public sealed record PrintTableColumn(string Header, double WidthMm, PrintAlignment Alignment = PrintAlignment.Left);

/// <summary>Zeile einer Tabelle.</summary>
/// <param name="Cells">Die Zellen in der Reihenfolge der Spalten; fehlende Zellen bleiben leer.</param>
/// <param name="Style">Art der Zeile.</param>
public sealed record PrintTableRow(IReadOnlyList<string> Cells, PrintRowStyle Style = PrintRowStyle.Normal);

/// <summary>Senkrechter Abstand.</summary>
/// <param name="HeightMm">Höhe.</param>
public sealed record PrintSpacer(double HeightMm) : PrintBlock;

/// <summary>Seitenumbruch.</summary>
public sealed record PrintPageBreak : PrintBlock;

/// <summary>Grusszeile mit Platz oder Bild für die Unterschrift.</summary>
/// <param name="Caption">Grusszeile (reiner Text; Zeilenumbrüche bleiben erhalten).</param>
/// <param name="Image">Bild der Unterschrift; <c>null</c> = freier Platz zum Unterschreiben.</param>
public sealed record PrintSignature(string Caption, PrintImage? Image = null) : PrintBlock;
