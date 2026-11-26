using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Customer.Infrastructure.Persistence.Groups;

/// <summary>
/// Datenzugriff auf Kundengruppen. Mandanten- und Löschfilter sind im Modell hinterlegt
/// und gelten für jede Abfrage.
/// </summary>
internal sealed class CustomerGroupRepository(
    CustomerDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ICustomerGroupRepository
{
    private DbSet<CustomerGroup> Groups => context.Set<CustomerGroup>();

    public Task<CustomerGroup?> GetByIdAsync(CustomerGroupId id, CancellationToken cancellationToken = default) =>
        Groups.FirstOrDefaultAsync(group => group.Id == id, cancellationToken);

    public async Task AddAsync(CustomerGroup entity, CancellationToken cancellationToken = default) =>
        await Groups.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Gruppen werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(CustomerGroup entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Groups.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(CustomerGroup entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(CustomerGroupId id, CancellationToken cancellationToken = default) =>
        Groups.AnyAsync(group => group.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CustomerGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        await Groups.ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Der Abfragefilter beschränkt bereits auf die Firma und auf nicht gelöschte Zeilen.</summary>
    public Task<int> CountCustomersAsync(CustomerGroupId id, CancellationToken cancellationToken = default) =>
        context.Set<CustomerEntry>().CountAsync(customer => customer.GroupId == id, cancellationToken);
}
