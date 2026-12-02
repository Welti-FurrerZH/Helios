using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;

/// <summary>
/// Datenzugriff auf die Mietkonten. Mandanten- und Löschfilter sind im Modell hinterlegt; noch nicht
/// gespeicherte Konten derselben Arbeitseinheit werden mitgefunden (eine Lagerbuchung legt ein Konto an und
/// bucht im selben Befehl weitere Bewegungen darauf).
/// </summary>
internal sealed class RentAccountRepository(
    WarehouseDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IRentAccountRepository
{
    private DbSet<RentAccount> Accounts => context.Set<RentAccount>();

    public async Task<RentAccount?> GetByIdAsync(RentAccountId id, CancellationToken cancellationToken = default) =>
        Accounts.Local.FirstOrDefault(account => account.Id == id && !account.IsDeleted)
        ?? await Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(RentAccount entity, CancellationToken cancellationToken = default) =>
        await Accounts.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(RentAccount entity) => RentalModelBuilding.UpdateTracked(context, entity);

    /// <summary>Löschen ist ein Soft Delete.</summary>
    public void Remove(RentAccount entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.MarkDeleted(clock.UtcNow, RentalModelBuilding.Actor(currentUser));
    }

    public async Task<bool> ExistsAsync(RentAccountId id, CancellationToken cancellationToken = default) =>
        Accounts.Local.Any(account => account.Id == id && !account.IsDeleted)
        || await Accounts.AnyAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<RentAccount?> FindAsync(Guid customerId, RentAccountKind kind, CancellationToken cancellationToken = default)
    {
        var local = Accounts.Local.FirstOrDefault(account => account.CustomerId == customerId && account.Kind == kind && !account.IsDeleted);
        if (local is not null)
        {
            return local;
        }

        // Index ux_rent_accounts_customer_kind (tenant_id, customer_id, kind).
        return await Accounts
            .Where(account => account.CustomerId == customerId && account.Kind == kind)
            .OrderBy(account => account.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RentAccount>> ListAsync(IReadOnlyCollection<RentAccountId> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new Dictionary<RentAccountId, RentAccount>();
        foreach (var chunk in RentalModelBuilding.InChunks(ids.Where(id => !id.IsEmpty)))
        {
            foreach (var account in Accounts.Local.Where(account => chunk.Contains(account.Id) && !account.IsDeleted))
            {
                result[account.Id] = account;
            }

            var missing = chunk.Where(id => !result.ContainsKey(id)).ToList();
            if (missing.Count == 0)
            {
                continue;
            }

            var loaded = await Accounts.Where(account => missing.Contains(account.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var account in loaded)
            {
                result[account.Id] = account;
            }
        }

        return [.. result.Values];
    }
}
