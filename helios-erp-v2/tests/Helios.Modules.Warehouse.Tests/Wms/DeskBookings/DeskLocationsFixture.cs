using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>
/// Baum der Tests: Lagerhaus «ZH» (WMS, Bereich A) mit Fächern ZH-1-A-01 und ZH-1-A-02, Lagerhaus «BS» (WMS, Bereich B)
/// mit Fach BS-1-A-01, Lagerhaus «LG» (ohne WMS, Bereich A) mit Fach LG-1-A-01, ein Container ausserhalb.
/// </summary>
internal sealed class DeskLocationsFixture
{
    public static readonly Guid DepartmentA = StructureFixture.DepartmentA;
    public static readonly Guid DepartmentB = StructureFixture.DepartmentB;

    private readonly List<LocationNode> _nodes = [];

    public DeskLocationsFixture()
    {
        Names.AddDepartment(DepartmentA, "Zürich");
        Names.AddDepartment(DepartmentB, "Basel");
        (WarehouseZh, RackZh, BinZh1) = Chain("ZH", DepartmentA, "01");
        BinZh2 = Add(RackZh, StorageLocationKind.Bin, "02");
        (WarehouseBs, _, BinBs) = Chain("BS", DepartmentB, "01");
        (WarehouseLg, _, BinLg) = Chain("LG", DepartmentA, "01");
        Container = Add(null, StorageLocationKind.Container, "C1", abbreviation: string.Empty);
        WmsWarehouses.AddRange([WarehouseZh, WarehouseBs]);

        Trees.LoadAsync(Arg.Any<CancellationToken>()).Returns(_ => new LocationTree(_nodes.ToList()));
        Admin.ListWmsWarehouseIdsAsync(Arg.Any<CancellationToken>()).Returns(_ => (IReadOnlyList<Guid>)WmsWarehouses.ToList());
        Codes.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var tree = new LocationTree(_nodes.ToList());
            return (IReadOnlyDictionary<Guid, WmsLocationCodeInfo>)call.Arg<IReadOnlyCollection<Guid>>()
                .Where(id => tree.Find(new StorageLocationId(id)) is not null && !Deleted.Contains(id))
                .ToDictionary(id => id, id => Info(tree, id));
        });
    }

    public FakeNames Names { get; } = new();

    public IWarehouseTreeReader Trees { get; } = Substitute.For<IWarehouseTreeReader>();

    public IWmsLocationAdmin Admin { get; } = Substitute.For<IWmsLocationAdmin>();

    public IWmsLocationCodes Codes { get; } = Substitute.For<IWmsLocationCodes>();

    public IWmsDeskReader Reader { get; } = Substitute.For<IWmsDeskReader>();

    /// <summary>Kürzel der Orte (Platzcode WR-33 nur, wenn alle vier Ebenen eines haben).</summary>

    public Dictionary<Guid, string> Abbreviations { get; } = [];

    public List<Guid> WmsWarehouses { get; } = [];

    public HashSet<Guid> Deleted { get; } = [];

    public Guid WarehouseZh { get; }

    public Guid RackZh { get; }

    public Guid BinZh1 { get; }

    public Guid BinZh2 { get; }

    public Guid WarehouseBs { get; }

    public Guid BinBs { get; }

    public Guid WarehouseLg { get; }

    public Guid BinLg { get; }

    public Guid Container { get; }

    /// <summary>Benutzer im Bereich A mit diesen Rechten.</summary>
    public ICurrentUser User(params string[] permissions) => StructureUsers.User(Names, DepartmentA, permissions);

    public WmsDeskLocations Locations(ICurrentUser user) => new(Trees, Names, user, Admin, Codes);

    /// <summary>Weiteres Fach unter dem Gestell von «ZH».</summary>
    public Guid AddBin(string abbreviation) => Add(RackZh, StorageLocationKind.Bin, abbreviation);

    private (Guid Warehouse, Guid Rack, Guid Bin) Chain(string warehouse, Guid department, string bin)
    {
        var warehouseId = Add(null, StorageLocationKind.Warehouse, warehouse, department);
        var floor = Add(warehouseId, StorageLocationKind.Floor, "1");
        var rack = Add(floor, StorageLocationKind.Rack, "A");
        return (warehouseId, rack, Add(rack, StorageLocationKind.Bin, bin));
    }

    private Guid Add(Guid? parent, StorageLocationKind kind, string name, Guid? department = null, string? abbreviation = null)
    {
        var id = Guid.CreateVersion7();
        _nodes.Add(new LocationNode(
            new StorageLocationId(id),
            parent is { } value ? new StorageLocationId(value) : null,
            kind,
            name,
            string.Empty,
            false,
            false,
            kind != StorageLocationKind.Container,
            department,
            [],
            1));
        var text = abbreviation ?? name;
        if (text.Length > 0)
        {
            Abbreviations[id] = text;
        }

        return id;
    }

    private WmsLocationCodeInfo Info(LocationTree tree, Guid id)
    {
        var node = tree.Find(new StorageLocationId(id))!;
        var warehouse = tree.WarehouseOf(node.Id);
        var code = node.Kind == StorageLocationKind.Bin ? CodeOf(tree, node) : string.Empty;
        return new WmsLocationCodeInfo(
            id,
            node.Kind,
            node.Name,
            Abbreviations.GetValueOrDefault(id, string.Empty),
            code,
            tree.PathOf(node.Id),
            warehouse?.Id.Value,
            warehouse is not null && WmsWarehouses.Contains(warehouse.Id.Value),
            false);
    }

    // Platzcode wie WL: Kürzel von Lagerhaus, Stockwerk, Gestell und Fach; fehlt eines, kein Code.
    private string CodeOf(LocationTree tree, LocationNode bin)
    {
        var parts = new List<string>();
        for (var node = bin; node is not null; node = node.ParentId is { } parent ? tree.Find(parent) : null)
        {
            if (!Abbreviations.TryGetValue(node.Id.Value, out var abbreviation))
            {
                return string.Empty;
            }

            parts.Insert(0, abbreviation);
        }

        return parts.Count == 4 ? WmsLocationCode.Format(parts[0], parts[1], parts[2], parts[3]) : string.Empty;
    }
}
