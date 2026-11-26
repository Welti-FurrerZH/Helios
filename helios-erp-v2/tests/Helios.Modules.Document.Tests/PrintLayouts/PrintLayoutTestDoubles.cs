using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Modules.Document.Tests.Templates;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Document.Tests.PrintLayouts;

/// <summary>Repository im Speicher. Gelöschte Layouts bleiben wie in der Datenbank erhalten.</summary>
internal sealed class InMemoryPrintLayoutRepository : IPrintLayoutRepository
{
    private static readonly DateTimeOffset DeletedAt = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private readonly List<PrintLayout> _items = [];

    /// <summary>Alle Layouts einschliesslich der gelöschten.</summary>
    public IReadOnlyList<PrintLayout> All => _items;

    public int Updates { get; private set; }

    /// <summary>Legt ein Layout unmittelbar ab, auf Wunsch mit Logo.</summary>
    public PrintLayout Seed(PrintLayoutSettings settings, byte[]? logo = null)
    {
        var layout = PrintLayout.Create(PrintLayoutId.New(), settings);
        if (logo is not null)
        {
            layout.ReplaceLogo(logo);
        }

        _items.Add(layout);
        return layout;
    }

    public Task<PrintLayout?> GetByIdAsync(PrintLayoutId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(layout => layout.Id == id && !layout.IsDeleted));

    public Task AddAsync(PrintLayout entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(PrintLayout entity) => Updates++;

    public void Remove(PrintLayout entity) => entity.MarkDeleted(DeletedAt, TemplateUser.Name);

    public Task<bool> ExistsAsync(PrintLayoutId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(layout => layout.Id == id && !layout.IsDeleted));

    public Task<IReadOnlyList<PrintLayout>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PrintLayout>>(_items.Where(layout => !layout.IsDeleted).ToList());

    public Task<PrintLayout?> FindDefaultAsync(Guid? departmentId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(layout => !layout.IsDeleted && layout.IsDefault && layout.DepartmentId == departmentId));
}

/// <summary>Merkt sich die Druckdokumente und liefert ein kleines Schein-PDF; auf Wunsch scheitert es wie der Druck.</summary>
internal sealed class CapturingPdfRenderer : IPdfRenderer
{
    public static readonly byte[] FakePdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%Vorschau\n%%EOF");

    public List<PrintDocument> Documents { get; } = [];

    /// <summary>Meldung, mit der der Druck scheitert; <c>null</c> = er gelingt.</summary>
    public string? Failure { get; set; }

    public Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default)
    {
        Documents.Add(document);
        if (Failure is not null)
        {
            throw new PrintDocumentException(Failure);
        }

        return Task.FromResult(new RenderedPdf(FakePdf, 1));
    }
}

/// <summary>Feste Uhr: 25.11.2026.</summary>
internal sealed class FixedClock : IDateTimeProvider
{
    public static readonly DateOnly Day = new(2026, 11, 25);

    public DateTimeOffset UtcNow { get; } = new(2026, 11, 25, 9, 30, 0, TimeSpan.Zero);

    public DateOnly Today => Day;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>Angaben eines Layouts für die Tests; jede Angabe lässt sich einzeln überschreiben.</summary>
internal static class PrintLayoutSamples
{
    public static PrintLayoutSettings Settings(
        string? name = "Standard",
        Guid? departmentId = null,
        bool isDefault = false,
        PrintLayoutLogoPosition logoPosition = PrintLayoutLogoPosition.Left,
        decimal logoWidthMm = 45,
        string? senderLine = "Beispiel AG · Beispielweg 1 · 8000 Zürich",
        string? headerText = "<p><strong>Beispiel AG</strong></p><p>Beispielweg 1</p><p>8000 Zürich</p>",
        string? footerText = "<p>Beispiel AG · Telefon 044 000 00 00 · www.example.ch</p>",
        decimal marginTopMm = 20,
        decimal marginRightMm = 20,
        decimal marginBottomMm = 20,
        decimal marginLeftMm = 25,
        PrintLayoutAddressWindow addressWindow = PrintLayoutAddressWindow.Left,
        string? fontName = "Arial",
        decimal fontSizePt = 10,
        bool showPageNumbers = true) =>
        new(
            departmentId,
            name,
            isDefault,
            logoPosition,
            logoWidthMm,
            senderLine,
            headerText,
            footerText,
            marginTopMm,
            marginRightMm,
            marginBottomMm,
            marginLeftMm,
            addressWindow,
            fontName,
            fontSizePt,
            showPageNumbers);
}

/// <summary>Bilddateien für die Tests, Byte für Byte gebaut.</summary>
internal static class TestImages
{
    private static readonly uint[] CrcTable = CreateCrcTable();

    /// <summary>Ein gültiges PNG (Farbart 6 = RGBA, 8 Bit), auf Wunsch mit geänderten Kopfwerten oder ohne Teile.</summary>
    public static byte[] Png(
        int width = 4,
        int height = 2,
        byte bitDepth = 8,
        byte colorType = 6,
        bool withData = true,
        bool withPalette = false,
        bool withEnd = true)
    {
        using var stream = new MemoryStream();
        stream.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)height);
        header[8] = bitDepth;
        header[9] = colorType;
        WriteChunk(stream, "IHDR", header);

        if (withPalette)
        {
            WriteChunk(stream, "PLTE", [0, 0, 0, 255, 255, 255]);
        }

        if (withData)
        {
            WriteChunk(stream, "IDAT", Compressed(new byte[(1 + (4 * Math.Max(1, width))) * Math.Max(1, Math.Min(height, 4))]));
        }

        if (withEnd)
        {
            WriteChunk(stream, "IEND", []);
        }

        return stream.ToArray();
    }

    /// <summary>Ein gültiges JPEG-Gerüst (JFIF, Bildkopf, Beginn der Bilddaten, Ende), auf Wunsch mit anderem Bildkopf.</summary>
    public static byte[] Jpeg(
        int width = 120,
        int height = 40,
        byte frameMarker = 0xC0,
        byte precision = 8,
        byte components = 3,
        bool withFrame = true,
        bool withEnd = true)
    {
        using var stream = new MemoryStream();
        stream.Write([0xFF, 0xD8]);

        // APP0 «JFIF»
        stream.Write([0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]);

        if (withFrame)
        {
            var length = 8 + (3 * components);
            var frame = new List<byte> { 0xFF, frameMarker, (byte)(length >> 8), (byte)length, precision, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, components };
            for (var component = 1; component <= components; component++)
            {
                frame.AddRange([(byte)component, 0x11, 0x00]);
            }

            stream.Write(frame.ToArray());
        }

        // SOS mit einem Kanal, danach ein paar Bytes Bilddaten.
        stream.Write([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]);
        stream.Write([0x12, 0x34, 0xFF, 0x00, 0x56]);

        if (withEnd)
        {
            stream.Write([0xFF, 0xD9]);
        }

        return stream.ToArray();
    }

    /// <summary>Ein PNG, dessen Prüfsumme im Kopf nicht stimmt.</summary>
    public static byte[] PngWithBrokenChecksum()
    {
        var png = Png();
        png[8 + 8 + 13] ^= 0xFF; // erstes Byte der Prüfsumme von IHDR
        return png;
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        stream.Write(length);

        var typed = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type).CopyTo(typed, 0);
        data.CopyTo(typed, 4);
        stream.Write(typed);

        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typed));
        stream.Write(crc);
    }

    private static byte[] Compressed(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        return output.ToArray();
    }

    private static uint Crc32(byte[] bytes)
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
}

/// <summary>
/// Prüft ein Druckdokument nach den Grenzen der Druckgrundlage (Regeln der Darstellung 1, 6 und 8 und
/// die Masse, die der Druck verlangt), ohne die PDF-Bibliothek: Was hier besteht, lehnt der Druck nicht ab.
/// </summary>
internal static class PrintDocumentAssertions
{
    public static void ShouldBePrintable(this PrintDocument document)
    {
        document.Title.Should().NotBeNullOrWhiteSpace();
        document.Language.Should().BeOneOf("de", "fr", "it", "en");

        var page = document.Page;
        page.WidthMm.Should().BeInRange(50, 2000);
        page.HeightMm.Should().BeInRange(50, 2000);
        foreach (var margin in new[] { page.MarginTopMm, page.MarginRightMm, page.MarginBottomMm, page.MarginLeftMm })
        {
            margin.Should().BeInRange(0, 2000);
        }

        (page.WidthMm - page.MarginLeftMm - page.MarginRightMm).Should().BeGreaterThanOrEqualTo(30);
        (page.HeightMm - page.MarginTopMm - page.MarginBottomMm).Should().BeGreaterThanOrEqualTo(30);
        page.FontSizePt.Should().BeInRange(4, 72);
        page.FontName.Should().NotBeNullOrWhiteSpace();

        if (document.Letterhead is { } letterhead)
        {
            if (letterhead.Logo is { } logo)
            {
                letterhead.LogoWidthMm.Should().BeInRange(1, 2000);
                logo.Content.Length.Should().BeInRange(1, 2 * 1024 * 1024);
                PrintLayoutLogoImage.LooksLikeImage(logo.Content).Should().BeTrue();
                logo.ContentType.Should().BeOneOf("image/png", "image/jpeg");
            }

            ShouldBeCleanRichText(letterhead.HeaderRichText);
            ShouldBeCleanRichText(letterhead.FooterRichText);
        }

        (document.Address?.Lines.Count ?? 0).Should().BeLessThanOrEqualTo(100);
        document.Info.Count.Should().BeLessThanOrEqualTo(100);
        document.Blocks.Count.Should().BeLessThanOrEqualTo(2000);

        var rows = 0;
        foreach (var block in document.Blocks)
        {
            switch (block)
            {
                case PrintRichText richText:
                    ShouldBeCleanRichText(richText.RichText);
                    break;
                case PrintTable table:
                    table.Columns.Count.Should().BeInRange(1, 60);
                    table.Columns.Should().OnlyContain(column => column.WidthMm >= 0 && column.WidthMm <= 2000);
                    table.Rows.Should().OnlyContain(row => row.Cells.Count <= table.Columns.Count || row.Style == PrintRowStyle.GroupHeader);
                    rows += table.Rows.Count;
                    break;
                case PrintSpacer spacer:
                    spacer.HeightMm.Should().BeInRange(0, page.HeightMm);
                    break;
                case PrintHeading or PrintSignature or PrintKeyValues or PrintPageBreak:
                    break;
                default:
                    throw new InvalidOperationException($"Unbekannter Baustein {block.GetType().Name}.");
            }
        }

        rows.Should().BeLessThanOrEqualTo(5000);
    }

    private static void ShouldBeCleanRichText(string richText)
    {
        Encoding.UTF8.GetByteCount(richText).Should().BeLessThanOrEqualTo(1024 * 1024);
        RichText.Sanitize(richText).Should().Be(richText, "formatierter Text kommt geprüft in den Druck");
    }
}
