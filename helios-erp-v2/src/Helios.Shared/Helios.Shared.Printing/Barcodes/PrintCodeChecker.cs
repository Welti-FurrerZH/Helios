using System.Globalization;
using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.Barcodes;

/// <summary>
/// Prüfungen für <see cref="PrintBarcode"/> und <see cref="PrintPicture"/> im <see cref="PrintDocumentChecker"/>: Text nach
/// <see cref="PrintBarcodeRules"/>, Fläche grösser als 0 und höchstens so gross wie der Satzspiegel, Platz für eine Zeile
/// Klartext, Module mindestens <see cref="PrintBarcodeRules.MinModuleWidthMm"/> breit; Bild vorhanden und höchstens
/// 10 MB. Ob das Bild ein PNG oder JPEG ist, prüft das Laden (<see cref="PrintPictures"/>).
/// </summary>
internal static class PrintCodeChecker
{
    /// <summary>Prüft einen Strichcode.</summary>
    /// <exception cref="PrintDocumentException">Mangel mit deutscher Meldung.</exception>
    public static void CheckBarcode(PrintBarcode barcode, PrintPageSetup page)
    {
        var problem = PrintBarcodeRules.TextProblem(barcode.Text, barcode.Symbology);
        if (problem is not null)
        {
            throw new PrintDocumentException(problem);
        }

        var subject = barcode.Symbology == PrintBarcodeSymbology.Code128
            ? $"des Strichcodes «{Excerpt(barcode.Text)}»"
            : $"des QR-Codes «{Excerpt(barcode.Text)}»";
        var (contentWidth, contentHeight) = ContentArea(page);
        RequireSize(barcode.WidthMm, contentWidth, $"Die Breite {subject}", "Breite des Satzspiegels");
        RequireSize(barcode.HeightMm, contentHeight, $"Die Höhe {subject}", "Höhe des Satzspiegels");

        var drawnHeight = barcode.Symbology == PrintBarcodeSymbology.QrCode
            ? Math.Min(barcode.WidthMm, barcode.HeightMm)
            : barcode.HeightMm;
        if (barcode.ShowText && drawnHeight + PrintBarcodeRules.TextLineMm > contentHeight)
        {
            throw new PrintDocumentException(
                $"Die Höhe {subject} lässt mit dem Klartext darunter ({Number(PrintBarcodeRules.TextLineMm)} mm) keinen Platz im Satzspiegel ({Number(contentHeight)} mm hoch).");
        }

        var moduleProblem = PrintBarcodeRules.ModuleProblem(barcode.Text, barcode.Symbology, barcode.WidthMm, barcode.HeightMm);
        if (moduleProblem is not null)
        {
            throw new PrintDocumentException(moduleProblem);
        }
    }

    /// <summary>Prüft ein Bild im Fluss.</summary>
    /// <exception cref="PrintDocumentException">Mangel mit deutscher Meldung.</exception>
    public static void CheckPicture(PrintPicture picture, PrintPageSetup page)
    {
        var content = picture.Image?.Content;
        if (content is null || content.Length == 0)
        {
            throw new PrintDocumentException("Ein Bild ist leer.");
        }

        if (content.Length > PrintBarcodeRules.PictureMaxBytes)
        {
            throw new PrintDocumentException("Ein Bild ist grösser als 10 MB.");
        }

        var (contentWidth, contentHeight) = ContentArea(page);
        RequireSize(picture.MaxWidthMm, contentWidth, "Die höchste Breite eines Bilds", "Breite des Satzspiegels");
        RequireSize(picture.MaxHeightMm, contentHeight, "Die höchste Höhe eines Bilds", "Höhe des Satzspiegels");
    }

    /// <summary>Breite und Höhe des Satzspiegels: Seite ohne Ränder.</summary>
    internal static (double Width, double Height) ContentArea(PrintPageSetup page) =>
        (page.WidthMm - page.MarginLeftMm - page.MarginRightMm, page.HeightMm - page.MarginTopMm - page.MarginBottomMm);

    private static void RequireSize(double value, double maximum, string subject, string limit)
    {
        if (!double.IsFinite(value) || value <= 0 || value > maximum)
        {
            var shown = double.IsFinite(value) ? $"{Number(value)} mm" : "keine Zahl";
            throw new PrintDocumentException(
                $"{subject} ist ungültig ({shown}); erlaubt sind mehr als 0 bis {Number(maximum)} mm ({limit}).");
        }
    }

    private static string Excerpt(string text)
    {
        var line = text.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        return line.Length <= 30 ? line : line[..30] + "…";
    }

    /// <summary>Zahl in Schweizer Schreibweise für Meldungen: 5'000, 12.5.</summary>
    private static string Number(double value) =>
        value.ToString("#,0.##", CultureInfo.InvariantCulture).Replace(',', '\'');
}
