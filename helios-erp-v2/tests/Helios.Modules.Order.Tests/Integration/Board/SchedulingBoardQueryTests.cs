using FluentAssertions;
using Helios.Modules.Order.Application.Integration.Board;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Assignments;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Integration.Board;

/// <summary>
/// Angebote an die Tafel der Disposition (Entwurf Disposition 6.2, 8.3): die Liste ohne Zeit (G-3)
/// und die Einzelheiten zu Etappen (G-2).
/// </summary>
public sealed class SchedulingBoardQueryTests
{
    private static readonly DateOnly Day = TaskWorld.TaskDate;

    private readonly BoardWorld _world = new();

    // ---- Liste ohne Zeit (G-3) -----------------------------------------------------------------

    [Fact]
    public async Task Ohne_Zeit_nur_angezeigte_offene_Etappen_des_Bereichs_bis_zum_Tag_aelteste_zuerst()
    {
        var order = _world.AddOrder(300_001);
        var old = _world.Inner.AddTask(order, 1, BoardWorld.UntimedData(Day.AddDays(-400)));
        var today = _world.Inner.AddTask(order, 2, BoardWorld.UntimedData(Day));
        _world.Inner.AddTask(order, 3, BoardWorld.UntimedData(Day.AddDays(1)));
        _world.Inner.AddTask(order, 4, BoardWorld.UntimedData(Day) with { ShowInScheduling = false });
        _world.Inner.AddTask(order, 5, BoardWorld.UntimedData(Day, Guid.NewGuid()));
        _world.Inner.AddTask(order, 6, AssignmentWorld.ReadyData(Day));
        _world.Inner.AddTask(order, 7, BoardWorld.UntimedData(Day), new OrderTaskState(25, IsLocked: true));
        _world.Inner.Base.AddRequirement(old);
        _world.Inner.Assign(old, OrderResourceKinds.Employee, AssignmentWorld.Employee1);

        var result = await _world.UntimedHandler().Handle(
            new ListUntimedSchedulableTasks(Day, TaskWorld.SchedulingDepartment, 500),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(entry => entry.TaskId).Should().Equal(old.Id.Value, today.Id.Value);
        var first = result.Value[0];
        first.OrderNumber.Should().Be(300_001);
        first.CustomerId.Should().Be(TaskWorld.Customer);
        first.DepotTimeFrom.Should().BeNull();
        first.Requirements.Should().ContainSingle().Which.FunctionId.Should().Be(TaskWorld.Function);
        first.Assignments.Should().ContainSingle().Which.ResourceId.Should().Be(AssignmentWorld.Employee1);
        first.Version.Should().Be(old.Version);
    }

    [Fact]
    public async Task Ohne_Zeit_ohne_Bereich_liefert_alle_Bereiche()
    {
        var order = _world.AddOrder(300_001);
        _world.Inner.AddTask(order, 1, BoardWorld.UntimedData(Day));
        _world.Inner.AddTask(order, 2, BoardWorld.UntimedData(Day, Guid.NewGuid()));

        var result = await _world.UntimedHandler().Handle(new ListUntimedSchedulableTasks(Day, null, 10), CancellationToken.None);

        result.Value.Should().HaveCount(2);
    }

    [Fact]
    public async Task Ohne_Zeit_liefert_eine_Zeile_mehr_als_die_Grenze()
    {
        var order = _world.AddOrder(300_001);
        for (var number = 1; number <= 5; number++)
        {
            _world.Inner.AddTask(order, number, BoardWorld.UntimedData(Day.AddDays(-number)));
        }

        var result = await _world.UntimedHandler().Handle(
            new ListUntimedSchedulableTasks(Day, TaskWorld.SchedulingDepartment, 3),
            CancellationToken.None);

        _world.Tasks.LastUntimedTake.Should().Be(4, "Limit + 1 Zeilen zeigen, dass es mehr gibt");
        result.Value.Should().HaveCount(4);
        result.Value.Select(entry => entry.DateFrom).Should().BeInAscendingOrder();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5000, true)]
    [InlineData(5001, false)]
    public void Ohne_Zeit_Grenze_zwischen_1_und_5000(int limit, bool valid)
    {
        var validator = new ListUntimedSchedulableTasksValidator();

        validator.Validate(new ListUntimedSchedulableTasks(Day, null, limit)).IsValid.Should().Be(valid);
        validator.Validate(new ListUntimedSchedulableTasks(default, null, 10)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_Anmeldung_keine_Liste_und_keine_Einzelheiten()
    {
        var anonymous = Substitute.For<ICurrentUser>();
        var untimedHandler = new ListUntimedSchedulableTasksHandler(_world.Inner.OrderRows, _world.Tasks, _world.Inner.Base.Requirements, _world.Inner.Assignments, anonymous);
        var detailsHandler = new GetSchedulingTaskDetailsHandler(_world.Inner.OrderRows, _world.Tasks, _world.Inner.Base.Addresses, _world.Positions, anonymous);

        var untimed = await untimedHandler.Handle(new ListUntimedSchedulableTasks(Day, null, 10), CancellationToken.None);
        var details = await detailsHandler.Handle(new GetSchedulingTaskDetails([Guid.NewGuid()]), CancellationToken.None);

        untimed.HasError<UnauthorizedError>().Should().BeTrue();
        details.HasError<UnauthorizedError>().Should().BeTrue();
    }

    // ---- Etappen nach Ids ----------------------------------------------------------------------

    [Fact]
    public async Task Nach_Ids_der_heutige_Stand_ohne_Zeitraum_in_der_Reihenfolge_der_Ids()
    {
        var order = _world.AddOrder(300_001, dossierId: TaskWorld.Dossier);
        var old = _world.Inner.AddTask(order, 1, AssignmentWorld.ReadyData(Day.AddDays(-900)), new OrderTaskState(25, IsLocked: true, TransferStatus: 1));
        var future = _world.Inner.AddTask(order, 2, BoardWorld.UntimedData(Day.AddDays(200)) with { ShowInScheduling = false });
        var gone = _world.Inner.AddTask(order, 3);
        _world.Inner.Base.Tasks.Remove(gone);
        _world.Inner.Base.AddRequirement(old);
        _world.Inner.Assign(old, OrderResourceKinds.Employee, AssignmentWorld.Employee1, isWish: false, scheduleState: 1);

        var result = await _world.ByIdsHandler().Handle(
            new ListSchedulableTasksByIds([future.Id.Value, gone.Id.Value, Guid.NewGuid(), old.Id.Value, old.Id.Value]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(entry => entry.TaskId).Should().Equal(future.Id.Value, old.Id.Value);
        var entry = result.Value[1];
        entry.Status.Should().Be(25);
        entry.IsLocked.Should().BeTrue();
        entry.DateFrom.Should().Be(Day.AddDays(-900));
        entry.SchedulingDepartmentId.Should().Be(TaskWorld.SchedulingDepartment);
        entry.DossierId.Should().Be(TaskWorld.Dossier);
        entry.Version.Should().Be(old.Version);
        entry.Requirements.Should().ContainSingle();
        entry.Assignments.Should().ContainSingle().Which.IsScheduled.Should().BeTrue();
    }

    [Fact]
    public async Task Nach_Ids_ohne_Ids_nichts_und_hoechstens_200()
    {
        var validator = new ListSchedulableTasksByIdsValidator();
        var many = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();

        var empty = await _world.ByIdsHandler().Handle(new ListSchedulableTasksByIds([]), CancellationToken.None);

        empty.Value.Should().BeEmpty();
        validator.Validate(new ListSchedulableTasksByIds(many.Take(200).ToList())).IsValid.Should().BeTrue();
        validator.Validate(new ListSchedulableTasksByIds(many)).IsValid.Should().BeFalse();
        validator.Validate(new ListSchedulableTasksByIds([Guid.Empty])).IsValid.Should().BeFalse();
    }

    // ---- Einzelheiten (G-2) --------------------------------------------------------------------

    [Fact]
    public async Task Einzelheiten_mit_Texten_Adressen_Dienstleistungen_und_Kopie_von()
    {
        var sourceDossier = Guid.NewGuid();
        var source = _world.AddOrder(400_007, dossierId: sourceDossier);
        var recipient = Guid.NewGuid();
        var order = _world.AddOrder(
            300_001,
            new OrderHeaderData { OrderDate = TaskWorld.OrderDate, Title = "Umzug", CustomerId = TaskWorld.Customer, CustomerAddressId = recipient, CustomerReference = "REF-9" },
            source.Id);
        var task = _world.Inner.AddTask(order, 2, AssignmentWorld.ReadyData() with
        {
            Name = "Etappe Bern",
            DateTimeText = "ab 7 Uhr",
            Volume = "30 m3",
            HeavyItems = "Klavier",
            AuxiliaryMaterial = "Decken",
            Assembly = "Betten",
            Packing = "Geschirr",
            Instructions = "Hinterhof",
        });
        _world.AddAddress(task, 2, OrderTaskAddressKinds.Unloading, "Bern");
        _world.AddAddress(task, 1, OrderTaskAddressKinds.Loading, "Zürich");
        var removed = _world.AddAddress(task, 3, OrderTaskAddressKinds.Unloading, "Basel");
        _world.Inner.Base.Addresses.Remove(removed);
        var service = _world.Inner.Base.AddPosition(order, task, TaskWorld.Item(2), new OrderPositionData { Quantity = 3m, Factor = 1m, UnitPrice = 10m });
        _world.Inner.Base.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { Quantity = 9m, UnitPrice = 10m });
        var deleted = _world.Inner.Base.AddPosition(order, task, TaskWorld.Item(2), new OrderPositionData { Quantity = 5m, Factor = 1m, UnitPrice = 10m });
        _world.Inner.Base.Positions.Remove(deleted);

        var result = await _world.DetailsHandler().Handle(new GetSchedulingTaskDetails([task.Id.Value]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var detail = result.Value.Should().ContainSingle().Subject;
        detail.TaskId.Should().Be(task.Id.Value);
        detail.OrderId.Should().Be(order.Id.Value);
        detail.OrderNumber.Should().Be(300_001);
        detail.TaskNumber.Should().Be(2);
        detail.TaskName.Should().Be("Etappe Bern");
        detail.OrderAddressId.Should().Be(recipient);
        detail.CustomerReference.Should().Be("REF-9");
        detail.SourceOrderId.Should().Be(source.Id.Value);
        detail.SourceOrderNumber.Should().Be(400_007);
        detail.SourceDossierId.Should().Be(sourceDossier);
        detail.DateTimeText.Should().Be("ab 7 Uhr");
        detail.Volume.Should().Be("30 m3");
        detail.HeavyItems.Should().Be("Klavier");
        detail.AuxiliaryMaterial.Should().Be("Decken");
        detail.Assembly.Should().Be("Betten");
        detail.Packing.Should().Be("Geschirr");
        detail.Instructions.Should().Be("Hinterhof");
        detail.Addresses.Select(address => (address.SortOrder, address.Kind, address.City)).Should().Equal(
            (1, OrderTaskAddressKinds.Loading, "Zürich"),
            (2, OrderTaskAddressKinds.Unloading, "Bern"));
        detail.Addresses[0].Should().BeEquivalentTo(new SchedulingTaskAddressDto(1, OrderTaskAddressKinds.Loading, "Muster AG", "Muster", "Anna", "Hauptstrasse 1", "8000", "Zürich", null, "3. OG"));
        detail.ServicePositions.Should().Equal(new SchedulingServicePositionDto(service.ItemId, 3m));
    }

    [Fact]
    public async Task Einzelheiten_in_der_Reihenfolge_der_Ids_unbekannte_und_geloeschte_fehlen()
    {
        var order = _world.AddOrder(300_001);
        var first = _world.Inner.AddTask(order, 1);
        var second = _world.Inner.AddTask(order, 2);
        var gone = _world.Inner.AddTask(order, 3);
        _world.Inner.Base.Tasks.Remove(gone);

        var result = await _world.DetailsHandler().Handle(
            new GetSchedulingTaskDetails([second.Id.Value, Guid.NewGuid(), gone.Id.Value, first.Id.Value, second.Id.Value]),
            CancellationToken.None);

        result.Value.Select(detail => detail.TaskId).Should().Equal(second.Id.Value, first.Id.Value);
        result.Value.Should().OnlyContain(detail => detail.SourceOrderId == null && detail.SourceOrderNumber == null && detail.Addresses.Count == 0 && detail.ServicePositions.Count == 0);
    }

    [Fact]
    public async Task Einzelheiten_ohne_Ids_liefern_nichts()
    {
        var result = await _world.DetailsHandler().Handle(new GetSchedulingTaskDetails([]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public void Einzelheiten_hoechstens_200_Ids_keine_leer()
    {
        var validator = new GetSchedulingTaskDetailsValidator();
        var many = Enumerable.Range(0, 200).Select(_ => Guid.NewGuid()).ToList();

        validator.Validate(new GetSchedulingTaskDetails(many)).IsValid.Should().BeTrue();
        validator.Validate(new GetSchedulingTaskDetails([])).IsValid.Should().BeTrue();
        validator.Validate(new GetSchedulingTaskDetails([.. many, Guid.NewGuid()])).IsValid.Should().BeFalse();
        validator.Validate(new GetSchedulingTaskDetails([Guid.Empty])).IsValid.Should().BeFalse();
        validator.Validate(new GetSchedulingTaskDetails(null!)).IsValid.Should().BeFalse();
    }
}
