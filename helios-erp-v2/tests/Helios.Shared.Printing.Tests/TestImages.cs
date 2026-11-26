using System.Buffers.Binary;
using System.IO.Compression;

namespace Helios.Shared.Printing.Tests;

/// <summary>
/// Erzeugt Bilder als Bytes, ohne Datei und ohne Bildbibliothek: ein PNG mit beliebigen
/// Bildpunkten und ein einfarbiges JPEG (Baseline, YCbCr).
/// </summary>
internal static class TestImages
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    // Tabellen aus Anhang K der JPEG-Norm (Helligkeit).
    private static readonly byte[] DcCounts = [0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0];
    private static readonly byte[] DcSymbols = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];
    private static readonly byte[] AcCounts = [0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 0x7D];
    private static readonly byte[] AcSymbols =
    [
        0x01, 0x02, 0x03, 0x00, 0x04, 0x11, 0x05, 0x12, 0x21, 0x31, 0x41, 0x06, 0x13, 0x51, 0x61, 0x07,
        0x22, 0x71, 0x14, 0x32, 0x81, 0x91, 0xA1, 0x08, 0x23, 0x42, 0xB1, 0xC1, 0x15, 0x52, 0xD1, 0xF0,
        0x24, 0x33, 0x62, 0x72, 0x82, 0x09, 0x0A, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x25, 0x26, 0x27, 0x28,
        0x29, 0x2A, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3A, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49,
        0x4A, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5A, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69,
        0x6A, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89,
        0x8A, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98, 0x99, 0x9A, 0xA2, 0xA3, 0xA4, 0xA5, 0xA6, 0xA7,
        0xA8, 0xA9, 0xAA, 0xB2, 0xB3, 0xB4, 0xB5, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xC2, 0xC3, 0xC4, 0xC5,
        0xC6, 0xC7, 0xC8, 0xC9, 0xCA, 0xD2, 0xD3, 0xD4, 0xD5, 0xD6, 0xD7, 0xD8, 0xD9, 0xDA, 0xE1, 0xE2,
        0xE3, 0xE4, 0xE5, 0xE6, 0xE7, 0xE8, 0xE9, 0xEA, 0xF1, 0xF2, 0xF3, 0xF4, 0xF5, 0xF6, 0xF7, 0xF8,
        0xF9, 0xFA,
    ];

    // Codes der DC-Tabelle je Kategorie 0 bis 11: (Bits, Länge).
    private static readonly (int Code, int Length)[] DcCodes =
    [
        (0b00, 2), (0b010, 3), (0b011, 3), (0b100, 3), (0b101, 3), (0b110, 3),
        (0b1110, 4), (0b11110, 5), (0b111110, 6), (0b1111110, 7), (0b11111110, 8), (0b111111110, 9),
    ];

    /// <summary>PNG (8 Bit, RGBA) aus einer Funktion, die je Bildpunkt die Farbe liefert.</summary>
    public static byte[] Png(int width, int height, Func<int, int, (byte R, byte G, byte B, byte A)> pixel)
    {
        var raw = new byte[height * (1 + (width * 4))];
        var offset = 0;
        for (var y = 0; y < height; y++)
        {
            raw[offset++] = 0; // Filter «None»
            for (var x = 0; x < width; x++)
            {
                var (r, g, b, a) = pixel(x, y);
                raw[offset++] = r;
                raw[offset++] = g;
                raw[offset++] = b;
                raw[offset++] = a;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)height);
        header[8] = 8;  // Bit je Kanal
        header[9] = 6;  // RGBA
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>Einfarbiges PNG.</summary>
    public static byte[] Png(int width, int height, byte r, byte g, byte b) =>
        Png(width, height, (_, _) => (r, g, b, (byte)255));

    /// <summary>
    /// Platzhalter für ein Logo: dunkelblaue Fläche mit hellem Balken und Punkt, Rand durchsichtig.
    /// </summary>
    public static byte[] PlaceholderLogoPng(int width = 360, int height = 120)
    {
        return Png(width, height, (x, y) =>
        {
            var radius = height / 5;
            if (IsOutsideRoundedCorner(x, y, width, height, radius))
            {
                return (0, 0, 0, 0);
            }

            var dotCenterX = height / 2;
            var dotCenterY = height / 2;
            var dotRadius = height / 4;
            var dx = x - dotCenterX;
            var dy = y - dotCenterY;
            if ((dx * dx) + (dy * dy) <= dotRadius * dotRadius)
            {
                return (0xF2, 0xA9, 0x00, 255);
            }

            var barTop = (height / 2) - (height / 12);
            var barBottom = (height / 2) + (height / 12);
            if (x > height && x < width - (height / 3) && y >= barTop && y <= barBottom)
            {
                return (0xFF, 0xFF, 0xFF, 255);
            }

            return (0x16, 0x3A, 0x5F, 255);
        });
    }

    /// <summary>Einfarbiges JPEG (Baseline, drei Kanäle YCbCr, Quantisierung 1).</summary>
    public static byte[] Jpeg(int width, int height, byte r, byte g, byte b)
    {
        using var jpeg = new MemoryStream();
        jpeg.Write([0xFF, 0xD8]);
        WriteSegment(jpeg, 0xE0, [(byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0]);

        var quantization = new byte[65];
        Array.Fill(quantization, (byte)1, 1, 64);
        WriteSegment(jpeg, 0xDB, quantization);

        WriteSegment(jpeg, 0xC0,
        [
            8,
            (byte)(height >> 8), (byte)height,
            (byte)(width >> 8), (byte)width,
            3,
            1, 0x11, 0,
            2, 0x11, 0,
            3, 0x11, 0,
        ]);
        WriteSegment(jpeg, 0xC4, [0x00, .. DcCounts, .. DcSymbols]);
        WriteSegment(jpeg, 0xC4, [0x10, .. AcCounts, .. AcSymbols]);
        WriteSegment(jpeg, 0xDA, [3, 1, 0x00, 2, 0x00, 3, 0x00, 0, 63, 0]);

        // Farbe nach YCbCr (JFIF); der Gleichanteil eines Blocks ist 8 × (Wert − 128).
        var luma = (0.299 * r) + (0.587 * g) + (0.114 * b);
        var cb = 128 - (0.168736 * r) - (0.331264 * g) + (0.5 * b);
        var cr = 128 + (0.5 * r) - (0.418688 * g) - (0.081312 * b);
        int[] dc = [Dc(luma), Dc(cb), Dc(cr)];

        var bits = new BitWriter(jpeg);
        var blocks = ((width + 7) / 8) * ((height + 7) / 8);
        for (var block = 0; block < blocks; block++)
        {
            foreach (var value in dc)
            {
                // Nur der erste Block trägt den Wert, danach ist die Differenz 0; kein Wechselanteil.
                WriteDc(bits, block == 0 ? value : 0);
                bits.Write(0b1010, 4);
            }
        }

        bits.Flush();
        jpeg.Write([0xFF, 0xD9]);
        return jpeg.ToArray();

        static int Dc(double value) => (int)Math.Round((Math.Clamp(value, 0, 255) - 128) * 8);
    }

    private static void WriteDc(BitWriter bits, int value)
    {
        var magnitude = Math.Abs(value);
        var category = 0;
        while (magnitude >> category != 0)
        {
            category++;
        }

        var (code, length) = DcCodes[category];
        bits.Write(code, length);
        if (category > 0)
        {
            bits.Write(value >= 0 ? value : value + (1 << category) - 1, category);
        }
    }

    private static bool IsOutsideRoundedCorner(int x, int y, int width, int height, int radius)
    {
        var cornerX = x < radius ? radius : x >= width - radius ? width - radius - 1 : x;
        var cornerY = y < radius ? radius : y >= height - radius ? height - radius - 1 : y;
        var dx = x - cornerX;
        var dy = y - cornerY;
        return (dx * dx) + (dy * dy) > radius * radius;
    }

    private static void WriteSegment(Stream stream, byte marker, byte[] data)
    {
        var length = data.Length + 2;
        stream.Write([0xFF, marker, (byte)(length >> 8), (byte)length]);
        stream.Write(data);
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(number, (uint)data.Length);
        stream.Write(number);

        var typed = new byte[4 + data.Length];
        for (var index = 0; index < 4; index++)
        {
            typed[index] = (byte)type[index];
        }

        data.CopyTo(typed, 4);
        stream.Write(typed);

        var crc = 0xFFFFFFFFu;
        foreach (var value in typed)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        BinaryPrimitives.WriteUInt32BigEndian(number, crc ^ 0xFFFFFFFFu);
        stream.Write(number);
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint index = 0; index < 256; index++)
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

    /// <summary>Schreibt Bits in den Datenstrom eines JPEG; nach <c>FF</c> folgt ein Füllbyte <c>00</c>.</summary>
    private sealed class BitWriter(Stream stream)
    {
        private int _buffer;
        private int _count;

        public void Write(int value, int length)
        {
            for (var bit = length - 1; bit >= 0; bit--)
            {
                _buffer = (_buffer << 1) | ((value >> bit) & 1);
                if (++_count == 8)
                {
                    Emit();
                }
            }
        }

        public void Flush()
        {
            while (_count != 0)
            {
                Write(1, 1);
            }
        }

        private void Emit()
        {
            stream.WriteByte((byte)_buffer);
            if (_buffer == 0xFF)
            {
                stream.WriteByte(0);
            }

            _buffer = 0;
            _count = 0;
        }
    }
}
