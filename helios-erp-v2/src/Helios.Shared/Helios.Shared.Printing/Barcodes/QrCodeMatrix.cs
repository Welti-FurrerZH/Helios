using Helios.Shared.Application.Printing;
using QRCoder;
using QRCoder.Exceptions;

namespace Helios.Shared.Printing.Barcodes;

/// <summary>Die Module eines QR-Codes ohne Ruhezone.</summary>
/// <param name="Version">Version (1 bis 40).</param>
/// <param name="Modules">Die Module: <c>[Zeile, Spalte]</c>, wahr = dunkel.</param>
internal sealed record QrCodeModules(int Version, bool[,] Modules)
{
    /// <summary>Anzahl Module je Seite (21 + 4 × (Version − 1)).</summary>
    public int Size => Modules.GetLength(0);
}

/// <summary>
/// Bildet die Module eines QR-Codes mit der Bibliothek QRCoder wie der Zahlteil (<c>PaymentSlip/SwissQrMatrix.cs</c>):
/// Fehlerkorrektur M, Inhalt UTF-8 im Byte-Modus ohne BOM und ohne ECI-Kopf; anders als dort bis Version 40.
/// </summary>
internal static class QrCodeMatrix
{
    /// <summary>Höchste Version eines QR-Codes (177 × 177 Module).</summary>
    public const int MaxVersion = 40;

    /// <summary>Die Module zum Inhalt.</summary>
    /// <exception cref="PrintDocumentException">Der Inhalt verletzt <see cref="PrintBarcodeRules"/> oder passt in keine Version.</exception>
    public static QrCodeModules Create(string text)
    {
        var problem = PrintBarcodeRules.TextProblem(text, PrintBarcodeSymbology.QrCode);
        if (problem is not null)
        {
            throw new PrintDocumentException(problem);
        }

        try
        {
            using var data = QRCodeGenerator.GenerateQrCode(
                text,
                QRCodeGenerator.ECCLevel.M,
                forceUtf8: true,
                utf8BOM: false,
                eciMode: QRCodeGenerator.EciMode.Default);

            // Die Bibliothek legt eine Ruhezone um die Module; der Druck setzt seine eigene.
            var size = 21 + (4 * (data.Version - 1));
            var matrix = data.ModuleMatrix;
            var offset = (matrix.Count - size) / 2;
            var modules = new bool[size, size];
            for (var row = 0; row < size; row++)
            {
                var line = matrix[row + offset];
                for (var column = 0; column < size; column++)
                {
                    modules[row, column] = line[column + offset];
                }
            }

            return new QrCodeModules(data.Version, modules);
        }
        catch (DataTooLongException)
        {
            throw new PrintDocumentException("Der Inhalt eines QR-Codes ist zu lang für einen QR-Code der Version 40 (Fehlerkorrektur M).");
        }
    }
}
