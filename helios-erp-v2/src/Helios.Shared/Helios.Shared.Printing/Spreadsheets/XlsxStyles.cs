using System.Xml;

namespace Helios.Shared.Printing.Spreadsheets;

/// <summary>
/// Die Formate der Mappe (<c>xl/styles.xml</c>) und ihre Nummern. Zahlenformate nach SpreadsheetML: Excel zeigt
/// «#,##0.00» mit dem Tausender- und Dezimalzeichen des Systems, im Schweizer Excel also «1'234.50».
/// </summary>
internal static class XlsxStyles
{
    /// <summary>Ohne Format (Text, Zahl in einer Textspalte).</summary>
    public const int General = 0;

    /// <summary>Erste Zeile über der Tabelle: fett und etwas grösser.</summary>
    public const int Title = 1;

    /// <summary>Spaltenkopf: fett mit Linie darunter.</summary>
    public const int Header = 2;

    /// <summary>Spaltenkopf einer Zahlenspalte: fett, Linie, rechtsbündig wie die Zahlen.</summary>
    public const int HeaderRight = 3;

    /// <summary>Ganze Zahl «0».</summary>
    public const int Integer = 4;

    /// <summary>Zahl «#,##0.00».</summary>
    public const int Decimal = 5;

    /// <summary>Prozent «0.00 %».</summary>
    public const int Percent = 6;

    /// <summary>Datum «dd.mm.yyyy».</summary>
    public const int Date = 7;

    /// <summary>Datum und Zeit «dd.mm.yyyy hh:mm».</summary>
    public const int DateTime = 8;

    /// <summary>Eigene Zahlenformate: Nummer und Code.</summary>
    internal static readonly (int Id, string Code)[] NumberFormats =
    [
        (164, "0.00 %"),
        (165, @"dd\.mm\.yyyy"),
        (166, @"dd\.mm\.yyyy\ hh:mm"),
    ];

    /// <summary>Die Formate der Zellen in der Reihenfolge ihrer Nummern: Zahlenformat, Schrift, Rahmen, rechtsbündig.</summary>
    private static readonly (int NumberFormat, int Font, int Border, bool Right)[] CellFormats =
    [
        (0, 0, 0, false),   // General
        (0, 2, 0, false),   // Title
        (0, 1, 1, false),   // Header
        (0, 1, 1, true),    // HeaderRight
        (1, 0, 0, false),   // Integer «0»
        (4, 0, 0, false),   // Decimal «#,##0.00»
        (164, 0, 0, false), // Percent
        (165, 0, 0, false), // Date
        (166, 0, 0, false), // DateTime
    ];

    /// <summary>Schreibt <c>xl/styles.xml</c>.</summary>
    public static void Write(XmlWriter writer)
    {
        const string ns = XlsxWriter.MainNamespace;
        writer.WriteStartElement("styleSheet", ns);

        writer.WriteStartElement("numFmts", ns);
        writer.WriteAttributeString("count", Count(NumberFormats.Length));
        foreach (var (id, code) in NumberFormats)
        {
            writer.WriteStartElement("numFmt", ns);
            writer.WriteAttributeString("numFmtId", Count(id));
            writer.WriteAttributeString("formatCode", code);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();

        writer.WriteStartElement("fonts", ns);
        writer.WriteAttributeString("count", "3");
        WriteFont(writer, bold: false, size: 11);
        WriteFont(writer, bold: true, size: 11);
        WriteFont(writer, bold: true, size: 13);
        writer.WriteEndElement();

        // Die zwei ersten Füllungen verlangt Excel in dieser Form.
        writer.WriteStartElement("fills", ns);
        writer.WriteAttributeString("count", "2");
        WriteFill(writer, "none");
        WriteFill(writer, "gray125");
        writer.WriteEndElement();

        writer.WriteStartElement("borders", ns);
        writer.WriteAttributeString("count", "2");
        WriteBorder(writer, bottomThin: false);
        WriteBorder(writer, bottomThin: true);
        writer.WriteEndElement();

        writer.WriteStartElement("cellStyleXfs", ns);
        writer.WriteAttributeString("count", "1");
        writer.WriteStartElement("xf", ns);
        writer.WriteAttributeString("numFmtId", "0");
        writer.WriteAttributeString("fontId", "0");
        writer.WriteAttributeString("fillId", "0");
        writer.WriteAttributeString("borderId", "0");
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteStartElement("cellXfs", ns);
        writer.WriteAttributeString("count", Count(CellFormats.Length));
        foreach (var (numberFormat, font, border, right) in CellFormats)
        {
            writer.WriteStartElement("xf", ns);
            writer.WriteAttributeString("numFmtId", Count(numberFormat));
            writer.WriteAttributeString("fontId", Count(font));
            writer.WriteAttributeString("fillId", "0");
            writer.WriteAttributeString("borderId", Count(border));
            writer.WriteAttributeString("xfId", "0");
            if (numberFormat != 0)
            {
                writer.WriteAttributeString("applyNumberFormat", "1");
            }

            if (font != 0)
            {
                writer.WriteAttributeString("applyFont", "1");
            }

            if (border != 0)
            {
                writer.WriteAttributeString("applyBorder", "1");
            }

            if (right)
            {
                writer.WriteAttributeString("applyAlignment", "1");
                writer.WriteStartElement("alignment", ns);
                writer.WriteAttributeString("horizontal", "right");
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();

        writer.WriteStartElement("cellStyles", ns);
        writer.WriteAttributeString("count", "1");
        writer.WriteStartElement("cellStyle", ns);
        writer.WriteAttributeString("name", "Normal");
        writer.WriteAttributeString("xfId", "0");
        writer.WriteAttributeString("builtinId", "0");
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteEndElement();
    }

    private static void WriteFont(XmlWriter writer, bool bold, int size)
    {
        const string ns = XlsxWriter.MainNamespace;
        writer.WriteStartElement("font", ns);
        if (bold)
        {
            writer.WriteStartElement("b", ns);
            writer.WriteEndElement();
        }

        WriteValue(writer, "sz", Count(size));
        WriteValue(writer, "name", "Calibri");
        WriteValue(writer, "family", "2");
        writer.WriteEndElement();
    }

    private static void WriteFill(XmlWriter writer, string pattern)
    {
        const string ns = XlsxWriter.MainNamespace;
        writer.WriteStartElement("fill", ns);
        writer.WriteStartElement("patternFill", ns);
        writer.WriteAttributeString("patternType", pattern);
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteBorder(XmlWriter writer, bool bottomThin)
    {
        const string ns = XlsxWriter.MainNamespace;
        writer.WriteStartElement("border", ns);
        foreach (var side in new[] { "left", "right", "top", "bottom", "diagonal" })
        {
            writer.WriteStartElement(side, ns);
            if (bottomThin && side == "bottom")
            {
                writer.WriteAttributeString("style", "thin");
                writer.WriteStartElement("color", ns);
                writer.WriteAttributeString("auto", "1");
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteValue(XmlWriter writer, string element, string value)
    {
        writer.WriteStartElement(element, XlsxWriter.MainNamespace);
        writer.WriteAttributeString("val", value);
        writer.WriteEndElement();
    }

    private static string Count(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
