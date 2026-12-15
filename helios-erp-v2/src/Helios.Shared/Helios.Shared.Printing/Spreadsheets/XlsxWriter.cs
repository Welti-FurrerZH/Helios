using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Helios.Shared.Application.Spreadsheets;

namespace Helios.Shared.Printing.Spreadsheets;

/// <summary>
/// <see cref="ISpreadsheetWriter"/> ohne Bibliothek: Office Open XML (SpreadsheetML) mit <see cref="ZipArchive"/> und
/// <see cref="XmlWriter"/>. Texte stehen als Inline-Strings in der Zelle (keine Tabelle gemeinsamer Texte), die Zeilen
/// werden beim Schreiben gelesen und nicht im Speicher gesammelt. Die Instanz hält keinen Zustand und darf von mehreren
/// Aufrufen zugleich benutzt werden.
/// </summary>
/// <remarks>
/// Teile der Datei: <c>[Content_Types].xml</c>, <c>_rels/.rels</c>, <c>xl/workbook.xml</c>,
/// <c>xl/_rels/workbook.xml.rels</c>, <c>xl/styles.xml</c> und je Blatt <c>xl/worksheets/sheetN.xml</c>. Formate:
/// <see cref="XlsxStyles"/>.
/// </remarks>
internal sealed class XlsxWriter : ISpreadsheetWriter
{
    internal const string MainNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    internal const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationshipNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string RelationshipTypes = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    /// <summary>Zeitpunkt der Einträge im Zip: fest, damit gleicher Inhalt dieselbe Datei ergibt.</summary>
    private static readonly DateTimeOffset EntryTime = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly XmlWriterSettings XmlSettings = new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        Indent = false,
        NewLineHandling = NewLineHandling.None,
        CloseOutput = false,
    };

    /// <inheritdoc />
    public byte[] Write(IReadOnlyList<SpreadsheetSheet> sheets)
    {
        if (sheets is null || sheets.Count == 0)
        {
            throw new SpreadsheetException("Eine Mappe braucht mindestens ein Blatt.");
        }

        XlsxRules.CheckSheets(sheets);

        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            WritePart(zip, "[Content_Types].xml", CompressionLevel.Optimal, writer => WriteContentTypes(writer, sheets.Count));
            WritePart(zip, "_rels/.rels", CompressionLevel.Optimal, WritePackageRelationships);
            WritePart(zip, "xl/workbook.xml", CompressionLevel.Optimal, writer => WriteWorkbook(writer, sheets));
            WritePart(zip, "xl/_rels/workbook.xml.rels", CompressionLevel.Optimal, writer => WriteWorkbookRelationships(writer, sheets.Count));
            WritePart(zip, "xl/styles.xml", CompressionLevel.Optimal, XlsxStyles.Write);
            for (var index = 0; index < sheets.Count; index++)
            {
                var sheet = sheets[index];
                WritePart(zip, SheetPath(index), CompressionLevel.Fastest, writer => XlsxSheetWriter.Write(writer, sheet));
            }
        }

        return output.ToArray();
    }

    private static string SheetPath(int index) =>
        "xl/worksheets/sheet" + (index + 1).ToString(CultureInfo.InvariantCulture) + ".xml";

    private static void WritePart(ZipArchive zip, string path, CompressionLevel level, Action<XmlWriter> write)
    {
        var entry = zip.CreateEntry(path, level);
        entry.LastWriteTime = EntryTime;
        using var stream = entry.Open();
        using var writer = XmlWriter.Create(stream, XmlSettings);
        writer.WriteStartDocument(standalone: true);
        write(writer);
        writer.WriteEndDocument();
    }

    private static void WriteContentTypes(XmlWriter writer, int sheetCount)
    {
        writer.WriteStartElement("Types", ContentTypesNamespace);
        WriteDefault(writer, "rels", "application/vnd.openxmlformats-package.relationships+xml");
        WriteDefault(writer, "xml", "application/xml");
        WriteOverride(writer, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
        for (var index = 0; index < sheetCount; index++)
        {
            WriteOverride(writer, "/" + SheetPath(index), "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
        }

        WriteOverride(writer, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
        writer.WriteEndElement();

        static void WriteDefault(XmlWriter writer, string extension, string contentType)
        {
            writer.WriteStartElement("Default", ContentTypesNamespace);
            writer.WriteAttributeString("Extension", extension);
            writer.WriteAttributeString("ContentType", contentType);
            writer.WriteEndElement();
        }

        static void WriteOverride(XmlWriter writer, string partName, string contentType)
        {
            writer.WriteStartElement("Override", ContentTypesNamespace);
            writer.WriteAttributeString("PartName", partName);
            writer.WriteAttributeString("ContentType", contentType);
            writer.WriteEndElement();
        }
    }

    private static void WritePackageRelationships(XmlWriter writer)
    {
        writer.WriteStartElement("Relationships", PackageRelationshipNamespace);
        WriteRelationship(writer, "rId1", "officeDocument", "xl/workbook.xml");
        writer.WriteEndElement();
    }

    private static void WriteWorkbook(XmlWriter writer, IReadOnlyList<SpreadsheetSheet> sheets)
    {
        writer.WriteStartElement("workbook", MainNamespace);
        writer.WriteAttributeString("xmlns", "r", null, RelationshipNamespace);
        writer.WriteStartElement("sheets", MainNamespace);
        for (var index = 0; index < sheets.Count; index++)
        {
            var number = (index + 1).ToString(CultureInfo.InvariantCulture);
            writer.WriteStartElement("sheet", MainNamespace);
            writer.WriteAttributeString("name", sheets[index].Name);
            writer.WriteAttributeString("sheetId", number);
            writer.WriteAttributeString("id", RelationshipNamespace, "rId" + number);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteWorkbookRelationships(XmlWriter writer, int sheetCount)
    {
        writer.WriteStartElement("Relationships", PackageRelationshipNamespace);
        for (var index = 0; index < sheetCount; index++)
        {
            var number = (index + 1).ToString(CultureInfo.InvariantCulture);
            WriteRelationship(writer, "rId" + number, "worksheet", "worksheets/sheet" + number + ".xml");
        }

        WriteRelationship(writer, "rId" + (sheetCount + 1).ToString(CultureInfo.InvariantCulture), "styles", "styles.xml");
        writer.WriteEndElement();
    }

    private static void WriteRelationship(XmlWriter writer, string id, string type, string target)
    {
        writer.WriteStartElement("Relationship", PackageRelationshipNamespace);
        writer.WriteAttributeString("Id", id);
        writer.WriteAttributeString("Type", RelationshipTypes + type);
        writer.WriteAttributeString("Target", target);
        writer.WriteEndElement();
    }
}
