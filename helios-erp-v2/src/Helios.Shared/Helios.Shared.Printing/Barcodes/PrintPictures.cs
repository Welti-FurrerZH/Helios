using System.Buffers.Binary;
using Helios.Shared.Application.Printing;
using PdfSharp.Drawing;

namespace Helios.Shared.Printing.Barcodes;

/// <summary>
/// Bilder im Fluss (<see cref="PrintPicture"/>): wie <see cref="PrintImages"/> nur PNG und JPEG, erkannt an den ersten
/// Bytes, höchstens 40 Millionen Bildpunkte, aber bis 10 MB (Bilder der Kundenartikel). Eingepasst in die höchste Fläche
/// mit gleichem Seitenverhältnis.
/// </summary>
internal static class PrintPictures
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Prüft das Bild, liest seine Masse und passt es in die Fläche ein.</summary>
    /// <param name="picture">Der Baustein (Masse geprüft durch <see cref="PrintCodeChecker"/>).</param>
    /// <param name="highestMm">Höchste Höhe, die die Seite tatsächlich bietet (Satzspiegel ohne Fusszeile).</param>
    public static FlowImage Fit(PrintPicture picture, double highestMm)
    {
        var image = Load(picture.Image);
        var maxHeight = Math.Min(picture.MaxHeightMm, highestMm);
        var scale = Math.Min(picture.MaxWidthMm / image.PixelWidth, maxHeight / image.PixelHeight);
        return new FlowImage(image, image.PixelWidth * scale, image.PixelHeight * scale, Interpolate: true);
    }

    /// <summary>Prüft das Bild und liest seine Masse.</summary>
    /// <exception cref="PrintDocumentException">Leer, grösser als 10 MB, kein PNG oder JPEG, zu viele Bildpunkte, unlesbar.</exception>
    public static LoadedImage Load(PrintImage? image)
    {
        const string subject = "Ein Bild";
        var content = image?.Content;
        if (content is null || content.Length == 0)
        {
            throw new PrintDocumentException($"{subject} ist leer.");
        }

        if (content.Length > PrintBarcodeRules.PictureMaxBytes)
        {
            throw new PrintDocumentException($"{subject} ist grösser als 10 MB.");
        }

        var isPng = content.AsSpan().StartsWith(PngSignature);
        var isJpeg = content.Length > 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF;
        if (!isPng && !isJpeg)
        {
            throw new PrintDocumentException($"{subject} ist keine Datei im Format PNG oder JPEG.");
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

            if (width * height > PrintImages.MaxPixels)
            {
                throw TooManyPixels(subject);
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

        if ((long)pixelWidth * pixelHeight > PrintImages.MaxPixels)
        {
            throw TooManyPixels(subject);
        }

        return new LoadedImage("base64:" + Convert.ToBase64String(content), pixelWidth, pixelHeight);
    }

    private static PrintDocumentException Unreadable(string subject) =>
        new($"{subject} lässt sich nicht lesen: Die Datei ist beschädigt oder wird nicht unterstützt.");

    private static PrintDocumentException TooManyPixels(string subject) =>
        new($"{subject} hat zu viele Bildpunkte (höchstens 40 Millionen).");
}
