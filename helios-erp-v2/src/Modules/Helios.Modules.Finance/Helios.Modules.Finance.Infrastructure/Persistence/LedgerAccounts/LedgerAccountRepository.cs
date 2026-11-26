using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Finance.Infrastructure.Persistence.LedgerAccounts;

/// <summary>
/// Datenzugriff auf Buchungskonten. Mandanten- und Löschfilter sind im Modell hinterlegt
/// und gelten für jede Abfrage.
/// </summary>
internal sealed class LedgerAccountRepository(
    FinanceDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ILedgerAccountRepository
{
    private DbSet<LedgerAccount> Accounts => context.Set<LedgerAccount>();

    public Task<LedgerAccount?> GetByIdAsync(LedgerAccountId id, CancellationToken cancellationToken = default) =>
        Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken);

    public async Task AddAsync(LedgerAccount entity, CancellationToken cancellationToken = default) =>
        await Accounts.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Konten werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(LedgerAccount entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Accounts.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(LedgerAccount entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(LedgerAccountId id, CancellationToken cancellationToken = default) =>
        Accounts.AnyAsync(account => account.Id == id, cancellationToken);

    public async Task<IReadOnlyList<LedgerAccount>> ListAsync(CancellationToken cancellationToken = default) =>
        await Accounts.ToListAsync(cancellationToken).ConfigureAwait(false);
}
