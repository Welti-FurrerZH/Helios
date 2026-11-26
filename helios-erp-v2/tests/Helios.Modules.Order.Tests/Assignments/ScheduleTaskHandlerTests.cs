using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Scheduling;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Assignments;

/// <summary>«Disponieren» in der Auftragsmaske (Entwurf 5.6; <c>M:420-482</c>, <c>usp_ORDE_SaveOrderScheduling</c>).</summary>
public sealed class ScheduleTaskHandlerTests
{
    private readonly AssignmentWorld _world = new();

    private Task<Result> ScheduleAsync(OrderEntry order, OrderTask task, uint? version = null) =>
        _world.ScheduleHandler().Handle(new ScheduleTask(order.Id.Value, task.Id.Value, version ?? task.Version), CancellationToken.None);

    [Fact]
    public async Task Disponieren_sperrt_die_Etappe_und_disponiert_die_Zuteilungen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.Base.AddRequirement(task);
        var vehicle = _world.Assign(task, OrderResourceKinds.Vehicle, AssignmentWorld.Vehicle1);
        var first = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);
        var second = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee2);

        var result = await ScheduleAsync(order, task);

        result.IsSuccess.Should().BeTrue();
        task.Status.Should().Be(25);
        task.IsLocked.Should().BeTrue();
        task.TransferStatus.Should().Be(1);
        first.IsScheduled.Should().BeTrue();
        first.IsLeader.Should().BeTrue("der erste Mitarbeiter wird Leiter");
        first.SmsStatus.Should().Be(1);
        second.IsLeader.Should().BeFalse();
        second.SmsStatus.Should().Be(1);
        vehicle.IsScheduled.Should().BeTrue();
        vehicle.IsLeader.Should().BeFalse();
        vehicle.SmsStatus.Should().Be(0);
        order.Status.Should().Be(15, "die Maske schreibt den Kopf nicht (Entwurf 5.6)");
        await _world.Base.Sync.Received(1).SyncTaskAsync(task.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Vorbedingungen_werden_alle_zusammen_gemeldet()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, data: AssignmentWorld.ReadyData() with
        {
            SchedulingDepartmentId = null,
            DepotTimeFrom = null,
            DepotTimeTo = null,
            CustomerTimeFrom = null,
            CustomerTimeTo = null,
        });

        var result = await ScheduleAsync(order, task);

        AssignmentWorld.RulesOf(result).Should().BeEquivalentTo(new[]
        {
            OrderSchedulingRules.TimeMissing,
            OrderTaskRules.SchedulingRequirementMissing,
            OrderTaskRules.SchedulingDepartmentMissing,
            OrderSchedulingRules.ResourcesMissing,
        });
        task.Status.Should().Be(15);
        task.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_In_Disposition_anzeigen_kann_nicht_disponiert_werden()
    {
        var order = _world.AddOrder();
        var task = _world.AddReadyTask(order);
        task.Update(task.ToData() with { ShowInScheduling = false });

        var result = await ScheduleAsync(order, task);

        AssignmentWorld.RuleOf(result).Should().Be(OrderSchedulingRules.NotShownInScheduling);
        task.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Schon_disponierte_Etappe_wird_abgelehnt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, state: new OrderTaskState(OrderStatusRules.Dispatched, IsLocked: true));

        var result = await ScheduleAsync(order, task);

        AssignmentWorld.RuleOf(result).Should().Be(OrderSchedulingRules.AlreadyScheduled);
    }

    [Fact]
    public async Task C049_Aenderungsrecht_genuegt_Leserecht_nicht()
    {
        var order = _world.AddOrder();
        var task = _world.AddReadyTask(order);
        _world.User = new TaskTestUser(OrderPermissions.View);

        var reader = await ScheduleAsync(order, task);

        _world.User = new TaskTestUser(OrderPermissions.View, OrderPermissions.Edit);
        var editor = await ScheduleAsync(order, task);

        reader.HasError<ForbiddenError>().Should().BeTrue();
        editor.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Gesperrter_Auftrag_oder_veraltete_Versionsmarke_wird_abgelehnt()
    {
        var order = _world.AddOrder();
        var task = _world.AddReadyTask(order);

        var stale = await ScheduleAsync(order, task, task.Version + 1);
        _world.Base.Guard.Outcome = Result.Fail(new BusinessRuleError("Der Kunde ist gesperrt."));
        var locked = await ScheduleAsync(order, task);

        stale.HasError<ConflictError>().Should().BeTrue();
        locked.IsFailed.Should().BeTrue();
        task.IsLocked.Should().BeFalse();
    }
}
