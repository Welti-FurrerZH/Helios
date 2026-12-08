namespace Helios.Shared.Application.Printing;

/// <summary>
/// Hängt fertige PDF-Dateien in der gegebenen Reihenfolge zu einer zusammen (Entwurf Materialschein
/// 8.4, Paket PZ): mehrere Lieferscheine oder Auftragsscheine in einem Druck, n Kopien des leeren
/// Materialscheins. Jede Datei behält ihre Seiten samt der gedruckten Seitenzahlen («Seite 1 von 2»);
/// es wird nichts neu umbrochen.
/// </summary>
/// <remarks>
/// Grenzen nach <see cref="PdfMergeLimits"/>. Eine leere Liste, eine leere oder unlesbare Datei, eine
/// überschrittene Grenze oder ein Ergebnis ohne Seite führen zu einer
/// <see cref="PrintDocumentException"/> mit deutscher Meldung. Das Ergebnis trägt den Titel und als
/// Autor und Ersteller «Helios ERP» (keine Namen von Benutzern); die Sprache übernimmt es von der
/// ersten Datei, die eine nennt.
/// </remarks>
public interface IPdfMerger
{
    /// <summary>Hängt die Dateien aneinander.</summary>
    /// <param name="pdfs">
    /// Die Dateien in der Reihenfolge des Ergebnisses. Dieselbe Datei (dasselbe Array) darf mehrmals
    /// vorkommen, z. B. für Kopien; ihr Inhalt steht dann nur einmal im Ergebnis und zählt nur
    /// einmal für <see cref="PdfMergeLimits.MaxTotalBytes"/>.
    /// </param>
    /// <param name="title">Titel des Ergebnisses (Metadaten).</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Das zusammengehängte PDF und seine Seitenzahl.</returns>
    Task<RenderedPdf> MergeAsync(IReadOnlyList<byte[]> pdfs, string title, CancellationToken cancellationToken = default);
}

/// <summary>Grenzen von <see cref="IPdfMerger"/>.</summary>
public static class PdfMergeLimits
{
    /// <summary>Höchstzahl Dateien je Aufruf (mehrfach übergebene zählen mehrfach).</summary>
    public const int MaxFiles = 200;

    /// <summary>
    /// Höchste Summe der Grössen der verschiedenen übergebenen Dateien: 50 MB. Ein mehrfach
    /// übergebenes Array zählt nur einmal, denn sein Inhalt steht nur einmal im Ergebnis.
    /// </summary>
    public const long MaxTotalBytes = 50L * 1024 * 1024;
}
