using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Finance.Infrastructure.Persistence;

/// <summary>
/// Datenzugriff auf Währungen. Mandanten- und Löschfilter sowie das Mitladen der
/// Kursperioden sind im Modell hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class CurrencyDefinitionRepository(
    FinanceDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ICurrencyDefinitionRepository
{
    public Task<CurrencyDefinition?> GetByIdAsync(CurrencyDefinitionId id, CancellationToken cancellationToken = default) =>
        context.Currencies.FirstOrDefaultAsync(currency => currency.Id == id, cancellationToken);

    public async Task AddAsync(CurrencyDefinition entity, CancellationToken cancellationToken = default) =>
        await context.Currencies.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Währungen werden von EF Core verfolgt; geänderte Felder und neue Kursperioden
    /// erkennt es selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(CurrencyDefinition entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            context.Currencies.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(CurrencyDefinition entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(CurrencyDefinitionId id, CancellationToken cancellationToken = default) =>
        context.Currencies.AnyAsync(currency => currency.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CurrencyDefinition>> ListAsync(CancellationToken cancellationToken = default) =>
        await context.Currencies.ToListAsync(cancellationToken).ConfigureAwait(false);
}
