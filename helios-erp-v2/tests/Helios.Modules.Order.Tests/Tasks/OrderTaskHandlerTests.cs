using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Tasks;

/// <summary>Etappe anlegen, ändern, löschen, kopieren (Entwurf Auftrag 4.7, 4.8, 5.4).</summary>
public sealed class OrderTaskHandlerTests
{
    private readonly TaskWorld _world = new();

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault(rule => rule is not null);

    private void DossierClosesOn(DateOnly closingDate)
    {
        var dossiers = Substitute.For<IDossierDirectory>();
        dossiers.IsAvailable.Returns(true);
        dossiers.GetAsync(TaskWorld.Dossier, Arg.Any<CancellationToken>()).Returns(new DossierReference(
            TaskWorld.Dossier, 2026_0001, TaskWorld.Customer, TaskWorld.Department, null, new BusinessResponsibles(null, null, null),
            null, null, IsActive: true, IsOpen: true, ClosingDate: closingDate, IsDeleted: false));
        _world.Dossiers = dossiers;
    }

    private void SchedulingDepartmentsAre(params Guid[] ids)
    {
        var departments = Substitute.For<IDepartmentDirectory>();
        departments.IsAvailable.Returns(true);
        departments.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => new DepartmentReference(call.Arg<Guid>(), 3, "UM", ids.Contains(call.Arg<Guid>())));
        _world.Departments = departments;
    }

    private static OrderTaskData Ready(OrderTaskData? data = null) =>
        (data ?? new OrderTaskData { DateFrom = TaskWorld.TaskDate }) with { ShowInScheduling = true, SchedulingDepartmentId = TaskWorld.SchedulingDepartment };

    // ---- Neu -----------------------------------------------------------------------------------

    [Fact]
    public async Task R32_Neue_Etappe_ohne_Angaben_heute_in_Disposition_Status_15_naechste_Nummer()
    {
        var order = _world.AddOrder();
        _world.AddTask(order, 1);

        var result = await _world.AddTaskHandler().Handle(new AddOrderTask(order.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var task = _world.Tasks.Of(order).Single(entry => entry.Id.Value == result.Value);
        task.Number.Should().Be(2);
        task.Status.Should().Be(15);
        task.DateFrom.Should().Be(new DateOnly(2026, 11, 25));
        task.DateTo.Should().BeNull();
        task.ShowInScheduling.Should().BeTrue();
        await _world.Sync.Received(1).SyncTaskAsync(task.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task R30_Zeiten_werden_in_Reihenfolge_gebracht()
    {
        var order = _world.AddOrder();
        var data = new OrderTaskData
        {
            DateFrom = TaskWorld.TaskDate,
            DepotTimeFrom = new TimeOnly(7, 0),
            DepotTimeTo = new TimeOnly(17, 0),
            CustomerTimeFrom = new TimeOnly(6, 0),
        };

        var result = await _world.AddTaskHandler().Handle(new AddOrderTask(order.Id.Value, data), CancellationToken.None);

        var task = _world.Tasks.All.Single(entry => entry.Id.Value == result.Value);
        task.CustomerTimeFrom.Should().Be(new TimeOnly(7, 0));
        task.CustomerTimeTo.Should().Be(new TimeOnly(17, 0));
    }

    [Fact]
    public async Task Ohne_Recht_oder_bei_gesperrtem_Auftrag_entsteht_keine_Etappe()
    {
        var order = _world.AddOrder();
        _world.User = TaskTestUser.Reader();

        var forbidden = await _world.AddTaskHandler().Handle(new AddOrderTask(order.Id.Value), CancellationToken.None);

        forbidden.HasError<ForbiddenError>().Should().BeTrue();

        _world.User = TaskTestUser.Editor();
        var locked = new BusinessRuleError("Das Dossier ist abgeschlossen.");
        _world.Guard.Outcome = Result.Fail(locked);

        var blocked = await _world.AddTaskHandler().Handle(new AddOrderTask(order.Id.Value), CancellationToken.None);

        blocked.Errors.Should().ContainSingle().Which.Should().BeSameAs(locked);
        _world.Tasks.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_Etappendatum_nach_dem_Abschlussdatum_des_Dossiers_wird_abgelehnt()
    {
        var order = _world.AddOrder(dossierId: TaskWorld.Dossier);
        DossierClosesOn(new DateOnly(2026, 11, 30));

        var result = await _world.AddTaskHandler().Handle(
            new AddOrderTask(order.Id.Value, new OrderTaskData { DateFrom = new DateOnly(2026, 11, 28), DateTo = new DateOnly(2026, 12, 2) }),
            CancellationToken.None);

        RuleOf(result).Should().Be(OrderTaskRules.DateAfterClosing);
        result.Errors[0].Message.Should().Contain("30.11.2026");
    }

    [Fact]
    public async Task Der_Dispositionsbereich_muss_ein_solcher_sein()
    {
        var order = _world.AddOrder();
        SchedulingDepartmentsAre(TaskWorld.SchedulingDepartment);

        var result = await _world.AddTaskHandler().Handle(
            new AddOrderTask(order.Id.Value, new OrderTaskData { DateFrom = TaskWorld.TaskDate, SchedulingDepartmentId = TaskWorld.Department }),
            CancellationToken.None);

        RuleOf(result).Should().Be(OrderTaskRules.SchedulingDepartmentInvalid);
    }

    // ---- Ändern --------------------------------------------------------------------------------

    [Fact]
    public async Task R35_In_Disposition_anzeigen_verlangt_Bedarf_und_Dispositionsbereich()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);

        var missing = await _world.UpdateTaskHandler().Handle(
            new UpdateOrderTask(order.Id.Value, task.Id.Value, 0, new OrderTaskData { DateFrom = TaskWorld.TaskDate, ShowInScheduling = true }),
            CancellationToken.None);

        missing.IsFailed.Should().BeTrue();
        missing.Errors.Select(error => error.Metadata[BusinessRuleError.RuleMetadataKey] as string).Should().Equal(
            OrderTaskRules.SchedulingRequirementMissing, OrderTaskRules.SchedulingDepartmentMissing);

        _world.AddRequirement(task);
        var ready = await _world.UpdateTaskHandler().Handle(
            new UpdateOrderTask(order.Id.Value, task.Id.Value, 0, Ready() with { Name = "Umzug neu" }),
            CancellationToken.None);

        ready.IsSuccess.Should().BeTrue();
        task.Name.Should().Be("Umzug neu");
        task.SchedulingDepartmentId.Should().Be(TaskWorld.SchedulingDepartment);
    }

    [Fact]
    public async Task Ohne_In_Disposition_anzeigen_braucht_es_keinen_Bedarf()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);

        var result = await _world.UpdateTaskHandler().Handle(
            new UpdateOrderTask(order.Id.Value, task.Id.Value, 0, new OrderTaskData { DateFrom = TaskWorld.TaskDate, ShowInScheduling = false }),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ein_anderer_Stand_der_Etappe_wird_als_Konflikt_gemeldet()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);

        var result = await _world.UpdateTaskHandler().Handle(new UpdateOrderTask(order.Id.Value, task.Id.Value, 7, Ready()), CancellationToken.None);

        result.HasError<ConflictError>().Should().BeTrue();
    }

    [Fact]
    public async Task R36_Eine_disponierte_Etappe_laesst_sich_nicht_aendern()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, state: new OrderTaskState(25, IsLocked: true));
        _world.AddRequirement(task);

        var result = await _world.UpdateTaskHandler().Handle(new UpdateOrderTask(order.Id.Value, task.Id.Value, 0, Ready()), CancellationToken.None);

        RuleOf(result).Should().Be(OrderTaskRules.TaskNotEditable);
    }

    [Fact]
    public async Task R42_Nicht_disponierte_Zuteilungen_wandern_mit_dem_Datum()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddRequirement(task);
        var wish = _world.Assignments.Seed(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, new OrderTaskAssignmentData
        {
            ResourceKind = OrderResourceKinds.Employee,
            ResourceId = Guid.NewGuid(),
            DateFrom = TaskWorld.TaskDate,
            DateTo = TaskWorld.TaskDate.AddDays(1),
        }));
        var scheduled = _world.Assignments.Seed(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, new OrderTaskAssignmentData
        {
            ResourceKind = OrderResourceKinds.Vehicle,
            ResourceId = Guid.NewGuid(),
            DateFrom = TaskWorld.TaskDate,
            DateTo = TaskWorld.TaskDate,
            ScheduleState = 1,
        }));

        var result = await _world.UpdateTaskHandler().Handle(
            new UpdateOrderTask(order.Id.Value, task.Id.Value, 0, Ready(new OrderTaskData { DateFrom = TaskWorld.TaskDate.AddDays(3) })),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        wish.DateFrom.Should().Be(TaskWorld.TaskDate.AddDays(3));
        wish.DateTo.Should().Be(TaskWorld.TaskDate.AddDays(4));
        scheduled.DateFrom.Should().Be(TaskWorld.TaskDate);
    }

    [Fact]
    public async Task Wechselt_Optionen_rechnet_der_Server_die_Summen_neu()
    {
        _world.Options = new PricingOptions(OptionStagesCountInTotal: false);
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddRequirement(task);
        _world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { UnitPrice = 80m, UnitPriceForeign = 80m });
        await _world.Recalculator().RecalculateAsync(order.Id, CancellationToken.None);
        _world.Totals.Of(order)!.TotalAmount.Should().Be(80m);

        var result = await _world.UpdateTaskHandler().Handle(
            new UpdateOrderTask(order.Id.Value, task.Id.Value, 0, Ready() with { IsOption = true }),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.Totals.Of(order)!.TotalAmount.Should().Be(0m);
    }

    // ---- Löschen -------------------------------------------------------------------------------

    [Fact]
    public async Task R37_Loeschen_nimmt_die_Unterzeilen_mit_und_rechnet_neu()
    {
        var order = _world.AddOrder();
        var keep = _world.AddTask(order, 1);
        var task = _world.AddTask(order, 2);
        _world.AddPosition(order, keep, TaskWorld.Item(1), new OrderPositionData { UnitPrice = 10m, UnitPriceForeign = 10m });
        _world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { UnitPrice = 90m, UnitPriceForeign = 90m });
        _world.AddRequirement(task);
        _world.Addresses.Seed(OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, 1, new OrderTaskAddressData { City = "Bern" }));

        var result = await _world.DeleteTaskHandler().Handle(new DeleteOrderTask(order.Id.Value, task.Id.Value, 0), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        task.IsDeleted.Should().BeTrue();
        _world.Positions.Of(task).Should().BeEmpty();
        _world.Requirements.Of(task).Should().BeEmpty();
        _world.Addresses.Of(task).Should().BeEmpty();
        _world.Totals.Of(order)!.TotalAmount.Should().Be(10m);
    }

    [Fact]
    public async Task Eine_disponierte_Etappe_laesst_sich_nicht_loeschen_und_Loeschen_verlangt_das_Recht()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, state: new OrderTaskState(25));

        var dispatched = await _world.DeleteTaskHandler().Handle(new DeleteOrderTask(order.Id.Value, task.Id.Value, 0), CancellationToken.None);

        RuleOf(dispatched).Should().Be(OrderTaskRules.TaskNotDeletable);

        _world.User = new TaskTestUser(Helios.Modules.Order.Application.Common.OrderPermissions.View, Helios.Modules.Order.Application.Common.OrderPermissions.Edit);
        var forbidden = await _world.DeleteTaskHandler().Handle(new DeleteOrderTask(order.Id.Value, task.Id.Value, 0), CancellationToken.None);

        forbidden.HasError<ForbiddenError>().Should().BeTrue();
    }

    // ---- Kopieren ------------------------------------------------------------------------------

    [Fact]
    public async Task Kopieren_schreibt_die_Etappe_mit_allen_Unterzeilen_ab()
    {
        var order = _world.AddOrder();
        var source = _world.AddTask(order, 1, new OrderTaskData { Name = "Umzug", DateFrom = TaskWorld.TaskDate, DepotTimeFrom = new TimeOnly(7, 0), DepotTimeTo = new TimeOnly(12, 0) });
        var position = _world.AddPosition(order, source, TaskWorld.Item(2), new OrderPositionData { Quantity = 2m, Factor = 5m, UnitPrice = 95m, UnitPriceForeign = 95m });
        position.SetDeliveredQuantity(1m);
        position.RaiseStatus(20);
        _world.AddRequirement(source);
        _world.Addresses.Seed(OrderTaskAddress.Create(OrderTaskAddressId.New(), source.Id, 1, new OrderTaskAddressData { Kind = OrderTaskAddressKinds.Loading, City = "Bern" }));
        _world.Assignments.Seed(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), source.Id, new OrderTaskAssignmentData
        {
            ResourceKind = OrderResourceKinds.Employee,
            ResourceId = Guid.NewGuid(),
            DateFrom = TaskWorld.TaskDate,
            DateTo = TaskWorld.TaskDate,
            IsWish = false,
            IsLeader = true,
            ScheduleState = 1,
            SmsStatus = 1,
        }));

        var result = await _world.CopyTaskHandler().Handle(new CopyOrderTask(order.Id.Value, source.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var copy = _world.Tasks.Of(order).Single(entry => entry.Id.Value == result.Value);
        copy.Number.Should().Be(2);
        copy.Status.Should().Be(15);
        copy.Name.Should().Be("Umzug");
        copy.DepotTimeTo.Should().Be(new TimeOnly(12, 0));

        var copied = _world.Positions.Of(copy).Should().ContainSingle().Subject;
        copied.Status.Should().Be(15);
        copied.DeliveredQuantity.Should().Be(0m);
        copied.TotalAmount.Should().Be(950m);

        _world.Addresses.Of(copy).Should().ContainSingle().Which.City.Should().Be("Bern");
        _world.Requirements.Of(copy).Should().ContainSingle();
        var assignment = _world.Assignments.Of(copy).Should().ContainSingle().Subject;
        assignment.IsWish.Should().BeTrue();
        assignment.IsScheduled.Should().BeFalse();
        assignment.IsLeader.Should().BeFalse();
        assignment.SmsStatus.Should().Be(0);

        _world.Totals.Of(order)!.TotalAmount.Should().Be(1_900m);
    }
}
