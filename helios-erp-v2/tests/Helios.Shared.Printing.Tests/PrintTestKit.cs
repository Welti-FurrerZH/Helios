using System.Text;
using FluentAssertions;
using Helios.Shared.Application.Printing;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;

namespace Helios.Shared.Printing.Tests;

/// <summary>Gemeinsame Hilfen der Tests: ein Renderer, kleine Dokumente, Gang durch das Dokument der PDF-Bibliothek.</summary>
internal static class PrintTestKit
{
    /// <summary>Ein Renderer für alle Tests; er hält keinen Zustand je Dokument.</summary>
    public static MigraDocPdfRenderer Renderer { get; } = new();

    public static Task<RenderedPdf> RenderAsync(PrintDocument document) => Renderer.RenderAsync(document);

    /// <summary>Dokument ohne Briefkopf und Adresse mit den angegebenen Bausteinen.</summary>
    public static PrintDocument Document(params PrintBlock[] blocks) => new() { Title = "Test", Blocks = blocks };

    /// <summary>Briefkopf nur mit Seitenzahl.</summary>
    public static PrintLetterhead PageNumbersOnly { get; } = new() { ShowPageNumbers = true };

    /// <summary>Prüft, was jedes PDF erfüllen muss, und öffnet es mit PDFsharp.</summary>
    public static PdfProbe Open(RenderedPdf pdf)
    {
        pdf.Content.Should().NotBeNull();
        pdf.Content.Length.Should().BeGreaterThan(100);
        Encoding.ASCII.GetString(pdf.Content, 0, 5).Should().Be("%PDF-");

        var probe = new PdfProbe(pdf.Content);
        probe.PageCount.Should().Be(pdf.PageCount, "die gemeldete Seitenzahl muss der im PDF entsprechen");
        return probe;
    }

    /// <summary>Alle Teile des Dokuments der PDF-Bibliothek: Abschnitte, Fusszeile, Tabellen, Zellen, Absätze, Textstücke.</summary>
    public static List<DocumentObject> Walk(Document document)
    {
        var result = new List<DocumentObject>();
        foreach (var section in document.Sections)
        {
            Collect(section, result);
        }

        return result;
    }

    /// <summary>Ein Teil und alles darin.</summary>
    public static List<DocumentObject> Walk(DocumentObject root)
    {
        var result = new List<DocumentObject>();
        Collect(root, result);
        return result;
    }

    /// <summary>Die Tabelle mit der Marke <paramref name="tag"/>.</summary>
    public static Table FindTable(Document document, string tag) =>
        Walk(document).OfType<Table>().Single(table => Equals(table.Tag, tag));

    private static void Collect(DocumentObject? item, List<DocumentObject> result)
    {
        if (item is null)
        {
            return;
        }

        result.Add(item);
        IEnumerable<DocumentObject?> children = item switch
        {
            Section section => section.Elements.Concat(section.Footers.Primary.Elements),
            Table table => table.Rows,
            Row row => row.Cells,
            Cell cell => cell.Elements,
            Paragraph paragraph => paragraph.Elements,
            FormattedText formatted => formatted.Elements,
            _ => [],
        };
        foreach (var child in children)
        {
            Collect(child, result);
        }
    }
}
