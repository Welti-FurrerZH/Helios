using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Tests.Structure;

namespace Helios.Modules.Warehouse.Tests.Wms.Locations;

/// <summary>Platzcodes aus dem Speicher der Lagerstruktur (wie die Infrastruktur, über <see cref="WmsLocationCodeBuilder"/>).</summary>
internal sealed class FakeLocationCodes(FakeLocationStore store) : IWmsLocationCodes
{
    public int Calls { get; private set; }

    public Task<IReadOnlyDictionary<Guid, WmsLocationCodeInfo>> GetAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken cancellationToken)
    {
        Calls++;
        if (locationIds.Count > WmsLocationLimits.ChunkSize)
        {
            throw new ArgumentOutOfRangeException(nameof(locationIds), "Höchstens 500 Orte je Aufruf.");
        }

        var rows = Rows();
        var result = new Dictionary<Guid, WmsLocationCodeInfo>();
        foreach (var id in locationIds.Distinct())
        {
            if (WmsLocationCodeBuilder.Build(rows, StorageLocationId.From(id)) is { } info)
            {
                result[id] = info;
            }
        }

        return Task.FromResult<IReadOnlyDictionary<Guid, WmsLocationCodeInfo>>(result);
    }

    public async Task<IReadOnlyList<WmsLocationCodeInfo>> ListBinsUnderAsync(Guid locationId, int maxRows, CancellationToken cancellationToken)
    {
        var tree = await store.LoadAsync(cancellationToken);
        var root = StorageLocationId.From(locationId);
        var ids = tree.DescendantsOf(root).Append(root)
            .Select(tree.Find)
            .Where(node => node is { Kind: StorageLocationKind.Bin })
            .Select(node => node!.Id.Value)
            .Take(maxRows + 1)
            .ToList();
        var result = new List<WmsLocationCodeInfo>();
        foreach (var chunk in ids.Chunk(WmsLocationLimits.ChunkSize))
        {
            result.AddRange((await GetAsync(chunk, cancellationToken)).Values);
        }

        return result;
    }

    private Dictionary<StorageLocationId, WmsLocationRow> Rows() =>
        store.All.ToDictionary(
            location => location.Id,
            location => new WmsLocationRow(
                location.Id,
                location.ParentId,
                location.Kind,
                location.Name,
                location.Number,
                location.Abbreviation,
                location.IsWmsWarehouse,
                location.IsDeleted));
}

/// <summary>Orte mit Seriennummern (Menge von Hand).</summary>
internal sealed class FakeLocationUsage : IWmsLocationUsage
{
    public HashSet<StorageLocationId> WithSerials { get; } = [];

    public Task<IReadOnlySet<StorageLocationId>> LocationsWithSerialsAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken cancellationToken)
    {
        if (locationIds.Count > WmsLocationLimits.ChunkSize)
        {
            throw new ArgumentOutOfRangeException(nameof(locationIds), "Höchstens 500 Orte je Aufruf.");
        }

        return Task.FromResult<IReadOnlySet<StorageLocationId>>(locationIds.Where(WithSerials.Contains).ToHashSet());
    }
}

/// <summary>Eine WMS-Kette mit Kürzeln: Lagerhaus «H1» → Geschoss «00» → Regal «R01» → Fach «01-00».</summary>
internal static class WmsChains
{
    public static (StorageLocation Warehouse, StorageLocation Floor, StorageLocation Rack, StorageLocation Bin) Coded(
        StructureFixture structure,
        string warehouse = "H1",
        Guid? department = null)
    {
        var chain = structure.Chain("Lager " + warehouse, department ?? StructureFixture.DepartmentA);
        chain.Warehouse.SetWmsAttributes(warehouse, null, null, null, null, true);
        chain.Floor.SetWmsAttributes("00", null, null, null, null);
        chain.Rack.SetWmsAttributes("R01", null, null, null, 12);
        chain.Bin.SetWmsAttributes("01-00", 120m, 80m, 180m, null);
        return chain;
    }

    public static StorageLocation Bin(StructureFixture structure, StorageLocation rack, string abbreviation)
    {
        var bin = structure.Child(rack, StorageLocationKind.Bin, abbreviation, shareDepartment: StructureFixture.DepartmentA);
        bin.SetWmsAttributes(abbreviation, null, null, null, null);
        return bin;
    }
}
