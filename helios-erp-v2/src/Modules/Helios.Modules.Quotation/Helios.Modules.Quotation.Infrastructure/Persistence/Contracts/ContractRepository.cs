using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Contracts;

/// <summary>
/// Datenzugriff auf Verträge. Mandanten- und Löschfilter sowie das Mitladen der nicht
/// gelöschten Textblöcke sind im Modell hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class ContractRepository(
    QuotationDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IContractRepository
{
    private DbSet<Contract> Contracts => context.Set<Contract>();

    /// <summary>Der Vertrag wird von EF Core verfolgt; geänderte Felder und neue Textblöcke erkennt es beim Speichern selbst.</summary>
    public Task<Contract?> GetByIdAsync(ContractId id, CancellationToken cancellationToken = default) =>
        Contracts.FirstOrDefaultAsync(contract => contract.Id == id, cancellationToken);

    public async Task AddAsync(Contract entity, CancellationToken cancellationToken = default) =>
        await Contracts.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(Contract entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Contracts.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt mit ihren Textblöcken als Historie erhalten.</summary>
    public void Remove(Contract entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(ContractId id, CancellationToken cancellationToken = default) =>
        Contracts.AnyAsync(contract => contract.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Contract>> ListAsync(CancellationToken cancellationToken = default) =>
        await Contracts
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
