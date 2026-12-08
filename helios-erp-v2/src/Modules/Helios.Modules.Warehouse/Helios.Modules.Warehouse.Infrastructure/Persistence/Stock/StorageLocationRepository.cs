using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

internal sealed class StorageLocationRepository(WarehouseDbContext context) : IStorageLocationRepository
{
    /// <summary>Höchstens so viele Container oder Liftvans je Seite.</summary>
    public const int MaxPageSize = 500;

    private DbSet<StorageLocation> Locations => context.Set<StorageLocation>();

    public Task<StorageLocation?> GetAsync(StorageLocationId id, CancellationToken ct = default) =>
        Locations.FirstOrDefaultAsync(location => location.Id == id, ct);

    public async Task<IReadOnlyList<StorageLocation>> ListAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<StorageLocation>(ids.Count);
        foreach (var chunk in StockModelBuilding.InChunks(ids))
        {
            result.AddRange(await Locations
                .Where(location => chunk.Contains(location.Id))
                .ToListAsync(ct)
                .ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyList<StorageLocation>> ListStructureAsync(CancellationToken ct = default)
    {
        var rows = await Locations
            .AsNoTracking()
            .OrderBy(location => location.Id)
            .Take(StockModelBuilding.MaxStructureRows + 1)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return rows.Count <= StockModelBuilding.MaxStructureRows
            ? rows
            : throw new InvalidOperationException($"Das Lager hat mehr als {StockModelBuilding.MaxStructureRows} Orte.");
    }

    public async Task<IReadOnlyList<StorageLocation>> ListChildrenAsync(StorageLocationId parentId, CancellationToken ct = default)
    {
        var rows = await ChildrenQuery(Locations, parentId).ToListAsync(ct).ConfigureAwait(false);
        return rows.Count <= StockModelBuilding.MaxStructureRows
            ? SortByLabel(rows)
            : throw new InvalidOperationException($"Der Ort hat mehr als {StockModelBuilding.MaxStructureRows} direkte Kinder.");
    }

    /// <summary>
    /// Die direkten Kinder ohne Verfolgung über den Index <c>(tenant_id, parent_id)</c>; eine Zeile mehr
    /// als erlaubt zeigt die Überschreitung.
    /// </summary>
    internal static IQueryable<StorageLocation> ChildrenQuery(IQueryable<StorageLocation> locations, StorageLocationId parentId)
    {
        var parent = (StorageLocationId?)parentId;
        return locations
            .AsNoTracking()
            .Where(location => location.ParentId == parent)
            .OrderBy(location => location.Id)
            .Take(StockModelBuilding.MaxStructureRows + 1);
    }

    /// <summary>
    /// R-L09: nach Bezeichnung wie im Baum (Fach mit Zusatz, Container und Liftvan mit Nummer; de-CH,
    /// ohne Gross/Klein), bei gleicher Bezeichnung nach Id. Die Bezeichnung entsteht erst aus Art,
    /// Name und Nummer, deshalb sortiert der Speicher sie nicht.
    /// </summary>
    internal static List<StorageLocation> SortByLabel(IEnumerable<StorageLocation> locations) =>
    [
        .. locations
            .OrderBy(location => LocationRules.Label(location.Kind, location.Name, location.Number, location.IsBonded, location.IsFreeZone), LocationRules.LabelOrder)
            .ThenBy(location => location.Id.Value),
    ];

    public async Task<(IReadOnlyList<StorageLocation> Items, int Total)> ListContainersAsync(
        StorageLocationKind kind,
        string? search,
        int skip,
        int take,
        CancellationToken ct = default)
    {
        if (kind is not (StorageLocationKind.Container or StorageLocationKind.Liftvan))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Nur Container und Liftvans werden so gelistet.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, MaxPageSize);

        var query = ContainersQuery(Locations.AsNoTracking(), kind, search);
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query
            .OrderBy(location => location.Number)
            .ThenBy(location => location.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return (items, total);
    }

    public Task<StorageLocation?> FindByLegacyMappingIdAsync(int legacyMappingId, CancellationToken ct = default)
    {
        var tenantId = context.CurrentTenantId;
        return Locations
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(location => location.TenantId == tenantId && location.LegacyMappingId == legacyMappingId, ct);
    }

    public void Add(StorageLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        Locations.Add(location);
    }

    public void Update(StorageLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (context.Entry(location).State == EntityState.Detached)
        {
            Locations.Update(location);
        }
    }

    public void Touch(StorageLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        var entry = context.Entry(location);
        if (entry.State == EntityState.Detached)
        {
            Locations.Update(location);
        }
        else if (entry.State == EntityState.Unchanged)
        {
            entry.State = EntityState.Modified;
        }
    }

    public void Remove(StorageLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        // Der Speicher-Interceptor löscht weich; die Freigaben bleiben an der gelöschten Zeile.
        Locations.Remove(location);
    }

    /// <summary>Container oder Liftvans einer Art, gesucht in Nummer und Bezeichnung (Parameter, Index <c>(tenant_id, kind)</c>).</summary>
    internal static IQueryable<StorageLocation> ContainersQuery(IQueryable<StorageLocation> locations, StorageLocationKind kind, string? search)
    {
        var query = locations.Where(location => location.Kind == kind);
        var term = (search ?? string.Empty).Trim();
        if (term.Length == 0)
        {
            return query;
        }

        var pattern = "%" + EscapeLike(term) + "%";
        return query.Where(location =>
            EF.Functions.ILike(location.Number, pattern, "\\") || EF.Functions.ILike(location.Name, pattern, "\\"));
    }

    internal static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}

/// <summary>Lädt den Baum mit einer Abfrage (Arten 1 bis 6 ohne gelöschte, mit Freigaben).</summary>
internal sealed class WarehouseTreeReader(WarehouseDbContext context) : IWarehouseTreeReader
{
    public async Task<LocationTree> LoadAsync(CancellationToken ct = default)
    {
        var rows = await Query(context).ToListAsync(ct).ConfigureAwait(false);
        if (rows.Count > StockModelBuilding.MaxStructureRows)
        {
            throw new InvalidOperationException($"Das Lager hat mehr als {StockModelBuilding.MaxStructureRows} Orte.");
        }

        return new LocationTree(rows);
    }

    /// <summary>Die eine Abfrage: Orte mit den Bereichen ihrer Freigaben; eine Zeile mehr als erlaubt zeigt die Überschreitung.</summary>
    internal static IQueryable<LocationNode> Query(WarehouseDbContext context) =>
        context.Set<StorageLocation>()
            .AsNoTracking()
            .IgnoreAutoIncludes()
            .OrderBy(location => location.Id)
            .Take(StockModelBuilding.MaxStructureRows + 1)
            .Select(location => new LocationNode(
                location.Id,
                location.ParentId,
                location.Kind,
                location.Name,
                location.Number,
                location.IsBonded,
                location.IsFreeZone,
                location.IsCheckedIn,
                location.DepartmentId,
                location.Shares.Select(share => share.DepartmentId).ToList(),
                location.Version));
}
