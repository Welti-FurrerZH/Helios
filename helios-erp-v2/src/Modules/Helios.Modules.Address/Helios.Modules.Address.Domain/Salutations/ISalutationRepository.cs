using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Domain.Salutations;

/// <summary>
/// Zugriff auf Anreden. Implementierungen liefern nur Anreden des aktuellen Mandanten;
/// gelöschte Anreden nur dort, wo es ausdrücklich verlangt ist.
/// </summary>
public interface ISalutationRepository : IRepository<Salutation, SalutationId>
{
    /// <summary>Alle nicht gelöschten Anreden des Mandanten.</summary>
    Task<IReadOnlyList<Salutation>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Alle Anreden des Mandanten einschliesslich der gelöschten. Adressen und Dokumente
    /// verweisen weiterhin auf gelöschte Anreden und müssen deren Texte lesen können.
    /// </summary>
    Task<IReadOnlyList<Salutation>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default);
}
