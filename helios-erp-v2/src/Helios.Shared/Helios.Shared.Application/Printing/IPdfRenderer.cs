namespace Helios.Shared.Application.Printing;

/// <summary>Ein erzeugtes PDF.</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="PageCount">Anzahl Seiten.</param>
public sealed record RenderedPdf(byte[] Content, int PageCount);

/// <summary>Macht aus einem <see cref="PrintDocument"/> ein PDF.</summary>
public interface IPdfRenderer
{
    /// <summary>
    /// Erzeugt das PDF. Wirft nie wegen des Inhalts von Texten (fremde Texte sind Daten);
    /// ungültige Masse oder Bilder führen zu einer <see cref="PrintDocumentException"/> mit
    /// deutscher Meldung.
    /// </summary>
    /// <param name="document">Das Druckdokument.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das PDF und seine Seitenzahl.</returns>
    Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default);
}
