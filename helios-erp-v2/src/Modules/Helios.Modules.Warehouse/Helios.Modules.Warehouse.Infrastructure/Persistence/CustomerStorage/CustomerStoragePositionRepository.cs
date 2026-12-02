using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;

/// <summary>
/// Datenzugriff auf die Zuordnungen Lagermiete-Position → Mietkonto-Zeile (Entwurf Kundenlager 8.2). Neue,
/// noch nicht gespeicherte Zuordnungen derselben Arbeitseinheit werden mitgefunden (R-KL-12 legt Zeile und
/// Zuordnung in einer Speicherung an).
/// </summary>
internal sealed class CustomerStoragePositionRepository(
    WarehouseDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ICustomerStoragePositionRepository
{
    private DbSet<CustomerStoragePosition> Positions => context.Set<CustomerStoragePosition>();

    public async Task<CustomerStoragePosition?> GetByIdAsync(CustomerStoragePositionId id, CancellationToken cancellationToken = default) =>
        LocalPosition(id) ?? await Positions.FirstOrDefaultAsync(position => position.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(CustomerStoragePosition entity, CancellationToken cancellationToken = default) =>
        await Positions.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(CustomerStoragePosition entity) => CustomerStorageModelBuilding.UpdateTracked(context, entity);

    /// <summary>Löschen ist ein Soft Delete.</summary>
    public void Remove(CustomerStoragePosition entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.MarkDeleted(clock.UtcNow, CustomerStorageModelBuilding.Actor(currentUser));
    }

    public async Task<bool> ExistsAsync(CustomerStoragePositionId id, CancellationToken cancellationToken = default) =>
        LocalPosition(id) is not null || await Positions.AnyAsync(position => position.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<CustomerStoragePosition>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        var result = new List<CustomerStoragePosition>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(orderIds.Where(id => id != Guid.Empty)))
        {
            var loaded = await ByOrdersQuery(Positions, chunk).ToListAsync(ct).ConfigureAwait(false);
            CustomerStorageModelBuilding.EnsureWithinLimit(loaded.Count, "Lagermiete-Positionen der Aufträge");
            result.AddRange(loaded);
            result.AddRange(Positions.Local.Where(position => chunk.Contains(position.OrderId)));
        }

        return Distinct(result);
    }

    public async Task<IReadOnlyList<CustomerStoragePosition>> ListByLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var result = new List<CustomerStoragePosition>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(lineIds.Where(id => !id.IsEmpty)))
        {
            var loaded = await ByLinesQuery(Positions, chunk).ToListAsync(ct).ConfigureAwait(false);
            CustomerStorageModelBuilding.EnsureWithinLimit(loaded.Count, "Lagermiete-Positionen der Zeilen");
            result.AddRange(loaded);
            result.AddRange(Positions.Local.Where(position => chunk.Contains(position.LineId)));
        }

        return Distinct(result);
    }

    /// <summary>Zuordnungen der Aufträge (Index <c>tenant_id, order_id</c>), begrenzt.</summary>
    internal static IQueryable<CustomerStoragePosition> ByOrdersQuery(IQueryable<CustomerStoragePosition> positions, Guid[] orderIds) =>
        positions
            .Where(position => orderIds.Contains(position.OrderId))
            .OrderBy(position => position.Id)
            .Take(CustomerStorageModelBuilding.MaxRowsPerQuery + 1);

    /// <summary>Zuordnungen der Zeilen (Index <c>line_id</c>), begrenzt.</summary>
    internal static IQueryable<CustomerStoragePosition> ByLinesQuery(IQueryable<CustomerStoragePosition> positions, RentAccountLineId[] lineIds) =>
        positions
            .Where(position => lineIds.Contains(position.LineId))
            .OrderBy(position => position.Id)
            .Take(CustomerStorageModelBuilding.MaxRowsPerQuery + 1);

    private CustomerStoragePosition? LocalPosition(CustomerStoragePositionId id) =>
        Positions.Local.FirstOrDefault(position => position.Id == id && !position.IsDeleted);

    private static List<CustomerStoragePosition> Distinct(IEnumerable<CustomerStoragePosition> positions) =>
        positions
            .Where(position => !position.IsDeleted)
            .DistinctBy(position => position.Id)
            .OrderBy(position => position.OrderId)
            .ThenBy(position => position.PositionId)
            .ToList();
}
