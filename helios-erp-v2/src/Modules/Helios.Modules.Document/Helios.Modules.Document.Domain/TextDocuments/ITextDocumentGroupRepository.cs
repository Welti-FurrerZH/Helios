using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Domain.TextDocuments;

/// <summary>
/// Zugriff auf die Gruppen der Dokumente. Implementierungen liefern nur nicht gelöschte Gruppen
/// des aktuellen Mandanten. Eine Gruppe wird immer mit allen ihren Dokumenten geladen, auch den
/// gelöschten.
/// </summary>
public interface ITextDocumentGroupRepository : IRepository<TextDocumentGroup, TextDocumentGroupId>
{
    /// <summary>Alle nicht gelöschten Gruppen des Mandanten mit ihren Dokumenten, unsortiert.</summary>
    Task<IReadOnlyList<TextDocumentGroup>> ListAsync(CancellationToken cancellationToken = default);
}
