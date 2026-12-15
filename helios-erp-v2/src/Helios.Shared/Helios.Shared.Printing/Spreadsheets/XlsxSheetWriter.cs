using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Helios.Shared.Application.Spreadsheets;

namespace Helios.Shared.Printing.Spreadsheets;

/// <summary>
/// Schreibt ein Blatt (<c>xl/worksheets/sheetN.xml</c>): Titelzeilen, eine leere Zeile, den Spaltenkopf (fett, fixiert)
/// und die Zeilen, die erst hier gelesen werden. Leere Zellen (<c>null</c>) werden weggelassen.
/// </summary>
internal static partial class XlsxSheetWriter
{
    private const string Ns = XlsxWriter.MainNamespace;

    /// <summary>Tag 0 der Datumszahlen von Excel (mit dem Schaltjahr 1900 des Originals verrechnet).</summary>
    private static readonly DateTime ExcelEpoch = new(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>Ab hier stimmen die Datumszahlen von Excel; frühere Daten stehen als Text.</summary>
    private static readonly DateTime FirstExactDate = new(1900, 3, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>Zeitzone der Mappen (<c>Europe/Zurich</c>, wie <c>IDateTimeProvider.SwissTimeZone</c>).</summary>
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Schreibt das Blatt.</summary>
    /// <exception cref="SpreadsheetException">Zu viele Zeilen oder eine Zeile mit mehr Zellen als Spalten.</exception>
    public static void Write(XmlWriter writer, SpreadsheetSheet sheet)
    {
        var columns = sheet.Columns;
        var letters = new string[columns.Count];
        for (var index = 0; index < letters.Length; index++)
        {
            letters[index] = ColumnName(index);
        }

        var titles = sheet.TitleLines ?? [];
        var headerRow = titles.Count == 0 ? 1 : titles.Count + 2;
        if (headerRow > SpreadsheetFormats.MaxRowsPerSheet)
        {
            throw TooManyRows(sheet);
        }

        writer.WriteStartElement("worksheet", Ns);
        WriteFrozenHeader(writer, headerRow);
        WriteColumns(writer, columns);

        writer.WriteStartElement("sheetData", Ns);
        for (var index = 0; index < titles.Count; index++)
        {
            var row = index + 1;
            StartRow(writer, row);
            WriteText(writer, letters[0], row, titles[index], index == 0 ? XlsxStyles.Title : XlsxStyles.General);
            writer.WriteEndElement();
        }

        StartRow(writer, headerRow);
        for (var index = 0; index < columns.Count; index++)
        {
            var style = columns[index].Kind is SpreadsheetValueKind.Text or SpreadsheetValueKind.Boolean
                ? XlsxStyles.Header
                : XlsxStyles.HeaderRight;
            WriteText(writer, letters[index], headerRow, columns[index].Header, style);
        }

        writer.WriteEndElement();

        var rowNumber = headerRow;
        foreach (var cells in sheet.Rows ?? [])
        {
            rowNumber++;
            if (rowNumber > SpreadsheetFormats.MaxRowsPerSheet)
            {
                throw TooManyRows(sheet);
            }

            var count = cells?.Count ?? 0;
            if (count > columns.Count)
            {
                throw new SpreadsheetException(
                    $"Die {XlsxRules.Number(rowNumber - headerRow)}. Zeile des Blatts «{sheet.Name}» hat {XlsxRules.Number(count)} Zellen, das Blatt aber nur {XlsxRules.Number(columns.Count)} Spalten.");
            }

            StartRow(writer, rowNumber);
            for (var index = 0; index < count; index++)
            {
                WriteCell(writer, letters[index], rowNumber, columns[index].Kind, cells![index]);
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement(); // sheetData
        writer.WriteEndElement(); // worksheet
    }

    /// <summary>Name der Spalte ab 0: A, B, …, Z, AA, AB, …</summary>
    internal static string ColumnName(int index)
    {
        var name = new StringBuilder(3);
        for (var value = index + 1; value > 0; value = (value - 1) / 26)
        {
            name.Insert(0, (char)('A' + ((value - 1) % 26)));
        }

        return name.ToString();
    }

    /// <summary>
    /// Ortszeit in der Schweiz: Ein Zeitpunkt in UTC (<see cref="DateTimeKind.Utc"/>) oder in der Ortszeit des Servers
    /// (<see cref="DateTimeKind.Local"/>) wird nach <c>Europe/Zurich</c> umgerechnet, mit Sommerzeit; ohne Angabe der Zone
    /// (<see cref="DateTimeKind.Unspecified"/>) ist es schon die Ortszeit und bleibt.
    /// </summary>
    internal static DateTime SwissLocal(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => TimeZoneInfo.ConvertTimeFromUtc(value, SwissTime),
        DateTimeKind.Local => TimeZoneInfo.ConvertTime(value, SwissTime),
        _ => value,
    };

    /// <summary>Ortszeit in der Schweiz zu einem Zeitpunkt mit beliebigem Offset (aus PostgreSQL: Offset 0).</summary>
    internal static DateTime SwissLocal(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, SwissTime).DateTime;

    /// <summary>Datumszahl von Excel; <c>null</c>, wenn das Datum vor dem 1. März 1900 liegt.</summary>
    internal static double? SerialDate(DateTime value) =>
        value < FirstExactDate ? null : (value - ExcelEpoch).TotalDays;

    /// <summary>
    /// Text, wie er in die Zelle kommt: ohne Zeichen, die XML nicht kennt, Zeilenende als <c>\n</c>, die Schreibweise
    /// <c>_xHHHH_</c> geschützt (Excel deutet sie sonst als Zeichen), höchstens 32'767 Zeichen.
    /// </summary>
    internal static string CellText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var clean = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (char.IsHighSurrogate(character))
            {
                if (index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
                {
                    clean.Append(character).Append(text[index + 1]);
                    index++;
                }

                continue;
            }

            if (character == '\r')
            {
                if (index + 1 >= text.Length || text[index + 1] != '\n')
                {
                    clean.Append('\n');
                }

                continue;
            }

            if (character is '\t' or '\n' || (character >= ' ' && !char.IsLowSurrogate(character) && character is not ('\xFFFE' or '\xFFFF')))
            {
                clean.Append(character);
            }
        }

        var result = clean.ToString();
        if (result.Contains("_x", StringComparison.OrdinalIgnoreCase))
        {
            result = EscapePattern().Replace(result, "_x005F_$1");
        }

        if (result.Length > SpreadsheetFormats.MaxCellTextLength)
        {
            var cut = SpreadsheetFormats.MaxCellTextLength - 1;
            if (char.IsHighSurrogate(result[cut - 1]))
            {
                cut--;
            }

            result = string.Concat(result.AsSpan(0, cut), "…");
        }

        return result;
    }

    private static void WriteFrozenHeader(XmlWriter writer, int headerRow)
    {
        var first = "A" + Number(headerRow + 1);
        writer.WriteStartElement("sheetViews", Ns);
        writer.WriteStartElement("sheetView", Ns);
        writer.WriteAttributeString("workbookViewId", "0");
        writer.WriteStartElement("pane", Ns);
        writer.WriteAttributeString("ySplit", Number(headerRow));
        writer.WriteAttributeString("topLeftCell", first);
        writer.WriteAttributeString("activePane", "bottomLeft");
        writer.WriteAttributeString("state", "frozen");
        writer.WriteEndElement();
        writer.WriteStartElement("selection", Ns);
        writer.WriteAttributeString("pane", "bottomLeft");
        writer.WriteAttributeString("activeCell", first);
        writer.WriteAttributeString("sqref", first);
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteColumns(XmlWriter writer, IReadOnlyList<SpreadsheetColumn> columns)
    {
        if (!columns.Any(column => column.WidthChars > 0))
        {
            return;
        }

        writer.WriteStartElement("cols", Ns);
        for (var index = 0; index < columns.Count; index++)
        {
            if (columns[index].WidthChars <= 0)
            {
                continue;
            }

            var number = Number(index + 1);
            writer.WriteStartElement("col", Ns);
            writer.WriteAttributeString("min", number);
            writer.WriteAttributeString("max", number);
            writer.WriteAttributeString("width", columns[index].WidthChars.ToString("0.##", CultureInfo.InvariantCulture));
            writer.WriteAttributeString("customWidth", "1");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void StartRow(XmlWriter writer, int row)
    {
        writer.WriteStartElement("row", Ns);
        writer.WriteAttributeString("r", Number(row));
    }

    private static void WriteCell(XmlWriter writer, string letter, int row, SpreadsheetValueKind kind, object? value)
    {
        switch (value)
        {
            case null:
                return;
            case string text:
                WriteText(writer, letter, row, text, XlsxStyles.General);
                return;
            case bool flag:
                WriteValue(writer, letter, row, "b", flag ? "1" : "0", XlsxStyles.General);
                return;
            case DateOnly date:
                WriteDate(writer, letter, row, date.ToDateTime(TimeOnly.MinValue), kind == SpreadsheetValueKind.DateTime ? XlsxStyles.DateTime : XlsxStyles.Date);
                return;
            case DateTime dateTime:
                WriteDate(writer, letter, row, SwissLocal(dateTime), kind == SpreadsheetValueKind.Date ? XlsxStyles.Date : XlsxStyles.DateTime);
                return;
            case DateTimeOffset offset:
                WriteDate(writer, letter, row, SwissLocal(offset), kind == SpreadsheetValueKind.Date ? XlsxStyles.Date : XlsxStyles.DateTime);
                return;
            case decimal number:
                WriteNumber(writer, letter, row, kind, kind == SpreadsheetValueKind.Percent ? number / 100m : number);
                return;
            case double number:
                WriteNumber(writer, letter, row, kind, kind == SpreadsheetValueKind.Percent ? number / 100d : number);
                return;
            case float number:
                WriteNumber(writer, letter, row, kind, kind == SpreadsheetValueKind.Percent ? number / 100d : number);
                return;
            case int or long or short or byte or sbyte or ushort or uint or ulong:
                var whole = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                WriteNumber(writer, letter, row, kind, kind == SpreadsheetValueKind.Percent ? whole / 100m : whole);
                return;
            default:
                WriteText(writer, letter, row, Convert.ToString(value, CultureInfo.InvariantCulture), XlsxStyles.General);
                return;
        }
    }

    private static void WriteNumber(XmlWriter writer, string letter, int row, SpreadsheetValueKind kind, decimal value) =>
        WriteValue(writer, letter, row, null, value.ToString(CultureInfo.InvariantCulture), NumberStyle(kind));

    private static void WriteNumber(XmlWriter writer, string letter, int row, SpreadsheetValueKind kind, double value)
    {
        // Excel kennt weder «keine Zahl» noch Unendlich: Die Zelle bleibt leer.
        if (double.IsFinite(value))
        {
            WriteValue(writer, letter, row, null, value.ToString("R", CultureInfo.InvariantCulture), NumberStyle(kind));
        }
    }

    private static int NumberStyle(SpreadsheetValueKind kind) => kind switch
    {
        SpreadsheetValueKind.Integer => XlsxStyles.Integer,
        SpreadsheetValueKind.Decimal => XlsxStyles.Decimal,
        SpreadsheetValueKind.Percent => XlsxStyles.Percent,
        _ => XlsxStyles.General,
    };

    private static void WriteDate(XmlWriter writer, string letter, int row, DateTime value, int style)
    {
        var serial = SerialDate(value);
        if (serial is null)
        {
            var shown = style == XlsxStyles.Date ? "dd.MM.yyyy" : "dd.MM.yyyy HH:mm";
            WriteText(writer, letter, row, value.ToString(shown, CultureInfo.InvariantCulture), XlsxStyles.General);
            return;
        }

        WriteValue(writer, letter, row, null, serial.Value.ToString("R", CultureInfo.InvariantCulture), style);
    }

    private static void WriteValue(XmlWriter writer, string letter, int row, string? type, string value, int style)
    {
        StartCell(writer, letter, row, style);
        if (type is not null)
        {
            writer.WriteAttributeString("t", type);
        }

        writer.WriteStartElement("v", Ns);
        writer.WriteString(value);
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteText(XmlWriter writer, string letter, int row, string? text, int style)
    {
        var value = CellText(text);
        if (value.Length == 0)
        {
            if (style != XlsxStyles.General)
            {
                // Leerer Kopf: die Zelle trägt trotzdem Format und Linie.
                StartCell(writer, letter, row, style);
                writer.WriteEndElement();
            }

            return;
        }

        StartCell(writer, letter, row, style);
        writer.WriteAttributeString("t", "inlineStr");
        writer.WriteStartElement("is", Ns);
        writer.WriteStartElement("t", Ns);
        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]) || value.Contains('\n', StringComparison.Ordinal))
        {
            writer.WriteAttributeString("xml", "space", null, "preserve");
        }

        writer.WriteString(value);
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void StartCell(XmlWriter writer, string letter, int row, int style)
    {
        writer.WriteStartElement("c", Ns);
        writer.WriteAttributeString("r", letter + Number(row));
        if (style != XlsxStyles.General)
        {
            writer.WriteAttributeString("s", Number(style));
        }
    }

    private static SpreadsheetException TooManyRows(SpreadsheetSheet sheet) =>
        new($"Das Blatt «{sheet.Name}» hat mehr als {XlsxRules.Number(SpreadsheetFormats.MaxRowsPerSheet)} Zeilen (Titel, Kopf und Daten zusammen); mehr kann Excel nicht anzeigen.");

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex("_(x[0-9A-Fa-f]{4}_)", RegexOptions.CultureInvariant)]
    private static partial Regex EscapePattern();
}
