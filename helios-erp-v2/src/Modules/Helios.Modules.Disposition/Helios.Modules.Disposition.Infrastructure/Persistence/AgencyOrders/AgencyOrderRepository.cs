using Helios.Modules.Disposition.Domain.AgencyOrders;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Disposition.Infrastructure.Persistence.AgencyOrders;

/// <summary>
/// Datenzugriff auf die Agentur-Bestellungen. Mandanten- und Löschfilter sowie das Mitladen der
/// Arbeitspapiere sind im Modell hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class AgencyOrderRepository(DispositionDbContext context) : IAgencyOrderRepository
{
    private DbSet<AgencyOrder> Orders => context.Set<AgencyOrder>();

    public Task<AgencyOrder?> FindAsync(Guid agencyId, DateOnly date, Guid departmentId, CancellationToken cancellationToken) =>
        Orders.FirstOrDefaultAsync(
            order => order.AgencyId == agencyId && order.Date == date && order.DepartmentId == departmentId,
            cancellationToken);

    public async Task<IReadOnlyList<AgencyOrder>> ListByDayAsync(DateOnly date, Guid departmentId, CancellationToken cancellationToken) =>
        await Orders
            .AsNoTracking()
            .Where(order => order.Date == date && order.DepartmentId == departmentId)
            .OrderBy(order => order.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddAsync(AgencyOrder order, CancellationToken cancellationToken) =>
        await Orders.AddAsync(order, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Bestellungen werden von EF Core verfolgt; geänderte Felder sowie neue und entfernte
    /// Arbeitspapiere erkennt es selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(AgencyOrder order)
    {
        if (context.Entry(order).State == EntityState.Detached)
        {
            Orders.Update(order);
        }
    }
}
