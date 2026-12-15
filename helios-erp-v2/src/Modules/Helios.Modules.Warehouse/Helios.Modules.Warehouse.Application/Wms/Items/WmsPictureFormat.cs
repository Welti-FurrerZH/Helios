namespace Helios.Modules.Warehouse.Application.Wms.Items;

/// <summary>
/// Erkennt das Bildformat an den ersten Bytes (WR-16). Massgebend ist der Inhalt, nicht der mitgesandte Medientyp:
/// Ein Bild mit falsch angegebenem Typ wird mit dem erkannten gespeichert, ein Nicht-Bild abgelehnt. So liefert der
/// Abruf nie einen fremden Inhalt unter einem Bild-Typ aus.
/// </summary>
public static class WmsPictureFormat
{
    /// <summary>JPEG.</summary>
    public const string Jpeg = "image/jpeg";

    /// <summary>PNG.</summary>
    public const string Png = "image/png";

    /// <summary>GIF.</summary>
    public const string Gif = "image/gif";

    /// <summary>BMP.</summary>
    public const string Bmp = "image/bmp";

    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly byte[] Gif87Signature = "GIF87a"u8.ToArray();

    private static readonly byte[] Gif89Signature = "GIF89a"u8.ToArray();

    private static readonly byte[] BmpSignature = "BM"u8.ToArray();

    /// <summary>Der erkannte Medientyp; <c>null</c>, wenn der Inhalt kein JPEG, PNG, GIF oder BMP ist.</summary>
    public static string? Detect(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(JpegSignature))
        {
            return Jpeg;
        }

        if (content.StartsWith(PngSignature))
        {
            return Png;
        }

        if (content.StartsWith(Gif87Signature) || content.StartsWith(Gif89Signature))
        {
            return Gif;
        }

        // BMP: «BM» und ein Kopf von mindestens 26 Byte (Dateikopf 14 + kleinster Infokopf 12).
        return content.Length >= 26 && content.StartsWith(BmpSignature) ? Bmp : null;
    }
}
