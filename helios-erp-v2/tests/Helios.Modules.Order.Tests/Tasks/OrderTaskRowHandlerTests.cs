using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Tasks;

/// <summary>Adressen und Bedarf einer Etappe (Entwurf Auftrag 3.5, R-35, R-36).</summary>
public sealed class OrderTaskRowHandlerTests
{
    private readonly TaskWorld _world = new();

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault(rule => rule is not null);

    private AddOrderTaskAddressHandler AddAddress() => new(_world.Orders, _world.Tasks, _world.Addresses, _world.Guard, _world.Sync, _world.User);

    private UpdateOrderTaskAddressHandler UpdateAddress() => new(_world.Orders, _world.Tasks, _world.Addresses, _world.Guard, _world.Sync, _world.User);

    private DeleteOrderTaskAddressHandler DeleteAddress() => new(_world.Orders, _world.Tasks, _world.Addresses, _world.Guard, _world.Sync, _world.User);

    private AddOrderTaskRequirementHandler AddRequirement() => new(_world.Orders, _world.Tasks, _world.Requirements, _world.Guard, _world.Sync, _world.User);

    private UpdateOrderTaskRequirementHandler UpdateRequirement() => new(_world.Orders, _world.Tasks, _world.Requirements, _world.Guard, _world.Sync, _world.User);

    private DeleteOrderTaskRequirementHandler DeleteRequirement() => new(_world.Orders, _world.Tasks, _world.Requirements, _world.Guard, _world.Sync, _world.User);

    [Fact]
    public async Task Adressen_anlegen_aendern_loeschen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);

        var first = await AddAddress().Handle(new AddOrderTaskAddress(order.Id.Value, task.Id.Value, new OrderTaskAddressData { Kind = OrderTaskAddressKinds.Loading, City = "Bern" }), CancellationToken.None);
        var second = await AddAddress().Handle(new AddOrderTaskAddress(order.Id.Value, task.Id.Value, new OrderTaskAddressData { Kind = OrderTaskAddressKinds.Unloading, City = "Thun" }), CancellationToken.None);

        _world.Addresses.Of(task).Select(address => (address.SortOrder, address.City)).Should().Equal((1, "Bern"), (2, "Thun"));

        var updated = await UpdateAddress().Handle(
            new UpdateOrderTaskAddress(order.Id.Value, task.Id.Value, second.Value, 0, new OrderTaskAddressData { Kind = OrderTaskAddressKinds.Unloading, City = "Spiez", Floor = "3. OG" }),
            CancellationToken.None);
        var deleted = await DeleteAddress().Handle(new DeleteOrderTaskAddress(order.Id.Value, task.Id.Value, first.Value, 0), CancellationToken.None);

        updated.IsSuccess.Should().BeTrue();
        deleted.IsSuccess.Should().BeTrue();
        _world.Addresses.Of(task).Should().ContainSingle().Which.Floor.Should().Be("3. OG");
    }

    [Fact]
    public async Task Eine_Adresse_einer_anderen_Etappe_ist_nicht_gefunden_und_ein_alter_Stand_ein_Konflikt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 1);
        var other = _world.AddTask(order, 2);
        var address = _world.Addresses.Seed(OrderTaskAddress.Create(OrderTaskAddressId.New(), other.Id, 1, new OrderTaskAddressData { City = "Bern" }));

        var wrongTask = await UpdateAddress().Handle(new UpdateOrderTaskAddress(order.Id.Value, task.Id.Value, address.Id.Value, 0, new OrderTaskAddressData()), CancellationToken.None);
        var oldVersion = await UpdateAddress().Handle(new UpdateOrderTaskAddress(order.Id.Value, other.Id.Value, address.Id.Value, 4, new OrderTaskAddressData()), CancellationToken.None);

        wrongTask.HasError<NotFoundError>().Should().BeTrue();
        oldVersion.HasError<ConflictError>().Should().BeTrue();
    }

    [Fact]
    public async Task R36_Unterlisten_einer_gesperrten_Etappe_lassen_sich_nicht_aendern()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, state: new OrderTaskState(25, IsLocked: true));

        var address = await AddAddress().Handle(new AddOrderTaskAddress(order.Id.Value, task.Id.Value, new OrderTaskAddressData()), CancellationToken.None);
        var requirement = await AddRequirement().Handle(
            new AddOrderTaskRequirement(order.Id.Value, task.Id.Value, new OrderTaskRequirementData { FunctionId = TaskWorld.Function }),
            CancellationToken.None);

        RuleOf(address).Should().Be(OrderTaskRules.TaskNotEditable);
        RuleOf(requirement).Should().Be(OrderTaskRules.TaskNotEditable);
    }

    [Fact]
    public async Task Bedarf_anlegen_und_aendern()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);

        var added = await AddRequirement().Handle(
            new AddOrderTaskRequirement(order.Id.Value, task.Id.Value, new OrderTaskRequirementData { LicenseTypeNumber = 3, Quantity = 2m }),
            CancellationToken.None);
        var updated = await UpdateRequirement().Handle(
            new UpdateOrderTaskRequirement(order.Id.Value, task.Id.Value, added.Value, 0, new OrderTaskRequirementData { FunctionId = TaskWorld.Function, Quantity = 4m }),
            CancellationToken.None);

        updated.IsSuccess.Should().BeTrue();
        var requirement = _world.Requirements.Of(task).Should().ContainSingle().Subject;
        requirement.FunctionId.Should().Be(TaskWorld.Function);
        requirement.LicenseTypeNumber.Should().Be(0);
        requirement.Quantity.Should().Be(4m);
    }

    [Fact]
    public async Task R35_Den_letzten_Bedarf_einer_Etappe_in_der_Disposition_lehnt_der_Server_ab()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var first = _world.AddRequirement(task);
        var second = _world.AddRequirement(task);

        var one = await DeleteRequirement().Handle(new DeleteOrderTaskRequirement(order.Id.Value, task.Id.Value, first.Id.Value, 0), CancellationToken.None);
        var last = await DeleteRequirement().Handle(new DeleteOrderTaskRequirement(order.Id.Value, task.Id.Value, second.Id.Value, 0), CancellationToken.None);

        one.IsSuccess.Should().BeTrue();
        RuleOf(last).Should().Be(OrderTaskRules.SchedulingRequirementMissing);
        _world.Requirements.Of(task).Should().ContainSingle();
    }

    [Fact]
    public async Task Ohne_Disposition_laesst_sich_auch_der_letzte_Bedarf_loeschen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, data: new OrderTaskData { DateFrom = TaskWorld.TaskDate, ShowInScheduling = false });
        var only = _world.AddRequirement(task);

        var result = await DeleteRequirement().Handle(new DeleteOrderTaskRequirement(order.Id.Value, task.Id.Value, only.Id.Value, 0), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.Requirements.Of(task).Should().BeEmpty();
    }
}
