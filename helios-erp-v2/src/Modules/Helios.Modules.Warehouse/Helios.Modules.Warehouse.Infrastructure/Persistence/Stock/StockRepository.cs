using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

internal sealed class StockRepository(WarehouseDbContext context) : IStockRepository
{
    /// <summary>Höchstens so viele offene Nachmeldungen je Aufruf.</summary>
    public const int MaxPendingTake = 500;

    /// <summary>Höchstens so viele Bestandszeilen eines Artikels (heute einige hundert).</summary>
    public const int MaxBalancesPerItem = 10_000;

    /// <summary>Höchstens so viele Zeilen eines Vorgangs.</summary>
    public const int MaxBookingLines = 5_000;

    private DbSet<StockBalance> Balances => context.Set<StockBalance>();

    private DbSet<StockMovement> Movements => context.Set<StockMovement>();

    public async Task<IReadOnlyList<StockBalance>> ListAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        var result = new List<StockBalance>();
        foreach (var chunk in StockModelBuilding.InChunks(locationIds))
        {
            result.AddRange(await Balances
                .Where(balance => chunk.Contains(balance.LocationId))
                .ToListAsync(ct)
                .ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlySet<StorageLocationId>> LocationsWithStockAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        var result = new HashSet<StorageLocationId>();
        foreach (var chunk in StockModelBuilding.InChunks(locationIds))
        {
            result.UnionWith(await Balances
                .AsNoTracking()
                .Where(balance => chunk.Contains(balance.LocationId) && balance.Quantity != 0m)
                .Select(balance => balance.LocationId)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyList<StockBalance>> ListOfItemAsync(Guid itemId, CancellationToken ct = default) =>
        await Balances
            .Where(balance => balance.ItemId == itemId)
            .OrderBy(balance => balance.Id)
            .Take(MaxBalancesPerItem)
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<StockBalance>> ListOfItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var result = new List<StockBalance>();
        foreach (var chunk in StockModelBuilding.InChunks(itemIds))
        {
            result.AddRange(await Balances
                .AsNoTracking()
                .Where(balance => chunk.Contains(balance.ItemId))
                .ToListAsync(ct)
                .ConfigureAwait(false));
        }

        return result;
    }

    public Task<StockBalance?> FindAsync(StorageLocationId locationId, Guid itemId, CancellationToken ct = default) =>
        Balances.FirstOrDefaultAsync(balance => balance.LocationId == locationId && balance.ItemId == itemId, ct);

    public Task<bool> BookingExistsAsync(Guid bookingId, CancellationToken ct = default) =>
        Movements.AnyAsync(movement => movement.BookingId == bookingId, ct);

    public async Task<IReadOnlyList<StockMovement>> ListBookingAsync(Guid bookingId, CancellationToken ct = default) =>
        await Movements
            .AsNoTracking()
            .Where(movement => movement.BookingId == bookingId)
            .OrderBy(movement => movement.LineNumber)
            .Take(MaxBookingLines)
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<StockMovement>> ListPendingSyncAsync(int take, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, MaxPendingTake);
        return await Movements
            .Where(movement => movement.OrderSync == SyncState.Pending)
            .OrderBy(movement => movement.BookedAt)
            .ThenBy(movement => movement.Id)
            .Take(take)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public void Add(StockBalance balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        Balances.Add(balance);
    }

    public void Remove(StockBalance balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        if (!balance.IsEmpty)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.StockQuantityInvalid, "Nur ein leerer Bestand wird entfernt.");
        }

        Balances.Remove(balance);
    }

    public void Add(StockMovement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        Movements.Add(movement);
    }
}
