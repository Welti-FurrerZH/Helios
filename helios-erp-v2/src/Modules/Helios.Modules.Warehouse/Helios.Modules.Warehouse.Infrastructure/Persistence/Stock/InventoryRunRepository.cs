using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

internal sealed class InventoryRunRepository(WarehouseDbContext context) : IInventoryRunRepository
{
    /// <summary>Höchstens so viele Läufe je Seite.</summary>
    public const int MaxPageSize = 500;

    private DbSet<InventoryRun> Runs => context.Set<InventoryRun>();

    public Task<InventoryRun?> GetAsync(InventoryRunId id, CancellationToken ct = default) =>
        Runs
            .Include(run => run.Counts)
            .Include(run => run.Lines)
            .AsSplitQuery()
            .FirstOrDefaultAsync(run => run.Id == id, ct);

    public async Task<(IReadOnlyList<InventoryRun> Items, int Total)> SearchAsync(InventorySearch criteria, int skip, int take, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, MaxPageSize);

        var query = SearchQuery(Runs.AsNoTracking(), criteria);
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query
            .OrderBy(run => run.Name)
            .ThenBy(run => run.Number)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return (items, total);
    }

    /// <summary>Suche der Läufe (R-L46); Bereich über den Index <c>(tenant_id, department_id)</c>.</summary>
    internal static IQueryable<InventoryRun> SearchQuery(IQueryable<InventoryRun> runs, InventorySearch criteria)
    {
        var query = runs;
        if (criteria.DepartmentId is { } departmentId)
        {
            query = query.Where(run => run.DepartmentId == departmentId);
        }

        var name = (criteria.Name ?? string.Empty).Trim();
        if (name.Length > 0)
        {
            // Parameter statt eingesetztem Text (im Original brach ein Hochkomma die Suche, F-L21).
            var pattern = "%" + StorageLocationRepository.EscapeLike(name) + "%";
            query = query.Where(run => EF.Functions.ILike(run.Name, pattern, "\\"));
        }

        if (criteria.Date is { } date)
        {
            query = query.Where(run => run.InventoryDate == date);
        }

        if (criteria.Status is { } status)
        {
            query = query.Where(run => run.Status == status);
        }

        return query;
    }

    public Task<InventoryRun?> FindByLegacyIdAsync(int legacyId, CancellationToken ct = default)
    {
        var tenantId = context.CurrentTenantId;
        return Runs
            .IgnoreQueryFilters()
            .Include(run => run.Counts)
            .Include(run => run.Lines)
            .AsSplitQuery()
            .FirstOrDefaultAsync(run => run.TenantId == tenantId && run.LegacyId == legacyId, ct);
    }

    public void Add(InventoryRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        Runs.Add(run);
    }

    public void Update(InventoryRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (context.Entry(run).State == EntityState.Detached)
        {
            Runs.Update(run);
        }
    }

    public void Touch(InventoryRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var entry = context.Entry(run);
        if (entry.State == EntityState.Detached)
        {
            Runs.Update(run);
        }
        else if (entry.State == EntityState.Unchanged)
        {
            entry.State = EntityState.Modified;
        }
    }
}

internal sealed class LocationOccupancyRepository(WarehouseDbContext context) : ILocationOccupancyRepository
{
    /// <summary>Höchstens so viele Belegungen eines Orts.</summary>
    public const int MaxPerLocation = 10_000;

    private DbSet<LocationOccupancy> Occupancies => context.Set<LocationOccupancy>();

    public async Task<IReadOnlyList<LocationOccupancy>> ListAtAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<LocationOccupancy>();
        foreach (var chunk in StockModelBuilding.InChunks(ids))
        {
            result.AddRange(await Occupancies
                .AsNoTracking()
                .Where(occupancy => chunk.Contains(occupancy.LocationId))
                .ToListAsync(ct)
                .ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlySet<StorageLocationId>> OccupiedAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new HashSet<StorageLocationId>();
        foreach (var chunk in StockModelBuilding.InChunks(ids))
        {
            result.UnionWith(await Occupancies
                .Where(occupancy => chunk.Contains(occupancy.LocationId))
                .Select(occupancy => occupancy.LocationId)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false));
        }

        return result;
    }

    public async Task ReplaceAsync(StorageLocationId locationId, IReadOnlyList<LocationOccupancy> entries, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Any(entry => entry.LocationId != locationId))
        {
            throw new ArgumentException("Alle Belegungen gehören zum ersetzten Ort.", nameof(entries));
        }

        EnsureWithinLimit(entries.Count, locationId);
        var existing = await AtLocationQuery(Occupancies, locationId).ToListAsync(ct).ConfigureAwait(false);
        EnsureWithinLimit(existing.Count, locationId);
        Apply(locationId, existing, entries);
    }

    /// <summary>Die gespeicherten Belegungen des Orts (verfolgt, Index <c>location_id</c>); eine Zeile mehr als erlaubt zeigt die Überschreitung.</summary>
    internal static IQueryable<LocationOccupancy> AtLocationQuery(IQueryable<LocationOccupancy> occupancies, StorageLocationId locationId) =>
        occupancies
            .Where(occupancy => occupancy.LocationId == locationId)
            .OrderBy(occupancy => occupancy.Id)
            .Take(MaxPerLocation + 1);

    /// <summary>Mehr Belegungen eines Orts als erlaubt scheitern, statt still alte Zeilen stehen zu lassen.</summary>
    internal static void EnsureWithinLimit(int count, StorageLocationId locationId)
    {
        if (count > MaxPerLocation)
        {
            throw new InvalidOperationException($"Der Ort {locationId.Value} hätte mehr als {MaxPerLocation} Belegungen.");
        }
    }

    /// <summary>
    /// Entfernt die gespeicherten Belegungen des Orts und die in dieser Speicherung schon hinzugefügten
    /// (ein zweiter Aufruf für denselben Ort ersetzt den ersten, statt ihn zu verdoppeln), dann fügt er
    /// die neuen hinzu.
    /// </summary>
    internal void Apply(StorageLocationId locationId, IReadOnlyList<LocationOccupancy> existing, IReadOnlyList<LocationOccupancy> entries)
    {
        var pending = context.ChangeTracker
            .Entries<LocationOccupancy>()
            .Where(entry => entry.State == EntityState.Added && entry.Entity.LocationId == locationId)
            .Select(entry => entry.Entity)
            .ToList();

        // Eine hinzugefügte, noch nicht gespeicherte Zeile wird beim Entfernen nur losgelöst.
        Occupancies.RemoveRange(pending);
        Occupancies.RemoveRange(existing);
        Occupancies.AddRange(entries);
    }
}
