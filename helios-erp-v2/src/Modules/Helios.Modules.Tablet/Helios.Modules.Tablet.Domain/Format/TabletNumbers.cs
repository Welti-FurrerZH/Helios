using System.Globalization;

namespace Helios.Modules.Tablet.Domain.Format;

/// <summary>
/// Zahlen und Zeiten der Rückdatei (XF-10, XF-12). XOR schreibt sie mit der Sprache seines Servers
/// (<c>Conversions.ToString</c>): Dezimalpunkt oder Dezimalkomma; Zeiten als <c>TimeSpan.ToString()</c>,
/// also <c>hh:mm:ss</c> und ab Mitternacht <c>d.hh:mm:ss</c>.
/// </summary>
public static class TabletNumbers
{
    /// <summary>Beginn des Paars «nicht gestempelt» (XF-12).</summary>
    public static readonly TimeOnly NoStampFrom = new(23, 55);

    /// <summary>Ende des Paars «nicht gestempelt» (XF-12).</summary>
    public static readonly TimeOnly NoStampTo = new(0, 0);

    /// <summary>Ersatz für eine Zeit ab Mitternacht (<c>1.00:00:00</c>): das Ende des Tages.</summary>
    public static readonly TimeOnly EndOfDay = new(23, 59, 59);

    /// <summary>
    /// Liest eine Dezimalzahl mit Punkt oder Komma («1.5», «1,5», «-0.25»). Tausendertrennung und
    /// beide Zeichen zugleich gelten als unlesbar; ein leerer Text auch.
    /// </summary>
    public static bool TryParseDecimal(string? text, out decimal value)
    {
        value = 0m;
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return false;
        }

        var hasPoint = trimmed.Contains('.');
        var hasComma = trimmed.Contains(',');
        if (hasPoint && hasComma)
        {
            return false;
        }

        var normalized = hasComma ? trimmed.Replace(',', '.') : trimmed;
        if (normalized.Count(ch => ch == '.') > 1)
        {
            return false;
        }

        return decimal.TryParse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// Liest eine Zeit <c>hh:mm:ss</c> oder <c>hh:mm</c>. Leer ergibt <c>true</c> mit <c>null</c>. Eine
    /// Zeit ab Mitternacht (<c>1.00:00:00</c>) ergibt 23:59:59; der Aufrufer warnt
    /// (<see cref="TryParseTime(string?, out TimeOnly?, out bool)"/>).
    /// </summary>
    public static bool TryParseTime(string? text, out TimeOnly? time) => TryParseTime(text, out time, out _);

    /// <summary>Wie <see cref="TryParseTime(string?, out TimeOnly?)"/>; <paramref name="capped"/> meldet den Ersatz durch 23:59:59.</summary>
    public static bool TryParseTime(string? text, out TimeOnly? time, out bool capped)
    {
        time = null;
        capped = false;
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return true;
        }

        if (!TimeSpan.TryParseExact(trimmed, ["hh\\:mm\\:ss", "hh\\:mm", "d\\.hh\\:mm\\:ss", "h\\:mm\\:ss", "h\\:mm"], CultureInfo.InvariantCulture, out var span)
            || span < TimeSpan.Zero)
        {
            return false;
        }

        if (span >= TimeSpan.FromDays(1))
        {
            time = EndOfDay;
            capped = true;
            return true;
        }

        time = TimeOnly.FromTimeSpan(span);
        return true;
    }

    /// <summary><c>true</c> für das Paar 23:55 / 00:00: XOR meldet so «nicht gestempelt» (XF-12).</summary>
    public static bool IsNoStampPair(TimeOnly? from, TimeOnly? to) => from == NoStampFrom && to == NoStampTo;

    /// <summary>Rundet kaufmännisch auf zwei Stellen (XR-22).</summary>
    public static decimal RoundHours(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

/// <summary>Dateityp eines Anhangs aus den ersten Bytes (XF-18).</summary>
public static class AttachmentSniffer
{
    /// <summary>Endung für unbekannte Inhalte.</summary>
    public const string UnknownExtension = ".bin";

    /// <summary>Medientyp für unbekannte Inhalte.</summary>
    public const string UnknownMediaType = "application/octet-stream";

    /// <summary>Erkennt PDF, JPEG, PNG und MP4; sonst <c>.bin</c>.</summary>
    public static (string Extension, string MediaType) Detect(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith("%PDF-"u8))
        {
            return (".pdf", "application/pdf");
        }

        if (content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF)
        {
            return (".jpg", "image/jpeg");
        }

        if (content.StartsWith(PngSignature))
        {
            return (".png", "image/png");
        }

        if (content.Length >= 12 && content.Slice(4, 4).SequenceEqual("ftyp"u8))
        {
            return (".mp4", "video/mp4");
        }

        return (UnknownExtension, UnknownMediaType);
    }

    /// <summary><c>true</c>, wenn der Inhalt einen bekannten Typ hat.</summary>
    public static bool IsKnown(ReadOnlySpan<byte> content) => Detect(content).Extension != UnknownExtension;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
}
