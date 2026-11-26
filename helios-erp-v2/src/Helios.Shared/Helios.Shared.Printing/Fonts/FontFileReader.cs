using System.Buffers.Binary;
using System.Text;

namespace Helios.Shared.Printing.Fonts;

/// <summary>Was das Verzeichnis der Schriften über eine Schriftdatei weiss.</summary>
/// <param name="Family">Name der Schriftfamilie, z. B. <c>Arial</c>.</param>
/// <param name="Bold">Fetter Schnitt.</param>
/// <param name="Italic">Kursiver Schnitt.</param>
/// <param name="Path">Voller Pfad der Datei.</param>
internal sealed record FontFace(string Family, bool Bold, bool Italic, string Path);

/// <summary>
/// Liest aus einer TrueType-Datei (<c>.ttf</c>, auch <c>.otf</c> mit TrueType-Umrissen) den Namen
/// der Familie und den Schnitt. Gelesen werden nur das Inhaltsverzeichnis und die Tabellen
/// <c>name</c>, <c>OS/2</c> und <c>head</c>, nicht die ganze Datei.
/// </summary>
/// <remarks>
/// Schriftsammlungen (<c>.ttc</c>) und Schriften mit PostScript-Umrissen (<c>OTTO</c>) bleiben
/// aussen vor: Die PDF-Bibliothek bettet sie nicht ein.
/// </remarks>
internal static class FontFileReader
{
    private const uint TrueTypeVersion = 0x00010000;
    private const uint AppleTrueType = 0x74727565; // 'true'
    private const int MaxTables = 512;
    private const int MaxNameTableBytes = 4 * 1024 * 1024;

    private const uint TagName = 0x6E616D65; // 'name'
    private const uint TagOs2 = 0x4F532F32;  // 'OS/2'
    private const uint TagHead = 0x68656164; // 'head'

    /// <summary>Liest die Angaben einer Datei; <c>null</c>, wenn sie keine brauchbare Schrift ist.</summary>
    public static FontFace? TryRead(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096);
            return TryRead(stream, path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private static FontFace? TryRead(Stream stream, string path)
    {
        Span<byte> header = stackalloc byte[12];
        if (!TryFill(stream, 0, header))
        {
            return null;
        }

        var version = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (version != TrueTypeVersion && version != AppleTrueType)
        {
            return null;
        }

        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(header[4..]);
        if (tableCount is 0 or > MaxTables)
        {
            return null;
        }

        var directory = new byte[tableCount * 16];
        if (!TryFill(stream, 12, directory))
        {
            return null;
        }

        (uint Offset, uint Length) name = default, os2 = default, head = default;
        for (var index = 0; index < tableCount; index++)
        {
            var record = directory.AsSpan(index * 16, 16);
            var entry = (BinaryPrimitives.ReadUInt32BigEndian(record[8..]), BinaryPrimitives.ReadUInt32BigEndian(record[12..]));
            switch (BinaryPrimitives.ReadUInt32BigEndian(record))
            {
                case TagName:
                    name = entry;
                    break;
                case TagOs2:
                    os2 = entry;
                    break;
                case TagHead:
                    head = entry;
                    break;
            }
        }

        if (name.Length < 6 || name.Length > MaxNameTableBytes)
        {
            return null;
        }

        var nameTable = new byte[name.Length];
        if (!TryFill(stream, name.Offset, nameTable))
        {
            return null;
        }

        var family = ReadName(nameTable, 1);
        if (string.IsNullOrWhiteSpace(family))
        {
            return null;
        }

        var bold = false;
        var italic = false;
        var styleKnown = false;

        Span<byte> buffer = stackalloc byte[64];
        if (os2.Length >= 64 && TryFill(stream, os2.Offset, buffer))
        {
            var selection = BinaryPrimitives.ReadUInt16BigEndian(buffer[62..]);
            italic = (selection & 0x01) != 0;
            bold = (selection & 0x20) != 0;
            styleKnown = true;
        }

        if (head.Length >= 46 && TryFill(stream, head.Offset, buffer[..46]))
        {
            var macStyle = BinaryPrimitives.ReadUInt16BigEndian(buffer[44..]);
            bold |= (macStyle & 0x01) != 0;
            italic |= (macStyle & 0x02) != 0;
            styleKnown = true;
        }

        if (!styleKnown)
        {
            var style = ReadName(nameTable, 2) ?? string.Empty;
            bold = style.Contains("Bold", StringComparison.OrdinalIgnoreCase);
            italic = style.Contains("Italic", StringComparison.OrdinalIgnoreCase)
                || style.Contains("Oblique", StringComparison.OrdinalIgnoreCase);
        }

        return new FontFace(family.Trim(), bold, italic, path);
    }

    /// <summary>
    /// Sucht einen Eintrag der Tabelle <c>name</c>. Vorrang: Windows/Englisch, dann Windows in
    /// einer anderen Sprache, dann Unicode, zuletzt Macintosh.
    /// </summary>
    private static string? ReadName(ReadOnlySpan<byte> table, int nameId)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(table[2..]);
        int stringOffset = BinaryPrimitives.ReadUInt16BigEndian(table[4..]);
        string? best = null;
        var bestRank = 0;
        for (var index = 0; index < count; index++)
        {
            var recordStart = 6 + (index * 12);
            if (recordStart + 12 > table.Length)
            {
                break;
            }

            var record = table.Slice(recordStart, 12);
            if (BinaryPrimitives.ReadUInt16BigEndian(record[6..]) != nameId)
            {
                continue;
            }

            int platform = BinaryPrimitives.ReadUInt16BigEndian(record);
            int encoding = BinaryPrimitives.ReadUInt16BigEndian(record[2..]);
            int language = BinaryPrimitives.ReadUInt16BigEndian(record[4..]);
            int length = BinaryPrimitives.ReadUInt16BigEndian(record[8..]);
            var start = stringOffset + BinaryPrimitives.ReadUInt16BigEndian(record[10..]);
            if (length == 0 || start + length > table.Length)
            {
                continue;
            }

            var rank = platform switch
            {
                3 when encoding is 1 or 10 => language == 0x0409 ? 4 : 3,
                0 => 2,
                1 when encoding == 0 => 1,
                _ => 0,
            };
            if (rank <= bestRank)
            {
                continue;
            }

            var bytes = table.Slice(start, length);
            var text = platform == 1 ? Encoding.Latin1.GetString(bytes) : Encoding.BigEndianUnicode.GetString(bytes);
            text = text.Replace("\0", string.Empty, StringComparison.Ordinal);
            if (text.Length == 0)
            {
                continue;
            }

            best = text;
            bestRank = rank;
        }

        return best;
    }

    private static bool TryFill(Stream stream, long offset, Span<byte> target)
    {
        if (offset < 0 || offset + target.Length > stream.Length)
        {
            return false;
        }

        stream.Position = offset;
        var read = 0;
        while (read < target.Length)
        {
            var chunk = stream.Read(target[read..]);
            if (chunk <= 0)
            {
                return false;
            }

            read += chunk;
        }

        return true;
    }
}
