using Helios.Shared.Printing.Fonts;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Helios.Shared.Printing.PaymentSlip;

/// <summary>
/// Die Seiten mit einem Zahlteil. Im Fluss des Dokuments steht für den Zahlteil ein leerer Platzhalter von 105 mm Höhe
/// mit dem vorbereiteten Zahlteil als Marke: Er hält den Platz frei und bestimmt die Seite. Gezeichnet wird der Zahlteil
/// an den Fuss dieser Seite, über die ganze Blattbreite; Fusstext und Seitenzahl dieser Seite rücken um 105 mm nach
/// oben und stehen unmittelbar über dem Zahlteil.
/// </summary>
internal static class PaymentSlipPages
{
    /// <summary>Der Zahlteil einer Seite (ab 1); <c>null</c> = die Seite hat keinen.</summary>
    public static PreparedPaymentSlip? Find(DocumentRenderer renderer, int page)
    {
        foreach (var info in renderer.GetRenderInfoFromPage(page) ?? [])
        {
            if (info.DocumentObject is Paragraph { Tag: PreparedPaymentSlip slip })
            {
                return slip;
            }
        }

        return null;
    }

    /// <summary>
    /// Schreibt eine Seite mit Zahlteil ins PDF: Kopf und Inhalt wie üblich, die Fusszeile um die Höhe des Zahlteils nach
    /// oben versetzt, zuletzt Empfangsschein und Zahlteil. Liefert <c>false</c>, ohne etwas zu schreiben, wenn die Seite
    /// keinen Zahlteil hat.
    /// </summary>
    /// <param name="prepared">Das umbrochene Dokument.</param>
    /// <param name="pdf">Das PDF, an das die Seite angefügt wird.</param>
    /// <param name="page">Nummer der Seite ab 1.</param>
    public static bool TryRender(PreparedPrint prepared, PdfDocument pdf, int page)
    {
        var renderer = prepared.Renderer;
        var formatted = renderer.FormattedDocument;
        var slip = Find(renderer, page);
        if (slip is null || formatted is null)
        {
            return false;
        }

        var pageInfo = formatted.GetPageInfo(page);
        var pdfPage = pdf.AddPage();
        pdfPage.Width = pageInfo.Width;
        pdfPage.Height = pageInfo.Height;
        pdfPage.Orientation = pageInfo.Orientation;

        using var graphics = XGraphics.FromPdfPage(pdfPage);
        renderer.RenderPage(graphics, page, PageRenderOptions.All & ~PageRenderOptions.RenderFooter);

        var state = graphics.Save();
        graphics.TranslateTransform(0, -Unit.FromMillimeter(PaymentSlipGeometry.HeightMm).Point);
        renderer.RenderPage(graphics, page, PageRenderOptions.RenderFooter);
        graphics.Restore(state);

        // Die Norm lässt für den Zahlteil nur wenige serifenlose Schriften zu; die Vorgabe des Drucks (Arial) gehört dazu.
        var fontName = PrintFontCatalog.Shared.ResolveFamily(PrintFontCatalog.DefaultFamily);
        PaymentSlipPainter.Draw(graphics, pageInfo.Height.Point, slip, fontName);
        return true;
    }
}
