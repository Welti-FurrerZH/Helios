using System.Globalization;
using Helios.Shared.Application.Printing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Helios.Shared.Printing;

/// <summary>
/// <see cref="IPdfMerger"/> mit PDFsharp: jede Datei im Import-Modus öffnen und ihre Seiten der Reihe
/// nach ins Ergebnis übernehmen.
/// </summary>
/// <remarks>
/// Ein mehrfach übergebenes Array wird nur einmal geöffnet; seine Seiten werden je Vorkommen neu
/// angehängt und teilen sich Inhalt, Schriften und Bilder (n Kopien kosten kaum mehr als eine). Die
/// Instanz hält keinen Zustand je Aufruf und darf von mehreren Aufrufen zugleich benutzt werden.
/// </remarks>
internal sealed class PdfMerger : IPdfMerger
{
    /// <inheritdoc />
    public Task<RenderedPdf> MergeAsync(IReadOnlyList<byte[]> pdfs, string title, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pdfs);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<RenderedPdf>(cancellationToken);
        }

        // Lesen und Schreiben sind Rechenarbeit ohne Wartepunkte: auf einen Arbeitsfaden damit.
        return Task.Run(() => Merge(pdfs, title, cancellationToken), cancellationToken);
    }

    /// <summary>Hängt die Dateien auf dem aufrufenden Faden aneinander.</summary>
    internal static RenderedPdf Merge(IReadOnlyList<byte[]> pdfs, string? title, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pdfs);
        CheckLimits(pdfs);

        var opened = new Dictionary<byte[], PdfDocument>(ReferenceEqualityComparer.Instance);
        var streams = new List<MemoryStream>();
        try
        {
            using var result = new PdfDocument();
            string? language = null;
            for (var index = 0; index < pdfs.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var content = pdfs[index];
                if (!opened.TryGetValue(content, out var source))
                {
                    var stream = new MemoryStream(content, writable: false);
                    streams.Add(stream);
                    source = Open(stream, index);
                    opened[content] = source;
                }

                if (string.IsNullOrWhiteSpace(language) && !string.IsNullOrWhiteSpace(source.Language))
                {
                    language = source.Language;
                }

                result.SetRequiredVersion(source.Version);
                for (var page = 0; page < source.PageCount; page++)
                {
                    result.AddPage(source.Pages[page]);
                }
            }

            if (result.PageCount == 0)
            {
                throw new PrintDocumentException("Die PDF-Dateien enthalten keine Seite; es gibt nichts zu drucken.");
            }

            // Wie der Renderer (Regel 7): Titel und als Ersteller «Helios ERP»; keine Namen von Benutzern.
            result.Info.Title = title ?? string.Empty;
            result.Info.Author = PrintDocumentBuilder.Producer;
            result.Info.Creator = PrintDocumentBuilder.Producer;
            result.Info.Subject = string.Empty;
            result.Info.Keywords = string.Empty;
            if (!string.IsNullOrWhiteSpace(language))
            {
                result.Language = language;
            }

            result.ViewerPreferences.DisplayDocTitle = true;

            // Nach dem Speichern lässt PDFsharp kein Lesen am Dokument mehr zu: Seitenzahl vorher.
            var pageCount = result.PageCount;
            cancellationToken.ThrowIfCancellationRequested();
            using var output = new MemoryStream();
            result.Save(output, closeStream: false);
            return new RenderedPdf(output.ToArray(), pageCount);
        }
        finally
        {
            foreach (var source in opened.Values)
            {
                source.Dispose();
            }

            foreach (var stream in streams)
            {
                stream.Dispose();
            }
        }
    }

    /// <summary>Prüft Anzahl und Grösse, bevor eine Datei geöffnet wird.</summary>
    /// <remarks>
    /// Die Anzahl zählt jedes Vorkommen. Die Grösse zählt jedes Array nur einmal (nach Referenz, wie
    /// in <see cref="Merge"/>): Kopien desselben Arrays stehen nur einmal im Ergebnis, 50 Kopien eines
    /// leeren Materialscheins mit grossem Logo sollen nicht an der Grenze von 50 MB scheitern.
    /// </remarks>
    private static void CheckLimits(IReadOnlyList<byte[]> pdfs)
    {
        if (pdfs.Count == 0)
        {
            throw new PrintDocumentException("Es wurde keine PDF-Datei zum Zusammenfügen übergeben.");
        }

        if (pdfs.Count > PdfMergeLimits.MaxFiles)
        {
            throw new PrintDocumentException(
                $"Es lassen sich höchstens {PdfMergeLimits.MaxFiles} PDF-Dateien in einem Druck zusammenfügen (übergeben: {pdfs.Count}). Bitte weniger auswählen.");
        }

        long total = 0;
        var counted = new HashSet<byte[]>(ReferenceEqualityComparer.Instance);
        for (var index = 0; index < pdfs.Count; index++)
        {
            var content = pdfs[index];
            if (content is null || content.Length == 0)
            {
                throw new PrintDocumentException($"Die PDF-Datei {Number(index)} ist leer.");
            }

            if (counted.Add(content))
            {
                total += content.Length;
            }
        }

        if (total > PdfMergeLimits.MaxTotalBytes)
        {
            throw new PrintDocumentException(
                $"Die PDF-Dateien sind zusammen grösser als {PdfMergeLimits.MaxTotalBytes / (1024 * 1024)} MB. Bitte weniger auswählen.");
        }
    }

    /// <summary>Öffnet eine Datei zum Übernehmen ihrer Seiten; eine unlesbare Datei ergibt eine deutsche Meldung.</summary>
    private static PdfDocument Open(MemoryStream stream, int index)
    {
        try
        {
            return PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            // Die Meldung der Bibliothek bleibt draussen: Sie ist englisch und nennt Innereien der Datei.
            throw new PrintDocumentException($"Die PDF-Datei {Number(index)} ist nicht lesbar oder geschützt.");
        }
    }

    /// <summary>Stelle in der Liste, ab 1.</summary>
    private static string Number(int index) => (index + 1).ToString(CultureInfo.InvariantCulture);
}
