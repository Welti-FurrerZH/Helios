using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.Barcodes;

/// <summary>
/// Klartext unter einem Strichcode: immer eine Zeile, denn Prüfung (<see cref="PrintCodeChecker"/>) und Zeichnen
/// (<see cref="BarcodeDrawing"/>) rechnen mit <see cref="PrintBarcodeRules.TextLineMm"/> für genau eine Zeile.
/// Zeilenumbrüche und Tabulatoren werden Leerzeichen; was breiter ist als der Code, wird mit «…» gekürzt. Ein
/// umbrochener Klartext liefe sonst still über den unteren Rand der Etikette hinaus.
/// </summary>
internal static class BarcodeCaption
{
    private const string Ellipsis = "…";

    /// <summary>Reserve am Rand wie beim Umbrechen langer Wörter, damit Rundungen keine zweite Zeile ergeben.</summary>
    private const double ToleranceMm = 0.3;

    /// <summary>Der Klartext in einer Zeile, höchstens <paramref name="widthMm"/> breit.</summary>
    /// <param name="text">Inhalt des Codes.</param>
    /// <param name="measurer">Misst in der Schrift des Dokuments.</param>
    /// <param name="widthMm">Breite des Codes.</param>
    public static string Line(string? text, PrintTextMeasurer measurer, double widthMm)
    {
        var line = PrintText.Clean(text).Replace('\n', ' ').Replace('\t', ' ').Trim();
        var size = PrintBarcodeRules.TextSizePt;
        var available = widthMm - ToleranceMm;
        if (line.Length == 0 || measurer.WidthMm(line, size) <= available)
        {
            return line;
        }

        // Zeichen für Zeichen, solange Text und «…» Platz haben; ein Zeichenpaar wird nie geteilt.
        var room = available - measurer.WidthMm(Ellipsis, size);
        var used = 0d;
        var end = 0;
        while (end < line.Length)
        {
            var length = CharacterLength(line, end);
            var width = measurer.CharacterWidthMm(line, end, length, size, bold: false);
            if (used + width > room)
            {
                break;
            }

            used += width;
            end += length;
        }

        var cut = line[..end].TrimEnd();

        // Die Bibliothek misst die ganze Zeile; weicht sie von der Summe der Zeichen ab, wird weiter gekürzt.
        while (cut.Length > 0 && measurer.WidthMm(cut + Ellipsis, size) > available)
        {
            var last = cut.Length >= 2 && char.IsLowSurrogate(cut[^1]) && char.IsHighSurrogate(cut[^2]) ? 2 : 1;
            cut = cut[..^last].TrimEnd();
        }

        return cut + Ellipsis;
    }

    private static int CharacterLength(string text, int index) =>
        char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;
}
