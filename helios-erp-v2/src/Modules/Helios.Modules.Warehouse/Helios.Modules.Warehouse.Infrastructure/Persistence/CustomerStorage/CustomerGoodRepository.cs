using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;

/// <summary>
/// Datenzugriff auf die Güter (Entwurf Kundenlager 8.2). Mandanten- und Löschfilter sind im Modell hinterlegt.
/// Jede Abfrage ist durch Ids begrenzt (Blöcke zu 200) und läuft über einen Index
/// (<see cref="CustomerGoodConfiguration"/>).
/// </summary>
/// <remarks>
/// Abfragen nach Zustand liefern die verfolgten Instanzen und prüfen sie nach ihrem aktuellen Stand; neue und
/// geänderte, noch nicht gespeicherte Güter derselben Arbeitseinheit werden mitgefunden (ein «Speichern» lagert
/// mehrere Güter in einem Befehl ein, um und aus).
/// </remarks>
internal sealed class CustomerGoodRepository(
    WarehouseDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ICustomerGoodRepository
{
    private DbSet<CustomerGood> Goods => context.Set<CustomerGood>();

    public async Task<CustomerGood?> GetByIdAsync(CustomerGoodId id, CancellationToken cancellationToken = default) =>
        LocalGood(id) ?? await Goods.FirstOrDefaultAsync(good => good.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(CustomerGood entity, CancellationToken cancellationToken = default) =>
        await Goods.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(CustomerGood entity) => CustomerStorageModelBuilding.UpdateTracked(context, entity);

    /// <summary>
    /// Löschen ist ein Soft Delete; ob es erlaubt ist, prüft der Befehl vorher mit <see cref="CustomerGood.EnsureDeletable"/>
    /// (und schreibt deren Auslagerung ins Journal und in die Belegung).
    /// </summary>
    public void Remove(CustomerGood entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.MarkDeleted(clock.UtcNow, CustomerStorageModelBuilding.Actor(currentUser));
    }

    public async Task<bool> ExistsAsync(CustomerGoodId id, CancellationToken cancellationToken = default) =>
        LocalGood(id) is not null || await Goods.AnyAsync(good => good.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<CustomerGood>> FindManyAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<CustomerGood>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(ids.Where(id => !id.IsEmpty)))
        {
            var loaded = await Goods.Where(good => chunk.Contains(good.Id)).ToListAsync(ct).ConfigureAwait(false);
            result.AddRange(Merge(loaded, good => chunk.Contains(good.Id)));
        }

        return Distinct(result, _ => true);
    }

    public async Task<IReadOnlyList<CustomerGood>> ListStoredByLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var result = new List<CustomerGood>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(lineIds.Where(id => !id.IsEmpty)))
        {
            var keys = chunk.Select(id => (RentAccountLineId?)id).ToArray();
            var loaded = await StoredByLinesQuery(Goods, keys).ToListAsync(ct).ConfigureAwait(false);
            CustomerStorageModelBuilding.EnsureWithinLimit(loaded.Count, "Güter der Lagermiete-Zeilen");
            result.AddRange(Merge(loaded, good => good.RentAccountLineId is { } line && chunk.Contains(line)));
        }

        var wanted = lineIds.ToHashSet();
        return Distinct(result, good => good.IsStored && good.RentAccountLineId is { } line && wanted.Contains(line));
    }

    public async Task<IReadOnlyList<CustomerGood>> ListStoredAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        var result = new List<CustomerGood>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(locationIds.Where(id => !id.IsEmpty)))
        {
            var keys = chunk.Select(id => (StorageLocationId?)id).ToArray();
            var loaded = await StoredAtQuery(Goods, keys).ToListAsync(ct).ConfigureAwait(false);
            CustomerStorageModelBuilding.EnsureWithinLimit(loaded.Count, "Güter an den Lagerorten");
            result.AddRange(Merge(loaded, good => good.LocationId is { } location && chunk.Contains(location)));
        }

        var wanted = locationIds.ToHashSet();
        return Distinct(result, good => good.LocationId is { } location && wanted.Contains(location));
    }

    public async Task<bool> LabelInUseAsync(Guid customerId, int labelNumber, CustomerGoodId? except, CancellationToken ct = default)
    {
        var exceptId = except ?? CustomerGoodId.Empty;
        var tracked = Goods.Local.ToDictionary(good => good.Id);
        if (tracked.Values.Any(good =>
                !good.IsDeleted && good.Id != exceptId && good.CustomerId == customerId && good.LabelNumber == labelNumber))
        {
            return true;
        }

        // Gespeicherte Treffer zählen nur, wenn das Gut nicht verfolgt ist (sonst gilt sein aktueller Stand oben).
        // Höchstens «verfolgte + 1» Ids: so ist unter ihnen sicher ein nicht verfolgtes, falls es eines gibt.
        var stored = await LabelQuery(Goods, customerId, labelNumber, exceptId)
            .Take(tracked.Count + 1)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return stored.Exists(id => !tracked.ContainsKey(id));
    }

    /// <summary>Güter an Lager der Zeilen (Index <c>rent_account_line_id</c>), begrenzt.</summary>
    internal static IQueryable<CustomerGood> StoredByLinesQuery(IQueryable<CustomerGood> goods, RentAccountLineId?[] lineIds) =>
        goods
            .Where(good => lineIds.Contains(good.RentAccountLineId) && good.LocationId != null)
            .OrderBy(good => good.Id)
            .Take(CustomerStorageModelBuilding.MaxRowsPerQuery + 1);

    /// <summary>Güter an den Orten (Index <c>location_id</c>), begrenzt.</summary>
    internal static IQueryable<CustomerGood> StoredAtQuery(IQueryable<CustomerGood> goods, StorageLocationId?[] locationIds) =>
        goods
            .Where(good => locationIds.Contains(good.LocationId))
            .OrderBy(good => good.Id)
            .Take(CustomerStorageModelBuilding.MaxRowsPerQuery + 1);

    /// <summary>Ids der Güter des Kunden mit dieser Etiketten-Nr. (Index <c>tenant_id, customer_id, label_number</c>).</summary>
    internal static IQueryable<CustomerGoodId> LabelQuery(IQueryable<CustomerGood> goods, Guid customerId, int labelNumber, CustomerGoodId except) =>
        goods
            .Where(good => good.CustomerId == customerId && good.LabelNumber == labelNumber && good.Id != except)
            .OrderBy(good => good.Id)
            .Select(good => good.Id);

    private CustomerGood? LocalGood(CustomerGoodId id) =>
        Goods.Local.FirstOrDefault(good => good.Id == id && !good.IsDeleted);

    private List<CustomerGood> Merge(IEnumerable<CustomerGood> loaded, Func<CustomerGood, bool> localMatch)
    {
        var result = new Dictionary<CustomerGoodId, CustomerGood>();
        foreach (var good in loaded)
        {
            result[good.Id] = good;
        }

        foreach (var good in Goods.Local.Where(localMatch))
        {
            result.TryAdd(good.Id, good);
        }

        return [.. result.Values];
    }

    private static List<CustomerGood> Distinct(IEnumerable<CustomerGood> goods, Func<CustomerGood, bool> currentMatch) =>
        goods
            .Where(good => !good.IsDeleted && currentMatch(good))
            .DistinctBy(good => good.Id)
            .OrderBy(good => good.LabelNumber ?? int.MaxValue)
            .ThenBy(good => good.UniqueNumber)
            .ToList();
}
