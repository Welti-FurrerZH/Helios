using Helios.Modules.Finance.Domain.Banks;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Finance.Infrastructure.Persistence.Banks;

/// <summary>
/// Datenzugriff auf Bankverbindungen. Mandanten- und Löschfilter sind im Modell hinterlegt
/// und gelten für jede Abfrage.
/// </summary>
internal sealed class BankRepository(
    FinanceDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IBankRepository
{
    private DbSet<Bank> Banks => context.Set<Bank>();

    public Task<Bank?> GetByIdAsync(BankId id, CancellationToken cancellationToken = default) =>
        Banks.FirstOrDefaultAsync(bank => bank.Id == id, cancellationToken);

    public async Task AddAsync(Bank entity, CancellationToken cancellationToken = default) =>
        await Banks.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Banken werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(Bank entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Banks.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(Bank entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(BankId id, CancellationToken cancellationToken = default) =>
        Banks.AnyAsync(bank => bank.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Bank>> ListAsync(CancellationToken cancellationToken = default) =>
        await Banks.ToListAsync(cancellationToken).ConfigureAwait(false);
}
