using System.Buffers.Binary;
using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Document.Domain.PrintLayouts;

/// <summary>Art und Grösse eines geprüften Logos.</summary>
/// <param name="ContentType"><c>image/png</c> oder <c>image/jpeg</c>, erkannt an den ersten Bytes.</param>
/// <param name="PixelWidth">Breite in Bildpunkten.</param>
/// <param name="PixelHeight">Höhe in Bildpunkten.</param>
public sealed record PrintLayoutLogoInfo(string ContentType, int PixelWidth, int PixelHeight);

/// <summary>
/// Prüft ein Logo, bevor es gespeichert wird: nur PNG und JPEG, erkannt an den ersten Bytes (nie am
/// Dateinamen oder an einer Angabe des Browsers), höchstens <see cref="MaxBytes"/> Bytes, Grösse in
/// Bildpunkten begrenzt. Die Grösse wird ohne Bildbibliothek aus dem Dateikopf gelesen.
/// </summary>
/// <remarks>
/// <para>
/// PNG: Signatur, danach alle Abschnitte bis <c>IEND</c> mit Länge und Prüfsumme (CRC-32); der erste
/// ist <c>IHDR</c> mit Breite, Höhe und zulässiger Kombination aus Farbtiefe und Farbart; Bilddaten
/// (<c>IDAT</c>) müssen vorhanden sein. Eine abgeschnittene oder veränderte Datei fällt so auf.
/// </para>
/// <para>
/// JPEG: Die Abschnitte des Kopfs werden bis zum Beginn der Bilddaten (<c>SOS</c>) gelesen; vorher
/// muss ein Bildkopf (<c>SOF0</c>, <c>SOF1</c> oder <c>SOF2</c>, 8 Bit, 1, 3 oder 4 Farbkanäle)
/// stehen, und die Datei muss eine Endmarke (<c>EOI</c>) tragen. Andere JPEG-Verfahren
/// (arithmetisch, verlustfrei, 12 Bit) kann ein PDF nicht sicher darstellen; sie werden abgelehnt.
/// </para>
/// <para>
/// Die Bilddaten selbst entpackt erst der Druck (<c>IPdfRenderer</c>); er prüft das Bild noch einmal
/// und meldet eine beschädigte Datei mit deutscher Meldung.
/// </para>
/// </remarks>
public static class PrintLayoutLogoImage
{
    /// <summary>Höchste Grösse der Datei: 1 MB.</summary>
    public const int MaxBytes = 1024 * 1024;

    /// <summary>Höchste Breite und Höhe in Bildpunkten. Für 45 mm Breite genügen bei 300 dpi rund 530.</summary>
    public const int MaxPixelSide = 5000;

    /// <summary>Höchste Anzahl Bildpunkte; schützt vor kleinen Dateien, die entpackt riesig sind.</summary>
    public const long MaxPixels = 16_000_000;

    public const string PngContentType = "image/png";
    public const string JpegContentType = "image/jpeg";

    public const string EmptyRule = "document.print_layout.logo_empty";
    public const string TooLargeRule = "document.print_layout.logo_too_large";
    public const string FormatInvalidRule = "document.print_layout.logo_format_invalid";
    public const string DamagedRule = "document.print_layout.logo_damaged";
    public const string UnsupportedRule = "document.print_layout.logo_unsupported";
    public const string DimensionsInvalidRule = "document.print_layout.logo_dimensions_invalid";

    private static readonly uint[] CrcTable = CreateCrcTable();

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Endmarke EOI eines JPEG.</summary>
    private static ReadOnlySpan<byte> JpegEndMarker => [0xFF, 0xD9];

    /// <summary>Wahr, wenn die Bytes mit der Signatur von PNG oder JPEG beginnen (ohne weitere Prüfung).</summary>
    public static bool LooksLikeImage(ReadOnlySpan<byte> content) => IsPng(content) || IsJpeg(content);

    /// <summary>Prüft das Logo und liest Art und Grösse.</summary>
    /// <param name="content">Die Bytes der Datei.</param>
    /// <exception cref="BusinessRuleViolationException">Das Logo ist leer, zu gross, kein PNG oder JPEG, beschädigt oder zu gross in Bildpunkten.</exception>
    public static PrintLayoutLogoInfo Inspect(ReadOnlySpan<byte> content)
    {
        if (content.IsEmpty)
        {
            throw new BusinessRuleViolationException(EmptyRule, "Die Datei des Logos ist leer.");
        }

        if (content.Length > MaxBytes)
        {
            throw new BusinessRuleViolationException(
                TooLargeRule,
                "Das Logo ist grösser als 1 MB. Bitte ein kleineres Bild wählen; für den Briefkopf genügen rund 1000 Bildpunkte Breite.");
        }

        PrintLayoutLogoInfo info;
        if (IsPng(content))
        {
            info = ReadPng(content);
        }
        else if (IsJpeg(content))
        {
            info = ReadJpeg(content);
        }
        else
        {
            throw new BusinessRuleViolationException(FormatInvalidRule, "Das Logo muss ein Bild im Format PNG oder JPEG sein.");
        }

        CheckDimensions(info.PixelWidth, info.PixelHeight);
        return info;
    }

    private static bool IsPng(ReadOnlySpan<byte> content) => content.StartsWith(PngSignature);

    private static bool IsJpeg(ReadOnlySpan<byte> content) =>
        content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF;

    // ---------------------------------------------------------------------------
    // PNG
    // ---------------------------------------------------------------------------

    private static PrintLayoutLogoInfo ReadPng(ReadOnlySpan<byte> content)
    {
        var position = PngSignature.Length;
        var first = true;
        var width = 0L;
        var height = 0L;
        var colorType = -1;
        var sawPalette = false;
        var sawData = false;

        while (true)
        {
            // Je Abschnitt: Länge (4), Art (4), Inhalt (Länge), Prüfsumme (4).
            if (content.Length - position < 12)
            {
                throw Damaged();
            }

            long length = BinaryPrimitives.ReadUInt32BigEndian(content[position..]);
            if (length > content.Length - position - 12)
            {
                throw Damaged();
            }

            var size = (int)length;
            var type = content.Slice(position + 4, 4);
            foreach (var letter in type)
            {
                if (letter is not ((>= (byte)'A' and <= (byte)'Z') or (>= (byte)'a' and <= (byte)'z')))
                {
                    throw Damaged();
                }
            }

            var stored = BinaryPrimitives.ReadUInt32BigEndian(content[(position + 8 + size)..]);
            if (stored != Crc32(content.Slice(position + 4, 4 + size)))
            {
                throw Damaged();
            }

            var data = content.Slice(position + 8, size);
            if (first)
            {
                if (!type.SequenceEqual("IHDR"u8) || size != 13)
                {
                    throw Damaged();
                }

                width = BinaryPrimitives.ReadUInt32BigEndian(data);
                height = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
                colorType = data[9];
                if (!IsValidPngHeader(data[8], data[9], data[10], data[11], data[12]))
                {
                    throw Damaged();
                }

                first = false;
            }
            else if (type.SequenceEqual("IHDR"u8))
            {
                throw Damaged();
            }
            else if (type.SequenceEqual("PLTE"u8))
            {
                sawPalette = true;
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                // Ein Bild mit Farbpalette braucht die Palette vor den Bilddaten.
                if (colorType == 3 && !sawPalette)
                {
                    throw Damaged();
                }

                sawData = true;
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                break;
            }

            position += 12 + size;
        }

        if (!sawData)
        {
            throw Damaged();
        }

        if (width is < 1 or > int.MaxValue || height is < 1 or > int.MaxValue)
        {
            throw Damaged();
        }

        return new PrintLayoutLogoInfo(PngContentType, (int)width, (int)height);
    }

    /// <summary>Zulässige Kombination aus Farbtiefe und Farbart, Kompression 0, Filter 0, Zeilensprung 0 oder 1.</summary>
    private static bool IsValidPngHeader(byte bitDepth, byte colorType, byte compression, byte filter, byte interlace)
    {
        var depthAllowed = colorType switch
        {
            0 => bitDepth is 1 or 2 or 4 or 8 or 16,
            2 or 4 or 6 => bitDepth is 8 or 16,
            3 => bitDepth is 1 or 2 or 4 or 8,
            _ => false,
        };
        return depthAllowed && compression == 0 && filter == 0 && interlace is 0 or 1;
    }

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in bytes)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (var index = 0u; index < 256; index++)
        {
            var value = index;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            }

            table[index] = value;
        }

        return table;
    }

    // ---------------------------------------------------------------------------
    // JPEG
    // ---------------------------------------------------------------------------

    private static PrintLayoutLogoInfo ReadJpeg(ReadOnlySpan<byte> content)
    {
        var position = 2;
        var width = 0;
        var height = 0;
        var sawFrame = false;

        while (true)
        {
            if (position >= content.Length || content[position] != 0xFF)
            {
                throw Damaged();
            }

            // Füllbytes 0xFF vor einer Marke sind erlaubt.
            while (position < content.Length && content[position] == 0xFF)
            {
                position++;
            }

            if (position >= content.Length)
            {
                throw Damaged();
            }

            var marker = content[position];
            position++;

            if (marker is 0x00 or 0xD8 or 0xD9)
            {
                // Keine Marke, ein zweiter Anfang oder das Ende vor den Bilddaten.
                throw Damaged();
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
            {
                // Marken ohne Länge.
                continue;
            }

            if (content.Length - position < 2)
            {
                throw Damaged();
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(content[position..]);
            if (length < 2 || length > content.Length - position)
            {
                throw Damaged();
            }

            var segment = content.Slice(position + 2, length - 2);
            if (IsFrameMarker(marker) && !sawFrame)
            {
                if (marker is not (0xC0 or 0xC1 or 0xC2))
                {
                    throw Unsupported();
                }

                if (segment.Length < 6)
                {
                    throw Damaged();
                }

                var precision = segment[0];
                height = BinaryPrimitives.ReadUInt16BigEndian(segment[1..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(segment[3..]);
                var components = segment[5];
                if (precision != 8 || components is not (1 or 3 or 4))
                {
                    throw Unsupported();
                }

                if (segment.Length != 6 + (3 * components) || width == 0 || height == 0)
                {
                    throw Damaged();
                }

                sawFrame = true;
            }

            position += length;

            if (marker == 0xDA)
            {
                // Beginn der Bilddaten: Davor muss der Bildkopf stehen, danach irgendwo das Ende.
                if (!sawFrame || content[position..].LastIndexOf(JpegEndMarker) < 0)
                {
                    throw Damaged();
                }

                break;
            }
        }

        return new PrintLayoutLogoInfo(JpegContentType, width, height);
    }

    /// <summary>Bildköpfe SOF0 bis SOF15 ohne die Marken DHT (C4), JPG (C8) und DAC (CC).</summary>
    private static bool IsFrameMarker(byte marker) => marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC);

    // ---------------------------------------------------------------------------
    // Gemeinsam
    // ---------------------------------------------------------------------------

    private static void CheckDimensions(int width, int height)
    {
        if (width > MaxPixelSide || height > MaxPixelSide || (long)width * height > MaxPixels)
        {
            throw new BusinessRuleViolationException(
                DimensionsInvalidRule,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Das Logo ist {width} × {height} Bildpunkte gross; erlaubt sind höchstens {MaxPixelSide} Bildpunkte je Seite und 16 Millionen insgesamt."));
        }
    }

    private static BusinessRuleViolationException Damaged() =>
        new(DamagedRule, "Die Datei des Logos ist beschädigt oder unvollständig. Bitte das Bild neu speichern und erneut hochladen.");

    private static BusinessRuleViolationException Unsupported() =>
        new(
            UnsupportedRule,
            "Das Logo ist ein JPEG in einer Art, die der Druck nicht sicher darstellen kann. Bitte als PNG oder als gewöhnliches JPEG speichern.");
}
