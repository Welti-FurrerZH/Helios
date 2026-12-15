using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Helios.Shared.Printing.Tests.Spreadsheets;

/// <summary>Eine Zelle, wie sie in der Datei steht.</summary>
/// <param name="Type">Wert von <c>t</c> (<c>inlineStr</c>, <c>b</c>) oder <c>null</c> für eine Zahl.</param>
/// <param name="Style">Nummer des Formats (<c>s</c>), 0 ohne Angabe.</param>
/// <param name="Value">Text bzw. Wert von <c>v</c>.</param>
internal sealed record XlsxCell(string? Type, int Style, string Value)
{
    public double Number => double.Parse(Value, CultureInfo.InvariantCulture);
}

/// <summary>Liest eine geschriebene Mappe wieder: Teile des Pakets, Blätter, Zellen und Zahlenformate.</summary>
internal sealed class XlsxProbe : IDisposable
{
    public static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    public static readonly XNamespace Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public static readonly XNamespace PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    private readonly ZipArchive _zip;

    public XlsxProbe(byte[] content)
    {
        _zip = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
    }

    public IReadOnlyList<string> EntryNames => _zip.Entries.Select(entry => entry.FullName).ToList();

    public XDocument Part(string path)
    {
        var entry = _zip.GetEntry(path) ?? throw new InvalidOperationException($"Teil fehlt: {path}");
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    /// <summary>Ein Teil als Text, ohne ihn als Baum zu laden.</summary>
    public string Text(string path)
    {
        var entry = _zip.GetEntry(path) ?? throw new InvalidOperationException($"Teil fehlt: {path}");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    /// <summary>Namen der Blätter in ihrer Reihenfolge mit dem Pfad ihres Teils.</summary>
    public IReadOnlyList<(string Name, string Path)> Sheets()
    {
        var targets = Part("xl/_rels/workbook.xml.rels").Root!.Elements(PackageRelationships + "Relationship")
            .ToDictionary(item => (string)item.Attribute("Id")!, item => "xl/" + (string)item.Attribute("Target")!);
        return Part("xl/workbook.xml").Root!.Element(Main + "sheets")!.Elements(Main + "sheet")
            .Select(sheet => ((string)sheet.Attribute("name")!, targets[(string)sheet.Attribute(Relationships + "id")!]))
            .ToList();
    }

    /// <summary>Die Zellen eines Blatts nach Bezug («B5»).</summary>
    public Dictionary<string, XlsxCell> Cells(int sheetIndex = 0)
    {
        var sheet = Part(Sheets()[sheetIndex].Path);
        var cells = new Dictionary<string, XlsxCell>(StringComparer.Ordinal);
        foreach (var cell in sheet.Descendants(Main + "c"))
        {
            var type = (string?)cell.Attribute("t");
            var style = (int?)cell.Attribute("s") ?? 0;
            var value = type == "inlineStr"
                ? string.Concat(cell.Descendants(Main + "t").Select(text => text.Value))
                : (string?)cell.Element(Main + "v") ?? string.Empty;
            cells[(string)cell.Attribute("r")!] = new XlsxCell(type, style, value);
        }

        return cells;
    }

    /// <summary>Code des Zahlenformats eines Formats (<c>s</c>): eigene Formate aus der Datei, sonst die Nummer.</summary>
    public string NumberFormat(int style)
    {
        var styles = Part("xl/styles.xml").Root!;
        var xf = styles.Element(Main + "cellXfs")!.Elements(Main + "xf").ElementAt(style);
        var id = (int)xf.Attribute("numFmtId")!;
        var custom = styles.Element(Main + "numFmts")?.Elements(Main + "numFmt")
            .FirstOrDefault(format => (int)format.Attribute("numFmtId")! == id);
        return custom is null ? "#" + id.ToString(CultureInfo.InvariantCulture) : (string)custom.Attribute("formatCode")!;
    }

    /// <summary>Schrift eines Formats fett.</summary>
    public bool IsBold(int style)
    {
        var styles = Part("xl/styles.xml").Root!;
        var xf = styles.Element(Main + "cellXfs")!.Elements(Main + "xf").ElementAt(style);
        var font = styles.Element(Main + "fonts")!.Elements(Main + "font").ElementAt((int)xf.Attribute("fontId")!);
        return font.Element(Main + "b") is not null;
    }

    public void Dispose() => _zip.Dispose();
}
