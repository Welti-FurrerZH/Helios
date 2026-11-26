using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Domain.LedgerAccounts;

/// <summary>
/// Zugriff auf Buchungskonten. Implementierungen liefern nur Konten des aktuellen
/// Mandanten, die nicht gelöscht sind.
/// </summary>
public interface ILedgerAccountRepository : IRepository<LedgerAccount, LedgerAccountId>
{
    /// <summary>Alle nicht gelöschten Buchungskonten des Mandanten.</summary>
    Task<IReadOnlyList<LedgerAccount>> ListAsync(CancellationToken cancellationToken = default);
}
