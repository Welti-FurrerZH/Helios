using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.Fonts;
using Helios.Shared.Printing.PaymentSlip;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;

namespace Helios.Shared.Printing;

/// <summary>
/// Ein Druckdokument, das umbrochen ist: Lage und Seite jedes Teils stehen fest, das PDF ist noch
/// nicht geschrieben. Tests lesen daran die Anordnung ab.
/// </summary>
/// <param name="Document">Das Dokument der PDF-Bibliothek.</param>
/// <param name="Renderer">Der Umbruch.</param>
/// <param name="Labels">Feste Texte in der Sprache des Dokuments.</param>
/// <param name="FontName">Die Schrift, mit der gedruckt wird.</param>
internal sealed record PreparedPrint(Document Document, DocumentRenderer Renderer, PrintLabels Labels, string FontName)
{
    /// <summary>Anzahl Seiten.</summary>
    public int PageCount => Renderer.FormattedDocument?.PageCount ?? 0;
}

/// <summary>
/// <see cref="IPdfRenderer"/> mit PDFsharp/MigraDoc. Die einzige Stelle der Anwendung, die die
/// PDF-Bibliothek kennt.
/// </summary>
/// <remarks>
/// Ablauf: Druckdokument prüfen (Masse, Grenzen, Bilder), Schrift auflösen, in ein Dokument der
/// PDF-Bibliothek übersetzen (<see cref="PrintDocumentBuilder"/>), umbrechen, als PDF schreiben.
/// Die Instanz hält keinen Zustand je Dokument und darf von mehreren Aufrufen zugleich benutzt
/// werden.
/// </remarks>
internal sealed class MigraDocPdfRenderer : IPdfRenderer
{
    private readonly PrintFontCatalog _fonts;

    /// <param name="fontDirectory">Ordner mit Schriftdateien für Systeme ohne Windows-Schriften; <c>null</c> = keiner.</param>
    public MigraDocPdfRenderer(string? fontDirectory = null)
    {
        _fonts = PrintFontCatalog.Shared;
        _fonts.AddDirectory(fontDirectory);
    }

    /// <inheritdoc />
    public Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<RenderedPdf>(cancellationToken);
        }

        // Umbruch und Schreiben sind Rechenarbeit ohne Wartepunkte: auf einen Arbeitsfaden damit.
        return Task.Run(() => Render(document, cancellationToken), cancellationToken);
    }

    /// <summary>Erzeugt das PDF auf dem aufrufenden Faden.</summary>
    internal RenderedPdf Render(PrintDocument document, CancellationToken cancellationToken = default)
    {
        var prepared = Prepare(document, cancellationToken);

        var renderer = new PdfDocumentRenderer
        {
            Document = prepared.Document,
            DocumentRenderer = prepared.Renderer,
        };
        var pageCount = prepared.PageCount;
        renderer.PrepareRenderPages();
        for (var page = 1; page <= pageCount; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Eine Seite mit Zahlteil wird eigens geschrieben (Fusszeile über dem Zahlteil, dann der Zahlteil).
            if (!PaymentSlipPages.TryRender(prepared, renderer.PdfDocument, page))
            {
                renderer.RenderPages(page, page);
            }
        }

        // Regel 7: Titel, Sprache und als Ersteller «Helios ERP»; keine Namen von Benutzern.
        var pdf = renderer.PdfDocument;
        pdf.Info.Title = prepared.Document.Info.Title ?? string.Empty;
        pdf.Info.Author = PrintDocumentBuilder.Producer;
        pdf.Info.Creator = PrintDocumentBuilder.Producer;
        pdf.Info.Subject = string.Empty;
        pdf.Info.Keywords = string.Empty;
        pdf.Language = prepared.Labels.Language;
        pdf.ViewerPreferences.DisplayDocTitle = true;

        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new MemoryStream();
        pdf.Save(stream, closeStream: false);
        return new RenderedPdf(stream.ToArray(), pageCount);
    }

    /// <summary>Prüft, übersetzt und umbricht das Druckdokument, ohne das PDF zu schreiben.</summary>
    internal PreparedPrint Prepare(PrintDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();

        PrintDocumentChecker.Check(document);

        PrintFontCatalog.Install();
        var fontName = _fonts.ResolveFamily(document.Page?.FontName);

        Document migraDoc;
        using (var measurer = new PrintTextMeasurer(fontName))
        {
            migraDoc = PrintDocumentBuilder.Build(document, fontName, measurer);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var renderer = new DocumentRenderer(migraDoc);
        renderer.PrepareDocumentProgress += (_, _) => cancellationToken.ThrowIfCancellationRequested();
        renderer.PrepareDocument();
        return new PreparedPrint(migraDoc, renderer, PrintLabels.For(document.Language), fontName);
    }
}
