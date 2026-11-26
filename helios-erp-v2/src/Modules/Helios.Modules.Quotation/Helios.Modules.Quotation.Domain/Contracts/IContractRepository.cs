using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Domain.Contracts;

/// <summary>
/// Zugriff auf Verträge. Implementierungen laden einen Vertrag immer zusammen mit seinen
/// nicht gelöschten Textblöcken und liefern nur Verträge des aktuellen Mandanten, die nicht
/// gelöscht sind.
/// </summary>
public interface IContractRepository : IRepository<Contract, ContractId>
{
    /// <summary>Alle nicht gelöschten Verträge des Mandanten mit ihren Textblöcken.</summary>
    Task<IReadOnlyList<Contract>> ListAsync(CancellationToken cancellationToken = default);
}
