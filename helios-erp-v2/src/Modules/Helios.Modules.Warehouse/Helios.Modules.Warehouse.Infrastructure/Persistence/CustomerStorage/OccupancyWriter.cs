using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rental;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;

/// <summary>
/// R-KL-19: Belegung der Orte nach dem aktuellen Stand der Güter derselben Arbeitseinheit
/// (<see cref="ICustomerGoodRepository.ListStoredAtAsync"/>) und den Angaben ihrer Lagermiete-Zeilen (verfolgte
/// Zeilen nach ihrem Stand, sonst gelesen ohne Verfolgung und ohne Journal). Speichert nicht.
/// </summary>
internal sealed class OccupancyWriter(
    WarehouseDbContext context,
    ICustomerGoodRepository goods,
    ILocationOccupancyRepository occupancies) : IOccupancyWriter
{
    public async Task ReplaceAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        var ids = locationIds.Where(id => !id.IsEmpty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var stored = await goods.ListStoredAtAsync(ids, ct).ConfigureAwait(false);
        var lineIds = stored
            .Where(good => good.RentAccountLineId is not null)
            .Select(good => good.RentAccountLineId!.Value)
            .Distinct()
            .ToList();
        var facts = await LineFactsAsync(lineIds, ct).ConfigureAwait(false);

        foreach (var locationId in ids)
        {
            await occupancies.ReplaceAsync(locationId, Build(locationId, stored, facts), ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Je Gut am Ort eine Belegung: Kunde, Auftrag, Auftrags-Nr. und Artikel der Zeile, Menge = Bestand (ab 0),
    /// Quelle 2, alter Schlüssel des Guts; nach Etiketten-Nr. und Nr.
    /// </summary>
    internal static IReadOnlyList<LocationOccupancy> Build(
        StorageLocationId locationId,
        IEnumerable<CustomerGood> stored,
        IReadOnlyDictionary<RentAccountLineId, StorageLineFacts> facts)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(facts);
        return stored
            .Where(good => !good.IsDeleted && good.LocationId == locationId)
            .DistinctBy(good => good.Id)
            .OrderBy(good => good.LabelNumber ?? int.MaxValue)
            .ThenBy(good => good.UniqueNumber)
            .Select(good =>
            {
                var line = good.RentAccountLineId is { } lineId && facts.TryGetValue(lineId, out var found) ? found : null;
                return LocationOccupancy.Create(
                    Guid.CreateVersion7(),
                    locationId,
                    good.CustomerId,
                    line?.OrderId,
                    line?.OrderNumber,
                    line?.ItemId,
                    Math.Max(0m, good.Balance),
                    LocationOccupancy.SourceCustomerStorage,
                    good.LegacyId);
            })
            .ToList();
    }

    /// <summary>Angaben der Zeilen (Index Primärschlüssel), ohne Verfolgung und ohne Journal.</summary>
    internal static IQueryable<StorageLineFacts> LineFactsQuery(IQueryable<RentAccountLine> lines, RentAccountLineId[] lineIds) =>
        lines
            .AsNoTracking()
            .Where(line => lineIds.Contains(line.Id))
            .Select(line => new StorageLineFacts(line.Id, line.OrderId, line.OrderNumber, line.ItemId));

    private async Task<Dictionary<RentAccountLineId, StorageLineFacts>> LineFactsAsync(IReadOnlyList<RentAccountLineId> lineIds, CancellationToken ct)
    {
        var result = new Dictionary<RentAccountLineId, StorageLineFacts>();
        if (lineIds.Count == 0)
        {
            return result;
        }

        var wanted = lineIds.ToHashSet();
        foreach (var line in context.Set<RentAccountLine>().Local.Where(line => wanted.Contains(line.Id) && !line.IsDeleted))
        {
            result[line.Id] = new StorageLineFacts(line.Id, line.OrderId, line.OrderNumber, line.ItemId);
        }

        var missing = lineIds.Where(id => !result.ContainsKey(id)).ToList();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(missing))
        {
            var rows = await LineFactsQuery(context.Set<RentAccountLine>(), chunk).ToListAsync(ct).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result.TryAdd(row.LineId, row);
            }
        }

        return result;
    }
}

/// <summary>Angaben einer Lagermiete-Zeile für die Belegung.</summary>
/// <param name="LineId">Zeile.</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="OrderNumber">Auftrags-Nr.</param>
/// <param name="ItemId">Artikel.</param>
internal sealed record StorageLineFacts(RentAccountLineId LineId, Guid OrderId, int OrderNumber, Guid ItemId);
