using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Domain.FilterTerms;

/// <summary>
/// Zugriff auf die Gruppen der Filterbegriffe. Implementierungen liefern nur Gruppen des
/// aktuellen Mandanten. Eine Gruppe wird immer mit allen ihren Begriffen geladen, auch den
/// gelöschten.
/// </summary>
public interface IFilterTermGroupRepository : IRepository<FilterTermGroup, FilterTermGroupId>
{
    /// <summary>Alle nicht gelöschten Gruppen des Mandanten mit ihren Begriffen, unsortiert.</summary>
    Task<IReadOnlyList<FilterTermGroup>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Alle Gruppen des Mandanten einschliesslich der gelöschten, nur zum Lesen. Die Nummer einer
    /// gelöschten Gruppe bleibt belegt.
    /// </summary>
    Task<IReadOnlyList<FilterTermGroup>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default);
}
