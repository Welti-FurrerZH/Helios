using System.Globalization;
using System.Text;

namespace Helios.Modules.Tablet.Domain.Format;

/// <summary>
/// Schreibweise der Werte und Maskierung in den Hindateien (XR-08). Nachgebildet ist der Schreiber
/// des Originals (<c>XmlSerializer</c> und <c>DataTable.WriteXml</c> über <c>XmlTextWriter</c> von
/// .NET Framework): In Attributen werden <c>&amp; &lt; &gt; "</c> als Entität und Zeilenumbrüche als
/// <c>&amp;#xD;</c> bzw. <c>&amp;#xA;</c> geschrieben (sonst machte der Leser Leerzeichen daraus);
/// im Elementtext nur <c>&amp; &lt; &gt;</c>.
/// </summary>
public static class TabletText
{
    /// <summary>Zeilenende der Dateien (CR LF).</summary>
    public const string NewLine = "\r\n";

    /// <summary>
    /// Entfernt Zeichen, die XML 1.0 nicht erlaubt (Steuerzeichen ausser Tab, LF, CR; einzelne
    /// Ersatzzeichen; U+FFFE, U+FFFF). Das Original brach daran den ganzen Lauf ab (XF-05).
    /// </summary>
    /// <param name="value">Der Text oder <c>null</c>.</param>
    /// <returns>Der bereinigte Text; <c>null</c> bleibt <c>null</c>.</returns>
    public static string? RemoveInvalidXmlChars(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        StringBuilder? builder = null;
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            var valid = IsValidXmlChar(ch);
            var pair = false;
            if (char.IsHighSurrogate(ch))
            {
                pair = i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]);
                valid = pair;
            }
            else if (char.IsLowSurrogate(ch))
            {
                valid = false;
            }

            if (valid)
            {
                if (builder is not null)
                {
                    builder.Append(ch);
                    if (pair)
                    {
                        builder.Append(value[i + 1]);
                    }
                }

                if (pair)
                {
                    i++;
                }

                continue;
            }

            builder ??= new StringBuilder(value, 0, i, value.Length);
        }

        return builder?.ToString() ?? value;
    }

    /// <summary>Kürzt auf höchstens <paramref name="maxLength"/> Zeichen, ohne ein Ersatzzeichenpaar zu trennen.</summary>
    public static string Truncate(string value, int? maxLength)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (maxLength is not { } max || value.Length <= max)
        {
            return value;
        }

        var length = max;
        if (length > 0 && char.IsHighSurrogate(value[length - 1]))
        {
            length--;
        }

        return value[..length];
    }

    /// <summary>Schreibt einen Attributwert maskiert (ohne Anführungszeichen).</summary>
    public static void AppendAttributeValue(StringBuilder builder, string value)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(value);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '&':
                    builder.Append("&amp;");
                    break;
                case '<':
                    builder.Append("&lt;");
                    break;
                case '>':
                    builder.Append("&gt;");
                    break;
                case '"':
                    builder.Append("&quot;");
                    break;
                case '\r':
                    builder.Append("&#xD;");
                    break;
                case '\n':
                    builder.Append("&#xA;");
                    break;
                default:
                    builder.Append(ch);
                    break;
            }
        }
    }

    /// <summary>Schreibt einen Elementtext maskiert.</summary>
    public static void AppendElementText(StringBuilder builder, string value)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(value);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '&':
                    builder.Append("&amp;");
                    break;
                case '<':
                    builder.Append("&lt;");
                    break;
                case '>':
                    builder.Append("&gt;");
                    break;
                default:
                    builder.Append(ch);
                    break;
            }
        }
    }

    /// <summary>Zahl mit Dezimalpunkt ohne nachgestellte Nullen («1», «1.5», «12.25»).</summary>
    public static string Decimal(decimal value) =>
        value == 0m ? "0" : value.ToString("0.############", CultureInfo.InvariantCulture);

    /// <summary>Ganze Zahl ohne Tausendertrennung.</summary>
    public static string Integer(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Datum <c>yyyy-MM-dd</c> (Attribut mit <c>DataType="date"</c>; Erhebung «iso-datum», 10 Zeichen).</summary>
    public static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Uhrzeit <c>HH:mm</c> (Erhebung «zeit», 5 Zeichen); leer ohne Zeit.</summary>
    public static string Time(TimeOnly? value) =>
        value is { } time ? time.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty;

    private static bool IsValidXmlChar(char ch) =>
        ch == '\t' || ch == '\n' || ch == '\r' || (ch >= '\x0020' && ch <= '\xD7FF') || (ch >= '\xE000' && ch <= '\xFFFD');
}
