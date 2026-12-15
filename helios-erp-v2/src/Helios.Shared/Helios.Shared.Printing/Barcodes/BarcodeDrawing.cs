using System.Globalization;
using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.Barcodes;

/// <summary>Ein Bild für den Fluss, bereit für die PDF-Bibliothek: Inhalt, gezeichnete Grösse und Glättung.</summary>
/// <param name="Image">Das geprüfte Bild.</param>
/// <param name="WidthMm">Gezeichnete Breite.</param>
/// <param name="HeightMm">Gezeichnete Höhe.</param>
/// <param name="Interpolate">Glätten beim Vergrössern; bei Strichcodes aus, damit die Kanten scharf bleiben.</param>
internal sealed record FlowImage(LoadedImage Image, double WidthMm, double HeightMm, bool Interpolate);

/// <summary>
/// Zeichnet einen Strichcode als Bild in Graustufen, das die PDF-Bibliothek ohne Glättung auf die verlangte Fläche
/// streckt: Jedes Modul ist eine ganze Zahl von Bildpunkten, die Ruhezone gehört zum Bild (Code 128 je 10 Module links und
/// rechts, QR 4 Module rundum). Code 128 ist eine Zeile hoch, denn alle Zeilen wären gleich; QR ist quadratisch.
/// </summary>
internal static class BarcodeDrawing
{
    /// <summary>Ruhezone des Code 128 links und rechts in Modulen.</summary>
    public const int Code128QuietModules = PrintBarcodeRules.Code128QuietModules;

    /// <summary>Ruhezone des QR-Codes rundum in Modulen.</summary>
    public const int QrQuietModules = PrintBarcodeRules.QrQuietModules;

    /// <summary>Höchste Breite des Bilds eines Code 128 in Bildpunkten.</summary>
    private const int Code128MaxPixels = 2400;

    /// <summary>Höchste Seite des Bilds eines QR-Codes in Bildpunkten.</summary>
    private const int QrMaxPixels = 1200;

    /// <summary>Höchste Anzahl Bildpunkte je Modul.</summary>
    private const int MaxPixelsPerModule = 8;

    /// <summary>Das Bild des Codes und seine Grösse im Fluss. Der Baustein ist geprüft (<see cref="PrintCodeChecker"/>).</summary>
    /// <param name="barcode">Der Baustein.</param>
    /// <param name="highestMm">Höhe, die die Seite tatsächlich bietet (Satzspiegel ohne Fusszeile).</param>
    /// <exception cref="PrintDocumentException">Der Text verletzt <see cref="PrintBarcodeRules"/>, oder Code und Klartext
    /// sind höher als die Seite bietet.</exception>
    public static FlowImage Draw(PrintBarcode barcode, double highestMm)
    {
        ArgumentNullException.ThrowIfNull(barcode);
        var heightMm = barcode.Symbology == PrintBarcodeSymbology.QrCode
            ? Math.Min(barcode.WidthMm, barcode.HeightMm)
            : barcode.HeightMm;
        var neededMm = heightMm + (barcode.ShowText ? PrintBarcodeRules.TextLineMm : 0);
        if (neededMm > highestMm + 0.01)
        {
            throw new PrintDocumentException(
                $"Die Seite ist zu niedrig für einen Strichcode von {Number(neededMm)} mm Höhe: Zwischen dem oberen Rand und der Fusszeile bleiben {Number(highestMm)} mm.");
        }

        if (barcode.Symbology == PrintBarcodeSymbology.Code128)
        {
            var (png, width) = Code128Png(barcode.Text);
            return new FlowImage(Loaded(png, width, 1), barcode.WidthMm, heightMm, Interpolate: false);
        }

        var (qrPng, side) = QrPng(barcode.Text);
        return new FlowImage(Loaded(qrPng, side, side), heightMm, heightMm, Interpolate: false);
    }

    /// <summary>Das Bild eines Code 128 samt Ruhezone: eine Zeile, Breite in Bildpunkten.</summary>
    internal static (byte[] Png, int Width) Code128Png(string text)
    {
        var modules = Code128.Modules(text);
        var total = modules.Sum() + (2 * Code128QuietModules);
        var perModule = Math.Clamp(Code128MaxPixels / total, 1, MaxPixelsPerModule);
        var width = total * perModule;
        var png = BarcodePng.Encode(width, 1, (_, pixels) =>
        {
            pixels.Fill(BarcodePng.Light);
            var position = Code128QuietModules * perModule;
            for (var index = 0; index < modules.Count; index++)
            {
                var length = modules[index] * perModule;
                if (index % 2 == 0)
                {
                    pixels.Slice(position, length).Fill(BarcodePng.Dark);
                }

                position += length;
            }
        });
        return (png, width);
    }

    /// <summary>Das Bild eines QR-Codes samt Ruhezone: quadratisch, Seite in Bildpunkten.</summary>
    internal static (byte[] Png, int Side) QrPng(string text)
    {
        var code = QrCodeMatrix.Create(text);
        var total = code.Size + (2 * QrQuietModules);
        var perModule = Math.Clamp(QrMaxPixels / total, 1, MaxPixelsPerModule);
        var side = total * perModule;
        var png = BarcodePng.Encode(side, side, (row, pixels) =>
        {
            pixels.Fill(BarcodePng.Light);
            var moduleRow = (row / perModule) - QrQuietModules;
            if (moduleRow < 0 || moduleRow >= code.Size)
            {
                return;
            }

            for (var column = 0; column < code.Size; column++)
            {
                if (code.Modules[moduleRow, column])
                {
                    pixels.Slice((column + QrQuietModules) * perModule, perModule).Fill(BarcodePng.Dark);
                }
            }
        });
        return (png, side);
    }

    private static LoadedImage Loaded(byte[] png, int width, int height) =>
        new("base64:" + Convert.ToBase64String(png), width, height);

    private static string Number(double value) =>
        value.ToString("#,0.##", CultureInfo.InvariantCulture).Replace(',', '\'');
}
