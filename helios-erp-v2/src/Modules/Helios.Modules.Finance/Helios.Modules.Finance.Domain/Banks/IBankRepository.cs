using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Domain.Banks;

/// <summary>
/// Zugriff auf Bankverbindungen. Implementierungen liefern nur Zeilen des aktuellen
/// Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IBankRepository : IRepository<Bank, BankId>
{
    /// <summary>Alle nicht gelöschten Bankverbindungen des Mandanten.</summary>
    Task<IReadOnlyList<Bank>> ListAsync(CancellationToken cancellationToken = default);
}
