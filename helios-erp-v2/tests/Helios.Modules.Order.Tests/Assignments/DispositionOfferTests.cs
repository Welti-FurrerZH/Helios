using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Scheduling;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Assignments;

/// <summary>
/// Angebote an die Disposition (Entwurf 6.3): <see cref="ApplyScheduling"/> mit dem berichtigten
/// Kopfstatus (<c>usp_ORDE_SaveScheduling.sql:541-556</c>) und <see cref="ListSchedulableTasks"/>.
/// </summary>
public sealed class DispositionOfferTests
{
    private static readonly DateOnly Moved = TaskWorld.TaskDate.AddDays(3);

    private readonly AssignmentWorld _world = new();

    private Task<Result> ApplyAsync(OrderTask task, TaskScheduling scheduling, uint? version = null) =>
        _world.ApplyHandler().Handle(new ApplyScheduling(task.Id.Value, version, scheduling), CancellationToken.None);

    private static TaskScheduling Lock(params ScheduledResource[] resources) => new()
    {
        Mode = TaskSchedulingMode.Locked,
        DateFrom = TaskWorld.TaskDate,
        DepotTimeFrom = AssignmentWorld.DepotFrom,
        DepotTimeTo = AssignmentWorld.DepotTo,
        TransferStatus = 1,
        Resources = resources.Length == 0 ? null : resources,
    };

    private static TaskScheduling Reset() => new() { Mode = TaskSchedulingMode.Reset };

    // ---- Kopfstatus (Fehler des Originals) ------------------------------------------------------

    [Fact]
    public async Task Sperren_der_letzten_offenen_Etappe_hebt_den_Kopf_auf_25()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);

        var result = await ApplyAsync(task, Lock());

        result.IsSuccess.Should().BeTrue();
        task.Status.Should().Be(25);
        task.IsLocked.Should().BeTrue();
        order.Status.Should().Be(25);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(35)]
    [InlineData(45)]
    public async Task Berichtigt_Sperren_senkt_den_Kopf_nicht_von_30_oder_35(int header)
    {
        var order = _world.AddOrder();
        order.RaiseStatus(header);
        var task = _world.AddTask(order);

        var result = await ApplyAsync(task, Lock());

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(header, "das Original setzte den Kopf ohne max auf 25");
    }

    [Theory]
    [InlineData(30)]
    [InlineData(35)]
    public async Task Berichtigt_Zuruecksetzen_senkt_den_Kopf_nicht_von_30_oder_35(int header)
    {
        var order = _world.AddOrder();
        order.RaiseStatus(header);
        var task = _world.AddTask(order, state: new OrderTaskState(25, IsLocked: true));

        var result = await ApplyAsync(task, Reset());

        result.IsSuccess.Should().BeTrue();
        task.Status.Should().Be(15);
        order.Status.Should().Be(header, "das Original setzte den Kopf ohne Bedingung auf 15");
    }

    [Fact]
    public async Task Zuruecksetzen_setzt_disponierten_Kopf_auf_15()
    {
        var order = _world.AddOrder();
        order.RaiseStatus(25);
        var task = _world.AddTask(order, state: new OrderTaskState(25, IsLocked: true, TransferStatus: 1));

        var result = await ApplyAsync(task, Reset());

        result.IsSuccess.Should().BeTrue();
        task.IsLocked.Should().BeFalse();
        task.TransferStatus.Should().Be(0);
        order.Status.Should().Be(15);
    }

    [Fact]
    public async Task Kopf_bleibt_15_solange_eine_andere_Etappe_offen_ist()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 1);
        _world.AddTask(order, 2);

        await ApplyAsync(task, Lock());

        order.Status.Should().Be(15);
    }

    // ---- Etappe und Zuteilungen ----------------------------------------------------------------

    [Fact]
    public async Task Sperren_ersetzt_die_Zuteilungen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var kept = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);
        var wish = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee2, scheduleState: 1);
        var dropped = _world.Assign(task, OrderResourceKinds.Vehicle, AssignmentWorld.Vehicle1, isWish: false, scheduleState: 1);
        var guarded = _world.Assign(task, OrderResourceKinds.AgencyVehicle, Guid.NewGuid(), isWish: false, scheduleState: 2);
        var added = Guid.NewGuid();

        var result = await ApplyAsync(task, Lock(
            new ScheduledResource { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1, IsLeader = true, SmsStatus = 1, TimeFrom = new TimeOnly(8, 0), TimeTo = new TimeOnly(12, 0) },
            new ScheduledResource { ResourceKind = OrderResourceKinds.Vehicle, ResourceId = added }));

        result.IsSuccess.Should().BeTrue();
        kept.IsScheduled.Should().BeTrue();
        kept.IsLeader.Should().BeTrue();
        kept.IsWish.Should().BeTrue("ein Wunsch bleibt ein Wunsch");
        kept.DepotTimeFrom.Should().Be(new TimeOnly(8, 0));
        kept.CustomerTimeTo.Should().Be(new TimeOnly(12, 0));
        wish.IsDeleted.Should().BeFalse();
        wish.IsScheduled.Should().BeFalse("ein nicht genannter Wunsch wird zurückgenommen");
        dropped.IsDeleted.Should().BeTrue();
        guarded.IsDeleted.Should().BeFalse("geschützt");
        var created = _world.Assignments.Of(task).Single(assignment => assignment.ResourceId == added);
        created.IsWish.Should().BeFalse();
        created.IsScheduled.Should().BeTrue();
        created.DepotTimeFrom.Should().Be(AssignmentWorld.DepotFrom);
    }

    [Fact]
    public async Task Zuruecksetzen_nimmt_alle_Zuteilungen_zurueck()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, state: new OrderTaskState(25, IsLocked: true));
        var wish = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1, scheduleState: 1);
        var planned = _world.Assign(task, OrderResourceKinds.Vehicle, AssignmentWorld.Vehicle1, isWish: false, scheduleState: 1);

        await ApplyAsync(task, Reset());

        wish.IsDeleted.Should().BeFalse();
        wish.IsScheduled.Should().BeFalse();
        planned.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Vorlaeufig_disponieren_setzt_Datum_und_laesst_die_Etappe_offen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);

        var result = await ApplyAsync(task, Lock() with { Mode = TaskSchedulingMode.Temporary, DateFrom = Moved, DispoLocationId = TaskWorld.Department });

        result.IsSuccess.Should().BeTrue();
        task.Status.Should().Be(15);
        task.IsLocked.Should().BeFalse();
        task.IsTemporarilyScheduled.Should().BeTrue();
        task.DateFrom.Should().Be(Moved);
        task.DispoLocationId.Should().Be(TaskWorld.Department);
        order.Status.Should().Be(15);
    }

    [Fact]
    public async Task Datum_einer_disponierten_Etappe_laesst_sich_verschieben_ab_26_nicht_mehr()
    {
        var order = _world.AddOrder();
        var dispatched = _world.AddTask(order, 1, state: new OrderTaskState(25, IsLocked: true));
        var printed = _world.AddTask(order, 2, state: new OrderTaskState(26, IsLocked: true));

        var moved = await ApplyAsync(dispatched, Lock() with { DateFrom = Moved });
        var refused = await ApplyAsync(printed, Lock() with { DateFrom = Moved });

        moved.IsSuccess.Should().BeTrue();
        dispatched.DateFrom.Should().Be(Moved);
        dispatched.Status.Should().Be(25);
        dispatched.IsLocked.Should().BeTrue();
        AssignmentWorld.RuleOf(refused).Should().Be(OrderSchedulingRules.DateLocked);
        printed.DateFrom.Should().Be(TaskWorld.TaskDate);
    }

    [Fact]
    public async Task Rueckgemeldete_Etappe_laesst_sich_nicht_zuruecksetzen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, state: new OrderTaskState(30, IsLocked: true));

        var result = await ApplyAsync(task, Reset());

        AssignmentWorld.RuleOf(result).Should().Be(OrderSchedulingRules.ResetNotAllowed);
        task.Status.Should().Be(30);
    }

    [Fact]
    public async Task Dienstleistungen_folgen_der_Sperre_verrechnete_nicht()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var service = _world.Base.AddPosition(order, task, TaskWorld.Item(2), new OrderPositionData { Quantity = 1m, Factor = 1m, UnitPrice = 10m });
        var sale = _world.Base.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { Quantity = 1m, UnitPrice = 10m });
        var invoiced = _world.Base.AddPosition(order, task, TaskWorld.Item(2), new OrderPositionData { Quantity = 1m, Factor = 1m, UnitPrice = 10m });
        invoiced.SetInvoice(Guid.NewGuid(), 35);

        await ApplyAsync(task, Lock());
        var lockedService = service.Status;
        await ApplyAsync(task, Reset());

        lockedService.Should().Be(25);
        service.Status.Should().Be(15);
        sale.Status.Should().Be(15);
        invoiced.Status.Should().Be(35);
    }

    [Fact]
    public async Task Veraltete_Versionsmarke_und_Datum_nach_Abschluss_werden_abgelehnt()
    {
        var order = _world.AddOrder(TaskWorld.Dossier);
        var task = _world.AddTask(order);
        _world.DossierClosesOn(TaskWorld.TaskDate.AddDays(1));

        var stale = await ApplyAsync(task, Lock(), task.Version + 1);
        var late = await ApplyAsync(task, Lock() with { DateFrom = Moved });

        stale.HasError<ConflictError>().Should().BeTrue();
        late.IsFailed.Should().BeTrue();
        task.IsLocked.Should().BeFalse();
    }

    // ---- Etappen für die Disposition -----------------------------------------------------------

    [Fact]
    public async Task Liste_fuer_die_Disposition_nur_angezeigte_Etappen_im_Zeitraum_und_Bereich()
    {
        var order = _world.AddOrder();
        var shown = _world.AddReadyTask(order, 1);
        _world.AddTask(order, 2, AssignmentWorld.ReadyData() with { ShowInScheduling = false });
        _world.AddTask(order, 3, AssignmentWorld.ReadyData(TaskWorld.TaskDate.AddDays(30)));
        _world.AddTask(order, 4, AssignmentWorld.ReadyData() with { SchedulingDepartmentId = Guid.NewGuid() });

        var result = await _world.SchedulableHandler().Handle(
            new ListSchedulableTasks(TaskWorld.TaskDate, TaskWorld.TaskDate.AddDays(7), TaskWorld.SchedulingDepartment),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var entry = result.Value.Should().ContainSingle().Subject;
        entry.TaskId.Should().Be(shown.Id.Value);
        entry.OrderNumber.Should().Be(order.Number);
        entry.CustomerId.Should().Be(TaskWorld.Customer);
        entry.Requirements.Should().ContainSingle().Which.FunctionId.Should().Be(TaskWorld.Function);
        entry.Assignments.Should().HaveCount(2);
        entry.Version.Should().Be(shown.Version);
    }

    [Fact]
    public void Zeitraum_fuer_die_Disposition_hoechstens_92_Tage()
    {
        var validator = new ListSchedulableTasksValidator();

        validator.Validate(new ListSchedulableTasks(TaskWorld.TaskDate, TaskWorld.TaskDate.AddDays(92))).IsValid.Should().BeTrue();
        validator.Validate(new ListSchedulableTasks(TaskWorld.TaskDate, TaskWorld.TaskDate.AddDays(93))).IsValid.Should().BeFalse();
    }
}
