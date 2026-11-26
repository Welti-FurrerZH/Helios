using FluentAssertions;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Assignments;
using Helios.Modules.Order.Tests.Tasks;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Integration.Board;

/// <summary>
/// Ergänzungen des Auftrags für die Tafel der Disposition (Entwurf Disposition 6.2): Zusatzfelder
/// der Zuteilung (G-1), Referenzauftrag (G-4), Zusatzfelder der Agentur-Zuteilung (G-5) und die
/// Versionsmarke der Etappe bei Änderungen an Zuteilungen (G-6).
/// </summary>
public sealed class SchedulingBoardAdditionsTests
{
    private static readonly Guid Location = Guid.Parse("0193a5c0-0000-7000-8000-00000000a0c1");

    private readonly BoardWorld _world = new();

    private static TaskScheduling Lock(params ScheduledResource[] resources) => new()
    {
        Mode = TaskSchedulingMode.Locked,
        DateFrom = TaskWorld.TaskDate,
        DepotTimeFrom = AssignmentWorld.DepotFrom,
        DepotTimeTo = AssignmentWorld.DepotTo,
        TransferStatus = 1,
        Resources = resources.Length == 0 ? null : resources,
    };

    // ---- G-1 -----------------------------------------------------------------------------------

    [Fact]
    public async Task G1_Bemerkung_Mobil_Standort_und_Benachrichtigt_kommen_zurueck_wie_gespeichert()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order);
        var scheduled = new ScheduledResource
        {
            ResourceKind = OrderResourceKinds.Employee,
            ResourceId = AssignmentWorld.Employee1,
            FunctionId = TaskWorld.Function,
            IsLeader = true,
            IsBroken = true,
            SmsStatus = 3,
            SmsRemarks = "kommt später",
            Mobile = "+41 79 000 00 00",
            LocationId = Location,
        };

        var applied = await _world.ApplyHandler().Handle(new ApplyScheduling(task.Id.Value, null, Lock(scheduled)), CancellationToken.None);
        var listed = await _world.SchedulableHandler().Handle(
            new ListSchedulableTasks(TaskWorld.TaskDate, TaskWorld.TaskDate, TaskWorld.SchedulingDepartment),
            CancellationToken.None);

        applied.IsSuccess.Should().BeTrue();
        var read = listed.Value.Should().ContainSingle().Subject.Assignments.Should().ContainSingle().Subject;
        read.SmsRemarks.Should().Be("kommt später");
        read.Mobile.Should().Be("+41 79 000 00 00");
        read.LocationId.Should().Be(Location);
        read.IsBroken.Should().BeTrue();
        read.SmsStatus.Should().Be(3);
        read.IsLeader.Should().BeTrue();

        // Rücklesen und unverändert wieder speichern lässt die Felder stehen (der Zweck von G-1).
        var again = scheduled with { SmsRemarks = read.SmsRemarks, Mobile = read.Mobile, LocationId = read.LocationId, IsBroken = read.IsBroken, SmsStatus = read.SmsStatus };
        await _world.ApplyHandler().Handle(new ApplyScheduling(task.Id.Value, null, Lock(again)), CancellationToken.None);
        var kept = _world.Inner.Assignments.Of(task).Should().ContainSingle().Subject;
        kept.SmsRemarks.Should().Be("kommt später");
        kept.Mobile.Should().Be("+41 79 000 00 00");
        kept.LocationId.Should().Be(Location);
        kept.IsBroken.Should().BeTrue();
    }

    [Fact]
    public void G1_Neue_Felder_haben_Vorgaben_bestehende_Aufrufer_bleiben_gueltig()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order);
        var assignment = _world.Inner.Assign(task, OrderResourceKinds.Vehicle, AssignmentWorld.Vehicle1);

        var dto = assignment.ToDto();

        dto.SmsRemarks.Should().BeEmpty();
        dto.Mobile.Should().BeEmpty();
        dto.LocationId.Should().BeNull();
        dto.IsBroken.Should().BeFalse();
    }

    // ---- G-4 -----------------------------------------------------------------------------------

    [Fact]
    public async Task G4_ApplyScheduling_fuehrt_den_Referenzauftrag_nach()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order);

        var result = await _world.ApplyHandler().Handle(new ApplyScheduling(task.Id.Value, null, Lock()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _world.Inner.Base.Sync.Received(1).SyncTaskAsync(task.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task G4_Abgelehnte_Disposition_fuehrt_nichts_nach()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order, state: new OrderTaskState(30, IsLocked: true));

        var result = await _world.ApplyHandler().Handle(
            new ApplyScheduling(task.Id.Value, null, new TaskScheduling { Mode = TaskSchedulingMode.Reset }),
            CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        await _world.Inner.Base.Sync.DidNotReceive().SyncTaskAsync(Arg.Any<OrderTaskId>(), Arg.Any<CancellationToken>());
        _world.Tasks.Touched.Should().BeEmpty();
    }

    [Fact]
    public async Task G4_Ohne_eingetragenen_Dienst_gelingt_die_Disposition_wie_bisher()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order);
        var handler = new ApplySchedulingHandler(_world.Inner.Base.Orders, _world.Tasks, _world.Inner.Base.Positions, _world.Inner.Assignments, _world.Inner.Base.Dossiers, _world.User);

        var result = await handler.Handle(new ApplyScheduling(task.Id.Value, null, Lock()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        task.IsLocked.Should().BeTrue();
    }

    // ---- G-5 -----------------------------------------------------------------------------------

    [Fact]
    public async Task G5_Agentur_Zuteilung_traegt_Status_der_Etappe_und_Dossier()
    {
        var order = _world.AddOrder(300_001, dossierId: TaskWorld.Dossier);
        var task = _world.Inner.AddTask(order, state: new OrderTaskState(26, IsLocked: true));
        _world.Inner.Assign(task, OrderResourceKinds.AgencyEmployee, Guid.NewGuid(), isWish: false, scheduleState: 1);

        var result = await _world.AgencyListHandler().Handle(
            new ListAgencyAssignments(TaskWorld.TaskDate, TaskWorld.TaskDate, TaskWorld.SchedulingDepartment),
            CancellationToken.None);

        var entry = result.Value.Should().ContainSingle().Subject;
        entry.TaskStatus.Should().Be(26);
        entry.DossierId.Should().Be(TaskWorld.Dossier);
    }

    // ---- G-6 -----------------------------------------------------------------------------------

    [Fact]
    public async Task G6_Neue_Zuteilung_wechselt_die_Versionsmarke_der_Etappe()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order);

        var added = await _world.AddHandler().Handle(
            new AddTaskAssignment(order.Id.Value, task.Id.Value, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1 }),
            CancellationToken.None);

        added.IsSuccess.Should().BeTrue();
        _world.Tasks.Touched.Should().Equal(task.Id);
    }

    [Fact]
    public async Task G6_Abgelehnte_neue_Zuteilung_laesst_die_Marke_stehen()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order);
        _world.Inner.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);

        var added = await _world.AddHandler().Handle(
            new AddTaskAssignment(order.Id.Value, task.Id.Value, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1 }),
            CancellationToken.None);

        AssignmentWorld.RuleOf(added).Should().Be(OrderAssignmentRules.Duplicate);
        _world.Tasks.Touched.Should().BeEmpty();
    }

    [Fact]
    public async Task G6_Faehigkeit_aendern_wechselt_die_Versionsmarke_der_Etappe()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order);
        var assignment = _world.Inner.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);

        var changed = await _world.FunctionHandler().Handle(
            new UpdateTaskAssignmentFunction(order.Id.Value, task.Id.Value, assignment.Id.Value, assignment.Version, TaskWorld.Function),
            CancellationToken.None);
        var stale = await _world.FunctionHandler().Handle(
            new UpdateTaskAssignmentFunction(order.Id.Value, task.Id.Value, assignment.Id.Value, assignment.Version + 1, null),
            CancellationToken.None);

        changed.IsSuccess.Should().BeTrue();
        stale.IsFailed.Should().BeTrue();
        assignment.FunctionId.Should().Be(TaskWorld.Function);
        _world.Tasks.Touched.Should().Equal(task.Id);
    }

    [Fact]
    public async Task G6_Zuteilung_loeschen_wechselt_die_Versionsmarke_der_Etappe_eine_geschuetzte_nicht()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order);
        var plain = _world.Inner.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);
        var guarded = _world.Inner.Assign(task, OrderResourceKinds.Vehicle, AssignmentWorld.Vehicle1, isWish: false, scheduleState: 2);

        var refused = await _world.DeleteHandler().Handle(
            new DeleteTaskAssignment(order.Id.Value, task.Id.Value, guarded.Id.Value, guarded.Version),
            CancellationToken.None);
        var touchedAfterRefusal = _world.Tasks.Touched.Count;
        var deleted = await _world.DeleteHandler().Handle(
            new DeleteTaskAssignment(order.Id.Value, task.Id.Value, plain.Id.Value, plain.Version),
            CancellationToken.None);

        AssignmentWorld.RuleOf(refused).Should().Be(OrderAssignmentRules.Protected);
        touchedAfterRefusal.Should().Be(0);
        deleted.IsSuccess.Should().BeTrue();
        plain.IsDeleted.Should().BeTrue();
        _world.Tasks.Touched.Should().Equal(task.Id);
    }

    [Fact]
    public async Task G6_Jede_Speicherung_der_Disposition_wechselt_die_Versionsmarke_auch_ohne_Aenderung_der_Etappe()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order, state: new OrderTaskState(25, IsLocked: true, TransferStatus: 1));
        var resource = new ScheduledResource { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1, FunctionId = TaskWorld.Function };

        var result = await _world.ApplyHandler().Handle(
            new ApplyScheduling(task.Id.Value, task.Version, Lock(resource) with
            {
                CustomerTimeFrom = task.CustomerTimeFrom,
                CustomerTimeTo = task.CustomerTimeTo,
            }),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.Tasks.Touched.Should().Equal(task.Id);
    }

    [Fact]
    public void G6_Bestehende_Umsetzungen_der_Schnittstelle_bleiben_gueltig()
    {
        // Die Attrappen der bestehenden Tests kennen Touch nicht: Die Vorgabe der Schnittstelle ruft Update.
        IOrderTaskRepository plain = new MemoryTasks();
        var order = _world.AddOrder(300_001);
        var task = _world.Inner.AddTask(order);

        Action touch = () => plain.Touch(task);
        Action byIds = () => _ = plain.ListByIdsAsync([task.Id]);

        touch.Should().NotThrow();
        byIds.Should().Throw<NotSupportedException>();
    }
}
