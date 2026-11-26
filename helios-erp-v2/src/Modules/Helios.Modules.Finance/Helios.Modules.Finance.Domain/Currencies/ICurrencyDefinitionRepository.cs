using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Domain.Currencies;

/// <summary>
/// Zugriff auf Währungen. Implementierungen laden eine Währung immer zusammen
/// mit ihren Kursperioden und liefern nur Währungen des aktuellen Mandanten,
/// die nicht gelöscht sind.
/// </summary>
public interface ICurrencyDefinitionRepository : IRepository<CurrencyDefinition, CurrencyDefinitionId>
{
    /// <summary>Alle nicht gelöschten Währungen des Mandanten mit ihren Kursperioden.</summary>
    Task<IReadOnlyList<CurrencyDefinition>> ListAsync(CancellationToken cancellationToken = default);
}
