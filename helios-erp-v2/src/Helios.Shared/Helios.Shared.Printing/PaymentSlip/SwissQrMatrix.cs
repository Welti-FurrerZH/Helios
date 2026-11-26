using Helios.Shared.Application.Printing;
using QRCoder;
using QRCoder.Exceptions;

namespace Helios.Shared.Printing.PaymentSlip;

/// <summary>Die Matrix eines QR-Codes ohne Ruhezone.</summary>
/// <param name="Version">Version des QR-Codes (1 bis 25).</param>
/// <param name="Modules">Die Module: <c>[Zeile, Spalte]</c>, wahr = dunkel.</param>
internal sealed record SwissQrCode(int Version, bool[,] Modules)
{
    /// <summary>Anzahl Module je Seite.</summary>
    public int Size => Modules.GetLength(0);
}

/// <summary>
/// Bildet die Matrix des «Swiss QR Code» mit der Bibliothek QRCoder: Fehlerkorrekturstufe M, Kodierung UTF-8 im
/// Byte-Modus ohne ECI-Kopf, höchstens Version 25. Die Bibliothek liefert nur die Module; gezeichnet wird als Vektor.
/// </summary>
internal static class SwissQrMatrix
{
    /// <summary>Höchste Version nach der Norm (117 × 117 Module).</summary>
    public const int MaxVersion = 25;

    /// <summary>Die Matrix zum Inhalt.</summary>
    /// <exception cref="PrintDocumentException">Der Inhalt braucht mehr als Version 25.</exception>
    public static SwissQrCode Create(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        try
        {
            using var data = QRCodeGenerator.GenerateQrCode(
                payload,
                QRCodeGenerator.ECCLevel.M,
                forceUtf8: true,
                utf8BOM: false,
                eciMode: QRCodeGenerator.EciMode.Default);
            if (data.Version > MaxVersion)
            {
                throw TooLong();
            }

            // Die Bibliothek legt eine Ruhezone um die Module; der Zahlteil hat seinen eigenen Rand.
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

            return new SwissQrCode(data.Version, modules);
        }
        catch (DataTooLongException)
        {
            throw TooLong();
        }
    }

    private static PrintDocumentException TooLong() =>
        new("Der Zahlteil ist ungültig: Der Inhalt des QR-Codes ist zu lang für einen QR-Code der Version 25 (Fehlerkorrektur M).");
}
