using System.Buffers.Binary;
using System.IO.Compression;

namespace Helios.Shared.Printing.Barcodes;

/// <summary>Füllt die Bildpunkte einer Zeile (Index ab 0) mit <see cref="BarcodePng.Dark"/> oder <see cref="BarcodePng.Light"/>.</summary>
/// <param name="row">Nummer der Zeile ab 0.</param>
/// <param name="pixels">Die Bildpunkte der Zeile.</param>
internal delegate void PngRowWriter(int row, Span<byte> pixels);

/// <summary>
/// Schreibt ein PNG in Graustufen (8 Bit, ohne Filter) ohne Bildbibliothek: Signatur, <c>IHDR</c>, ein <c>IDAT</c> mit
/// zlib, <c>IEND</c>, je mit CRC-32. Die PDF-Bibliothek liest es wie jedes andere PNG.
/// </summary>
internal static class BarcodePng
{
    /// <summary>Wert eines dunklen Bildpunkts.</summary>
    public const byte Dark = 0;

    /// <summary>Wert eines hellen Bildpunkts.</summary>
    public const byte Light = 255;

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Das PNG aus Zeilen von Bildpunkten.</summary>
    /// <param name="width">Breite in Bildpunkten.</param>
    /// <param name="height">Höhe in Bildpunkten.</param>
    /// <param name="writeRow">Füllt die Bildpunkte je Zeile.</param>
    public static byte[] Encode(int width, int height, PngRowWriter writeRow)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var line = new byte[width + 1];
            for (var row = 0; row < height; row++)
            {
                line[0] = 0; // Filter «None»
                writeRow(row, line.AsSpan(1));
                zlib.Write(line);
            }
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)height);
        header[8] = 8; // Bit je Bildpunkt
        header[9] = 0; // Graustufen
        WriteChunk(png, "IHDR"u8, header);
        WriteChunk(png, "IDAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        WriteChunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(number, (uint)data.Length);
        stream.Write(number);
        stream.Write(type);
        stream.Write(data);

        var crc = Update(0xFFFFFFFFu, type);
        crc = Update(crc, data);
        BinaryPrimitives.WriteUInt32BigEndian(number, crc ^ 0xFFFFFFFFu);
        stream.Write(number);
    }

    private static uint Update(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc;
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
}
