using System.Globalization;
using Helios.Shared.Domain.Text;
using MigraDoc.DocumentObjectModel;

namespace Helios.Shared.Printing;

/// <summary>
/// Schreibt formatierten Text (<c>docs/druck/formatierte-texte.md</c>) als Absätze ins PDF:
/// Absatz, Aufzählung «•», Nummerierung, fett, kursiv, unterstrichen, Zeilenumbruch, Tabulator.
/// Gelesen wird ausschliesslich über <see cref="RichText.Parse"/>; dieses prüft den Text zuerst.
/// </summary>
internal static class RichTextWriter
{
    private const string Bullet = "\x2022";
    private const string NoBreakSpace = "\x00A0";

    /// <summary>Schreibt den Text und gibt die entstandenen Absätze zurück (leer bei leerem Text).</summary>
    /// <param name="target">Ziel: Abschnitt, Zelle oder Fusszeile.</param>
    /// <param name="richText">Der formatierte Text.</param>
    /// <param name="style">Absatzformat aus <see cref="PrintStyles"/>.</param>
    /// <param name="fontSizePt">Schriftgrösse des Absatzformats; bestimmt den Einzug der Listen.</param>
    /// <param name="widthMm">Breite der Absätze; längere Wörter werden umbrochen.</param>
    /// <param name="measurer">Misst Wörter in der Schrift des Dokuments; <c>null</c> = nicht umbrechen.</param>
    /// <param name="alignment">Ausrichtung der Absätze.</param>
    public static List<Paragraph> Write(
        DocumentElements target,
        string? richText,
        string style,
        double fontSizePt,
        double widthMm,
        PrintTextMeasurer? measurer,
        ParagraphAlignment alignment = ParagraphAlignment.Left)
    {
        var blocks = RichText.Parse(richText);
        var paragraphs = new List<Paragraph>(blocks.Count);
        foreach (var block in blocks)
        {
            var paragraph = target.AddParagraph();
            paragraph.Style = style;
            if (alignment != ParagraphAlignment.Left)
            {
                paragraph.Format.Alignment = alignment;
            }

            var atLineStart = true;
            var indentPt = 0.0;
            switch (block.Kind)
            {
                case RichTextBlockKind.BulletItem:
                    indentPt = StartListItem(paragraph, Bullet, fontSizePt * 1.5, alignment);
                    break;
                case RichTextBlockKind.NumberedItem:
                    var number = block.Number.ToString(CultureInfo.InvariantCulture) + ".";
                    indentPt = StartListItem(paragraph, number, fontSizePt * (1.0 + (0.6 * number.Length)), alignment);
                    break;
            }

            var lineWidthMm = widthMm - Unit.FromPoint(indentPt).Millimeter;

            var visible = false;
            foreach (var run in block.Runs)
            {
                if (run.IsLineBreak)
                {
                    paragraph.AddLineBreak();
                    atLineStart = true;
                    continue;
                }

                if (run.Text.Length == 0)
                {
                    continue;
                }

                visible = true;
                var fit = measurer is null ? null : new TextFit(measurer, lineWidthMm, fontSizePt, run.Bold);
                if (!run.Bold && !run.Italic && !run.Underline)
                {
                    PrintText.Append(paragraph.Elements, run.Text, ref atLineStart, fit);
                    continue;
                }

                var formatted = paragraph.AddFormattedText();
                if (run.Bold)
                {
                    formatted.Bold = true;
                }

                if (run.Italic)
                {
                    formatted.Italic = true;
                }

                if (run.Underline)
                {
                    formatted.Underline = Underline.Single;
                }

                PrintText.Append(formatted.Elements, run.Text, ref atLineStart, fit);
            }

            if (!visible && block.Kind == RichTextBlockKind.Paragraph)
            {
                // Ein leerer Absatz ist eine Leerzeile; das geschützte Leerzeichen gibt ihr die Höhe.
                paragraph.Elements.Add(new Text(NoBreakSpace));
            }

            paragraphs.Add(paragraph);
        }

        return paragraphs;
    }

    /// <summary>
    /// Zeichen oder Nummer eines Eintrags, dahinter der Text mit hängendem Einzug. Die Liste wird
    /// von Hand gesetzt: So braucht es keine Symbolschrift, und die Nummer kommt aus den Daten.
    /// </summary>
    /// <returns>Der Einzug des Textes in Punkt.</returns>
    private static double StartListItem(Paragraph paragraph, string marker, double indentPt, ParagraphAlignment alignment)
    {
        if (alignment != ParagraphAlignment.Left)
        {
            // Zentriert oder rechtsbündig gibt es keinen hängenden Einzug: Zeichen und Text in einer Zeile.
            paragraph.Elements.Add(new Text(marker + NoBreakSpace));
            return 0;
        }

        var indent = Unit.FromPoint(indentPt);
        paragraph.Format.LeftIndent = indent;
        paragraph.Format.FirstLineIndent = Unit.FromPoint(-indentPt);
        paragraph.Format.TabStops.ClearAll();
        paragraph.Format.TabStops.AddTabStop(indent);
        paragraph.Elements.Add(new Text(marker));
        paragraph.AddTab();
        return indentPt;
    }
}
