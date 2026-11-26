using System.Buffers.Binary;
using Helios.Shared.Application.Printing;
using PdfSharp.Drawing;

namespace Helios.Shared.Printing;

/// <summary>Ein geprüftes Bild, bereit für das PDF.</summary>
/// <param name="Name">Name, unter dem die PDF-Bibliothek das Bild aus dem Speicher liest.</param>
/// <param name="PixelWidth">Breite in Bildpunkten.</param>
/// <param name="PixelHeight">Höhe in Bildpunkten.</param>
internal sealed record LoadedImage(string Name, int PixelWidth, int PixelHeight)
{
    /// <summary>Höhe zu einer Breite bei gleichem Seitenverhältnis.</summary>
    public double HeightFor(double width) => width * PixelHeight / PixelWidth;

    /// <summary>Breite zu einer Höhe bei gleichem Seitenverhältnis.</summary>
    public double WidthFor(double height) => height * PixelWidth / PixelHeight;
}

/// <summary>
/// Prüft Bilder nach Regel 6 der Druckgrundlage: nur PNG und JPEG, erkannt an den ersten Bytes,
/// höchstens 2 MB. Jeder Mangel führt zu einer <see cref="PrintDocumentException"/>.
/// </summary>
internal static class PrintImages
{
    /// <summary>Höchste Grösse eines Bilds in Bytes.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>Höchste Anzahl Bildpunkte; schützt vor kleinen Dateien, die entpackt riesig sind.</summary>
    public const long MaxPixels = 40_000_000;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Prüft das Bild und liest seine Masse.</summary>
    /// <param name="image">Das Bild aus dem Druckdokument.</param>
    /// <param name="subject">Wovon die Meldung spricht, z. B. <c>Das Logo</c>.</param>
    public static LoadedImage Load(PrintImage image, string subject)
    {
        var content = image.Content;
        if (content is null || content.Length == 0)
        {
            throw new PrintDocumentException($"{subject} ist leer.");
        }

        if (content.Length > MaxBytes)
        {
            throw new PrintDocumentException($"{subject} ist grösser als 2 MB.");
        }

        var isPng = content.AsSpan().StartsWith(PngSignature);
        var isJpeg = content.Length > 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF;
        if (!isPng && !isJpeg)
        {
            throw new PrintDocumentException($"{subject} ist kein Bild im Format PNG oder JPEG.");
        }

        if (isPng)
        {
            // Die Masse stehen im ersten Abschnitt (IHDR); geprüft wird, bevor das Bild entpackt wird.
            if (content.Length < 33)
            {
                throw Unreadable(subject);
            }

            long width = BinaryPrimitives.ReadUInt32BigEndian(content.AsSpan(16));
            long height = BinaryPrimitives.ReadUInt32BigEndian(content.AsSpan(20));
            if (width == 0 || height == 0)
            {
                throw Unreadable(subject);
            }

            if (width * height > MaxPixels)
            {
                throw new PrintDocumentException($"{subject} hat zu viele Bildpunkte (höchstens 40 Millionen).");
            }
        }

        int pixelWidth;
        int pixelHeight;
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var decoded = XImage.FromStream(stream);
            pixelWidth = decoded.PixelWidth;
            pixelHeight = decoded.PixelHeight;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw Unreadable(subject);
        }

        if (pixelWidth <= 0 || pixelHeight <= 0)
        {
            throw Unreadable(subject);
        }

        if ((long)pixelWidth * pixelHeight > MaxPixels)
        {
            throw new PrintDocumentException($"{subject} hat zu viele Bildpunkte (höchstens 40 Millionen).");
        }

        return new LoadedImage("base64:" + Convert.ToBase64String(content), pixelWidth, pixelHeight);
    }

    private static PrintDocumentException Unreadable(string subject) =>
        new($"{subject} lässt sich nicht lesen: Die Datei ist beschädigt oder wird nicht unterstützt.");
}
