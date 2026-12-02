using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Structure;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Tests.Structure;

/// <summary>Speicher, Ports und Handler der Lagerstruktur für einen Test.</summary>
internal sealed class StructureFixture
{
    public static readonly Guid DepartmentA = Guid.Parse("5a1c0b7e-1f00-4c1a-9e11-0000000000a1");
    public static readonly Guid DepartmentB = Guid.Parse("5a1c0b7e-1f00-4c1a-9e11-0000000000b2");

    public StructureFixture()
    {
        Names.AddDepartment(DepartmentA, "Zürich");
        Names.AddDepartment(DepartmentB, "Basel");
    }

    public FakeLocationStore Store { get; } = new();

    public FakeStock Stock { get; } = new();

    public FakeOccupancies Occupancies { get; } = new();

    public FakeNames Names { get; } = new();

    public FakeItems Items { get; } = new();

    public IWarehouseOrderGateway Orders { get; set; } = new UnavailableWarehouseOrderGateway();

    /// <summary>Nicht-Administrator mit allen Rechten der Maske im Bereich.</summary>
    public ICurrentUser Editor(Guid? department) => StructureUsers.User(Names, department, StructureUsers.Editor);

    /// <summary>Administrator; mit Bereich, wenn gegeben.</summary>
    public ICurrentUser Administrator(Guid? department = null) => StructureUsers.User(Names, department, StructureUsers.Administrator);

    /// <summary>Benutzer mit genau diesen Rechten im Bereich A.</summary>
    public ICurrentUser With(params string[] permissions) => StructureUsers.User(Names, DepartmentA, permissions);

    // ---- Orte ----------------------------------------------------------------------------------

    public StorageLocation Warehouse(string name, Guid department) =>
        Store.Put(StorageLocation.Create(
            StorageLocationId.New(),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = name, DepartmentId = department },
            null));

    public StorageLocation Child(
        StorageLocation? parent,
        StorageLocationKind kind,
        string name,
        string number = "",
        bool isBonded = false,
        bool isFreeZone = false,
        decimal volume = 0m,
        Guid? shareDepartment = null) =>
        Store.Put(StorageLocation.Create(
            StorageLocationId.New(),
            kind,
            parent,
            new StorageLocationData { Name = name, Number = number, IsBonded = isBonded, IsFreeZone = isFreeZone, VolumeM3 = volume },
            shareDepartment));

    /// <summary>Lagerhaus → Stockwerk «EG» → Gestell «R1» → Fach «F1».</summary>
    public (StorageLocation Warehouse, StorageLocation Floor, StorageLocation Rack, StorageLocation Bin) Chain(
        string warehouseName,
        Guid department,
        bool isBonded = false)
    {
        var warehouse = Warehouse(warehouseName, department);
        var floor = Child(warehouse, StorageLocationKind.Floor, "EG");
        var rack = Child(floor, StorageLocationKind.Rack, "R1");
        var bin = Child(rack, StorageLocationKind.Bin, "F1", isBonded: isBonded, volume: 2.5m, shareDepartment: department);
        return (warehouse, floor, rack, bin);
    }

    // ---- Handler -------------------------------------------------------------------------------

    public Task<Result<IReadOnlyList<LocationNodeDto>>> Tree(ICurrentUser user) =>
        new GetLocationTreeHandler(Store, Stock, Occupancies, Names, user).Handle(new GetLocationTree(), CancellationToken.None);

    public Task<Result<IReadOnlyList<ContentRowDto>>> Content(ICurrentUser user, StorageLocation location) =>
        new ListLocationContentHandler(Store, Stock, Occupancies, Items, Names, user).Handle(new ListLocationContent(location.Id.Value), CancellationToken.None);

    public Task<Result<LocationDetailDto>> Detail(ICurrentUser user, StorageLocation location) =>
        new GetLocationHandler(Store, Store, Stock, Occupancies, Names, user).Handle(new GetLocation(location.Id.Value), CancellationToken.None);

    public Task<Result<Helios.Shared.Application.Models.PagedResult<ContainerRowDto>>> Containers(
        ICurrentUser user,
        StorageLocationKind kind,
        string? search = null,
        int page = 1,
        int pageSize = 50) =>
        new ListContainersHandler(Store, Store, Names, user).Handle(new ListContainers(kind, search, page, pageSize), CancellationToken.None);

    public Task<Result<Guid>> Create(ICurrentUser user, StorageLocationKind kind, StorageLocation? parent, StorageLocationData data) =>
        new CreateLocationHandler(Store, Store, Names, user).Handle(new CreateLocation(kind, parent?.Id.Value, data), CancellationToken.None);

    public Task<Result> Update(ICurrentUser user, StorageLocation location, StorageLocationData data, uint? version = null) =>
        new UpdateLocationHandler(Store, Store, Stock, Occupancies, Names, user)
            .Handle(new UpdateLocation(location.Id.Value, version ?? location.Version, data), CancellationToken.None);

    public Task<Result> Rename(ICurrentUser user, StorageLocation location, string name) =>
        new RenameLocationHandler(Store, Store, Names, user).Handle(new RenameLocation(location.Id.Value, location.Version, name), CancellationToken.None);

    public Task<Result> Move(ICurrentUser user, StorageLocation location, StorageLocation? target) =>
        MoveById(user, location.Id.Value, location.Version, target?.Id.Value);

    public Task<Result> MoveById(ICurrentUser user, Guid id, uint version, Guid? target) =>
        new MoveLocationHandler(Store, Store, Names, user).Handle(new MoveLocation(id, version, target), CancellationToken.None);

    public Task<Result> Shares(ICurrentUser user, StorageLocation location, params Guid[] departments) =>
        new SetLocationSharesHandler(Store, Store, Names, user)
            .Handle(new SetLocationShares(location.Id.Value, location.Version, departments), CancellationToken.None);

    public Task<Result> Delete(ICurrentUser user, StorageLocation location) =>
        new DeleteLocationHandler(Store, Store, Stock, Occupancies, Names, user)
            .Handle(new DeleteLocation(location.Id.Value, location.Version), CancellationToken.None);

    public Task<Result<Helios.Shared.Application.Models.PagedResult<LocationOptionDto>>> Options(
        ICurrentUser user,
        IReadOnlyList<StorageLocationKind>? kinds = null,
        string? search = null,
        bool stockOnly = false,
        Guid? itemId = null,
        int page = 1,
        int pageSize = 50) =>
        new SearchLocationOptionsHandler(Store, Stock, Names, user)
            .Handle(new SearchLocationOptions(kinds ?? [], search, stockOnly, itemId, page, pageSize), CancellationToken.None);

    public Task<Result<IReadOnlyList<ItemStockDto>>> ItemStock(ICurrentUser user, Guid? department, params Guid[] itemIds) =>
        new GetItemStockHandler(Stock, Store, Names, user).Handle(new GetItemStock(itemIds, department), CancellationToken.None);

    public Task<Result<WarehouseCapabilitiesDto>> Capabilities(ICurrentUser user) =>
        new GetWarehouseCapabilitiesHandler(Orders, Names, user).Handle(new GetWarehouseCapabilities(), CancellationToken.None);
}

/// <summary>Erwartungen an Ergebnisse.</summary>
internal static class StructureResults
{
    public static void ShouldFailWithRule(this ResultBase result, string rule)
    {
        result.IsFailed.Should().BeTrue();
        result.Errors.OfType<BusinessRuleError>().Should().ContainSingle()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(rule);
    }

    public static void ShouldFailWith<TError>(this ResultBase result)
        where TError : IError
    {
        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<TError>();
    }
}
