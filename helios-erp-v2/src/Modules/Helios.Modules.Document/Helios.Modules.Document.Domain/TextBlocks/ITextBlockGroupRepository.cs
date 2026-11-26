using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Domain.TextBlocks;

/// <summary>
/// Zugriff auf die Gruppen der Textblöcke. Implementierungen liefern nur nicht gelöschte Gruppen
/// des aktuellen Mandanten. Eine Gruppe wird immer mit allen ihren Textblöcken geladen, auch den
/// gelöschten.
/// </summary>
public interface ITextBlockGroupRepository : IRepository<TextBlockGroup, TextBlockGroupId>
{
    /// <summary>Alle nicht gelöschten Gruppen des Mandanten mit ihren Textblöcken, unsortiert.</summary>
    Task<IReadOnlyList<TextBlockGroup>> ListAsync(CancellationToken cancellationToken = default);
}
