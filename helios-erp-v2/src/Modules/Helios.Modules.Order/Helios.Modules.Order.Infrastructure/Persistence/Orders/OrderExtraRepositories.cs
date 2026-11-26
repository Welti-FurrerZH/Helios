using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>
/// Datenzugriff auf Verkehrsträger. Mandanten- und Löschfilter sowie das Mitladen der
/// Kalkulationszeilen sind im Modell hinterlegt.
/// </summary>
internal sealed class OrderCarrierRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderCarrierRepository
{
    private DbSet<OrderCarrier> Carriers => context.Set<OrderCarrier>();

    public Task<OrderCarrier?> GetByIdAsync(OrderCarrierId id, CancellationToken cancellationToken = default) =>
        Carriers.FirstOrDefaultAsync(carrier => carrier.Id == id, cancellationToken);

    public async Task AddAsync(OrderCarrier entity, CancellationToken cancellationToken = default) =>
        await Carriers.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderCarrier entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Carriers.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete; die Kalkulationszeilen bleiben mit dem Verkehrsträger als Historie erhalten.</summary>
    public void Remove(OrderCarrier entity) => entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));

    public Task<bool> ExistsAsync(OrderCarrierId id, CancellationToken cancellationToken = default) =>
        Carriers.AnyAsync(carrier => carrier.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrderCarrier>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        await Carriers
            .Where(carrier => carrier.OrderId == orderId)
            .OrderBy(carrier => carrier.SortOrder)
            .ThenBy(carrier => carrier.LegacyId ?? int.MaxValue)
            .ThenBy(carrier => carrier.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}

/// <summary>
/// Datenzugriff auf Schadenfälle. Mandanten- und Löschfilter sowie das Mitladen des Journals sind im
/// Modell hinterlegt.
/// </summary>
internal sealed class OrderClaimRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderClaimRepository
{
    private DbSet<OrderClaim> Claims => context.Set<OrderClaim>();

    public Task<OrderClaim?> GetByIdAsync(OrderClaimId id, CancellationToken cancellationToken = default) =>
        Claims.FirstOrDefaultAsync(claim => claim.Id == id, cancellationToken);

    public async Task AddAsync(OrderClaim entity, CancellationToken cancellationToken = default) =>
        await Claims.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderClaim entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Claims.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete; das Journal bleibt mit dem Schadenfall als Historie erhalten.</summary>
    public void Remove(OrderClaim entity) => entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));

    public Task<bool> ExistsAsync(OrderClaimId id, CancellationToken cancellationToken = default) =>
        Claims.AnyAsync(claim => claim.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrderClaim>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        await Claims
            .Where(claim => claim.OrderId == orderId)
            .OrderBy(claim => claim.LegacyId ?? int.MaxValue)
            .ThenBy(claim => claim.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}

/// <summary>Datenzugriff auf die Summen der Aufträge. Mandanten- und Löschfilter sind im Modell hinterlegt.</summary>
internal sealed class OrderTotalsRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderTotalsRepository
{
    private DbSet<OrderTotals> Totals => context.Set<OrderTotals>();

    public Task<OrderTotals?> GetByIdAsync(OrderEntryId id, CancellationToken cancellationToken = default) =>
        Totals.FirstOrDefaultAsync(totals => totals.Id == id, cancellationToken);

    public async Task AddAsync(OrderTotals entity, CancellationToken cancellationToken = default) =>
        await Totals.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderTotals entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Totals.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete, zusammen mit dem Auftrag.</summary>
    public void Remove(OrderTotals entity) => entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));

    public Task<bool> ExistsAsync(OrderEntryId id, CancellationToken cancellationToken = default) =>
        Totals.AnyAsync(totals => totals.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrderTotals>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var wanted = orderIds.Distinct().ToList();
        return await Totals.AsNoTracking()
            .Where(totals => wanted.Contains(totals.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
