namespace Helios.Shared.Application.Abstractions;

/// <summary>
/// Objektspeicher für Dokumente, Fotos und Anhänge. Die Implementierung nutzt
/// MinIO (S3-kompatibel).
/// </summary>
public interface IFileStorage
{
    /// <summary>Lädt eine Datei hoch.</summary>
    /// <param name="path">Pfad bzw. Objektschlüssel inklusive Mandantenpräfix.</param>
    /// <param name="content">Der Dateiinhalt.</param>
    /// <param name="contentType">MIME-Typ der Datei.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Der endgültige Objektschlüssel im Speicher.</returns>
    Task<string> UploadAsync(
        string path,
        Stream content,
        string contentType,
        CancellationToken cancellationToken = default);

    /// <summary>Lädt eine Datei herunter.</summary>
    /// <param name="path">Der Objektschlüssel.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Der Dateiinhalt als Stream.</returns>
    Task<Stream> DownloadAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Löscht eine Datei.</summary>
    /// <param name="path">Der Objektschlüssel.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Ein Task, der den Abschluss der Operation signalisiert.</returns>
    Task DeleteAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Erzeugt eine zeitlich begrenzte, signierte Download-URL.</summary>
    /// <param name="path">Der Objektschlüssel.</param>
    /// <param name="validFor">Gültigkeitsdauer der URL.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die signierte URL.</returns>
    Task<string> GetPresignedUrlAsync(
        string path,
        TimeSpan validFor,
        CancellationToken cancellationToken = default);

    /// <summary>Prüft, ob ein Objekt existiert.</summary>
    /// <param name="path">Der Objektschlüssel.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns><c>true</c>, wenn das Objekt existiert.</returns>
    Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default);
}
