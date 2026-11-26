using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Domain.CalculationTemplates;

/// <summary>
/// Zugriff auf Kalkulationsschemas. Implementierungen laden ein Schema immer zusammen mit
/// seinen nicht gelöschten Zeilen und liefern nur Schemas des aktuellen Mandanten, die nicht
/// gelöscht sind.
/// </summary>
public interface ICalculationTemplateRepository : IRepository<CalculationTemplate, CalculationTemplateId>
{
    /// <summary>Alle nicht gelöschten Schemas des Mandanten mit ihren Zeilen.</summary>
    Task<IReadOnlyList<CalculationTemplate>> ListAsync(CancellationToken cancellationToken = default);
}
