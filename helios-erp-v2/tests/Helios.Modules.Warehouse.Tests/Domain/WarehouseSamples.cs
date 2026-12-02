using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Tests.Domain;

/// <summary>Erfundene Orte für die Tests des Lagerkerns.</summary>
internal static class WarehouseSamples
{
    public static readonly Guid DepartmentA = Guid.Parse("5a1c0b7e-1f00-4c1a-9e11-00000000000a");
    public static readonly Guid DepartmentB = Guid.Parse("5a1c0b7e-1f00-4c1a-9e11-00000000000b");

    public static StorageLocation NewWarehouse(string name = "Lager Nord", Guid? departmentId = null) =>
        StorageLocation.Create(
            StorageLocationId.New(),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = name, DepartmentId = departmentId ?? DepartmentA },
            null);

    public static StorageLocation Child(
        StorageLocation? parent,
        StorageLocationKind kind,
        string name,
        string number = "",
        bool isBonded = false,
        bool isFreeZone = false,
        decimal volume = 0m,
        Guid? creatorDepartmentId = null) =>
        StorageLocation.Create(
            StorageLocationId.New(),
            kind,
            parent,
            new StorageLocationData { Name = name, Number = number, IsBonded = isBonded, IsFreeZone = isFreeZone, VolumeM3 = volume },
            creatorDepartmentId);

    /// <summary>Lagerhaus → Stockwerk → Gestell → Fach.</summary>
    public static (StorageLocation Warehouse, StorageLocation Floor, StorageLocation Rack, StorageLocation Bin) Chain(Guid? departmentId = null)
    {
        var warehouse = NewWarehouse(departmentId: departmentId);
        var floor = Child(warehouse, StorageLocationKind.Floor, "EG");
        var rack = Child(floor, StorageLocationKind.Rack, "R1");
        var bin = Child(rack, StorageLocationKind.Bin, "F1", volume: 2.5m);
        return (warehouse, floor, rack, bin);
    }

    public static LocationNode Node(
        StorageLocationId id,
        StorageLocationId? parentId,
        StorageLocationKind kind,
        string name,
        string number = "",
        Guid? departmentId = null,
        bool isBonded = false,
        bool isFreeZone = false) =>
        new(id, parentId, kind, name, number, isBonded, isFreeZone, parentId is not null || kind == StorageLocationKind.Warehouse, departmentId, [], 1u);
}
