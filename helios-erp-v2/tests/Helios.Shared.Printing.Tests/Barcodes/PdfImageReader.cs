using PdfSharp.Pdf;

namespace Helios.Shared.Printing.Tests.Barcodes;

/// <summary>Ein Bild aus dem PDF, entpackt: Bildpunkte als Helligkeit 0 (schwarz) bis 255 (weiss).</summary>
/// <param name="Width">Breite in Bildpunkten.</param>
/// <param name="Height">Höhe in Bildpunkten.</param>
/// <param name="Gray">Helligkeit je Bildpunkt, Zeile für Zeile.</param>
/// <param name="Interpolate">Wert von <c>/Interpolate</c>; <c>false</c>, wenn er fehlt.</param>
internal sealed record PdfImage(int Width, int Height, byte[] Gray, bool Interpolate)
{
    public bool IsDark(int x, int y) => Gray[(y * Width) + x] < 128;
}

/// <summary>Liest die Bilder einer Seite aus dem PDF wieder heraus (Graustufen oder RGB, 8 Bit).</summary>
internal static class PdfImageReader
{
    public static List<PdfImage> Images(PdfProbe probe, int pageNumber)
    {
        var result = new List<PdfImage>();
        var objects = probe.Document.Pages[pageNumber - 1].Resources.Elements.GetDictionary("/XObject");
        if (objects is null)
        {
            return result;
        }

        foreach (var key in objects.Elements.Keys)
        {
            var image = objects.Elements.GetDictionary(key);
            if (image?.Elements.GetName("/Subtype") == "/Image")
            {
                result.Add(Decode(image));
            }
        }

        return result;
    }

    private static PdfImage Decode(PdfDictionary image)
    {
        var width = image.Elements.GetInteger("/Width");
        var height = image.Elements.GetInteger("/Height");
        var bits = image.Elements.GetInteger("/BitsPerComponent");
        var colorSpace = image.Elements.GetName("/ColorSpace");
        var interpolate = image.Elements.GetBoolean("/Interpolate");
        var data = image.Stream.UnfilteredValue;
        if (bits != 8)
        {
            throw new InvalidOperationException($"Nicht unterstützt: {bits} Bit je Kanal.");
        }

        var components = colorSpace switch
        {
            "/DeviceGray" => 1,
            "/DeviceRGB" => 3,
            _ => throw new InvalidOperationException($"Nicht unterstützt: Farbraum {colorSpace}."),
        };

        var gray = new byte[width * height];
        for (var index = 0; index < gray.Length; index++)
        {
            gray[index] = data[index * components];
        }

        return new PdfImage(width, height, gray, interpolate);
    }
}
