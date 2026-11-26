using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Scheduling;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Assignments;

/// <summary>Reiter «Ressource»: zuteilen, Fähigkeit ändern, löschen, belegte Ressourcen (Entwurf 5.5).</summary>
public sealed class TaskAssignmentHandlerTests
{
    private readonly AssignmentWorld _world = new();

    private Task<Result<TaskAssignmentAdded>> AddAsync(OrderEntry order, OrderTask task, NewTaskAssignment data) =>
        _world.AddHandler().Handle(new AddTaskAssignment(order.Id.Value, task.Id.Value, data), CancellationToken.None);

    [Fact]
    public async Task Neue_Zuteilung_ohne_Datum_uebernimmt_Datum_und_Zeiten_der_Etappe_als_Wunsch()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, data: AssignmentWorld.ReadyData() with { DateTo = TaskWorld.TaskDate.AddDays(1) });

        var result = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1 });

        result.IsSuccess.Should().BeTrue();
        result.Value.Overlaps.Should().BeEmpty();
        var assignment = _world.Assignments.Of(task).Single();
        assignment.Id.Value.Should().Be(result.Value.Id);
        assignment.IsWish.Should().BeTrue();
        assignment.IsScheduled.Should().BeFalse();
        assignment.DateFrom.Should().Be(TaskWorld.TaskDate);
        assignment.DateTo.Should().Be(TaskWorld.TaskDate.AddDays(1));
        assignment.DepotTimeFrom.Should().Be(AssignmentWorld.DepotFrom);
        assignment.CustomerTimeTo.Should().Be(new TimeOnly(16, 0));
    }

    [Fact]
    public async Task R41_Mit_Datum_gelten_die_Angaben_und_Datum_bis_nie_vor_Datum_von()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var from = TaskWorld.TaskDate.AddDays(2);

        var result = await AddAsync(order, task, new NewTaskAssignment
        {
            ResourceKind = OrderResourceKinds.Employee,
            ResourceId = AssignmentWorld.Employee1,
            DateFrom = from,
            DepotTimeFrom = new TimeOnly(6, 30),
            DepotTimeTo = new TimeOnly(12, 0),
        });

        result.IsSuccess.Should().BeTrue();
        var assignment = _world.Assignments.Of(task).Single();
        assignment.DateFrom.Should().Be(from);
        assignment.DateTo.Should().Be(from);
        assignment.DepotTimeFrom.Should().Be(new TimeOnly(6, 30));
        assignment.CustomerTimeFrom.Should().Be(new TimeOnly(6, 30), "ohne Kundenzeit gilt die Depot-Zeit (R-30)");
    }

    [Fact]
    public async Task Fahrzeug_erhaelt_seinen_Fahrzeugtyp_als_Faehigkeit()
    {
        _world.ResourcesAre(new OrderResourceReference(OrderResourceKinds.Vehicle, AssignmentWorld.Vehicle1, true, null, AssignmentWorld.VehicleType));
        var order = _world.AddOrder();
        var task = _world.AddTask(order);

        var result = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Vehicle, ResourceId = AssignmentWorld.Vehicle1 });

        result.IsSuccess.Should().BeTrue();
        _world.Assignments.Of(task).Single().FunctionId.Should().Be(AssignmentWorld.VehicleType);
    }

    [Fact]
    public async Task Unbekannte_oder_inaktive_Ressource_wird_abgelehnt()
    {
        _world.ResourcesAre(new OrderResourceReference(OrderResourceKinds.Employee, AssignmentWorld.Employee2, false, null, null));
        var order = _world.AddOrder();
        var task = _world.AddTask(order);

        var unknown = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1 });
        var inactive = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee2 });

        AssignmentWorld.RuleOf(unknown).Should().Be(OrderAssignmentRules.ResourceNotFound);
        AssignmentWorld.RuleOf(inactive).Should().Be(OrderAssignmentRules.ResourceInactive);
        _world.Assignments.Of(task).Should().BeEmpty();
    }

    [Fact]
    public async Task Dieselbe_Ressource_zweimal_in_derselben_Etappe_wird_abgelehnt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);

        var result = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1 });

        AssignmentWorld.RuleOf(result).Should().Be(OrderAssignmentRules.Duplicate);
    }

    [Fact]
    public async Task Ueberschneidung_mit_anderer_Etappe_warnt_sperrt_aber_nicht()
    {
        var order = _world.AddOrder();
        var other = _world.AddTask(order, 1);
        var busy = _world.Assign(other, OrderResourceKinds.Employee, AssignmentWorld.Employee1, depotFrom: new TimeOnly(12, 0), depotTo: new TimeOnly(18, 0));
        _world.Assign(other, OrderResourceKinds.Employee, AssignmentWorld.Employee2, depotFrom: new TimeOnly(17, 0), depotTo: new TimeOnly(19, 0));
        var task = _world.AddTask(order, 2);

        var first = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1 });
        var second = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee2 });

        first.IsSuccess.Should().BeTrue();
        first.Value.Overlaps.Should().ContainSingle().Which.AssignmentId.Should().Be(busy.Id.Value);
        second.IsSuccess.Should().BeTrue();
        second.Value.Overlaps.Should().BeEmpty("17:00 bis 19:00 berührt das Fenster 07:00 bis 17:00 nur");
        _world.Assignments.Of(task).Should().HaveCount(2);
    }

    [Fact]
    public async Task R36_Disponierte_Etappe_nimmt_keine_Zuteilung_an()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, state: new OrderTaskState(25, IsLocked: true));

        var result = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1 });

        AssignmentWorld.RuleOf(result).Should().Be("order.task.not_editable");
    }

    [Fact]
    public async Task Ohne_Aenderungsrecht_oder_bei_gesperrtem_Auftrag_keine_Zuteilung()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.User = TaskTestUser.Reader();

        var withoutRight = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1 });

        _world.User = TaskTestUser.Editor();
        _world.Base.Guard.Outcome = Result.Fail(new BusinessRuleError("Das Dossier ist abgeschlossen."));
        var locked = await AddAsync(order, task, new NewTaskAssignment { ResourceKind = OrderResourceKinds.Employee, ResourceId = AssignmentWorld.Employee1 });

        withoutRight.HasError<ForbiddenError>().Should().BeTrue();
        locked.IsFailed.Should().BeTrue();
        _world.Assignments.Of(task).Should().BeEmpty();
    }

    [Fact]
    public async Task Faehigkeit_aendern_prueft_die_Versionsmarke()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var assignment = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);

        var stale = await _world.FunctionHandler().Handle(
            new UpdateTaskAssignmentFunction(order.Id.Value, task.Id.Value, assignment.Id.Value, assignment.Version + 1, TaskWorld.Function),
            CancellationToken.None);
        var fresh = await _world.FunctionHandler().Handle(
            new UpdateTaskAssignmentFunction(order.Id.Value, task.Id.Value, assignment.Id.Value, assignment.Version, TaskWorld.Function),
            CancellationToken.None);

        stale.HasError<ConflictError>().Should().BeTrue();
        fresh.IsSuccess.Should().BeTrue();
        assignment.FunctionId.Should().Be(TaskWorld.Function);
    }

    [Fact]
    public async Task Geschuetzte_Zuteilung_laesst_sich_nicht_loeschen_andere_schon()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var normal = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);
        var guarded = _world.Assign(task, OrderResourceKinds.Vehicle, AssignmentWorld.Vehicle1, scheduleState: 2);

        var removed = await _world.DeleteHandler().Handle(
            new DeleteTaskAssignment(order.Id.Value, task.Id.Value, normal.Id.Value, normal.Version), CancellationToken.None);
        var refused = await _world.DeleteHandler().Handle(
            new DeleteTaskAssignment(order.Id.Value, task.Id.Value, guarded.Id.Value, guarded.Version), CancellationToken.None);

        removed.IsSuccess.Should().BeTrue();
        normal.IsDeleted.Should().BeTrue();
        AssignmentWorld.RuleOf(refused).Should().Be(OrderAssignmentRules.Protected);
        guarded.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Liste_zeigt_nur_lebende_Zuteilungen_der_Etappe()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 1);
        var other = _world.AddTask(order, 2);
        var kept = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);
        _world.Assignments.Remove(_world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee2));
        _world.Assign(other, OrderResourceKinds.Vehicle, AssignmentWorld.Vehicle1);
        _world.User = TaskTestUser.Reader();

        var result = await _world.ListHandler().Handle(new ListTaskAssignments(order.Id.Value, task.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Id.Should().Be(kept.Id.Value);
    }

    [Fact]
    public async Task Belegte_Ressourcen_nach_Zeitraum_Fenster_und_Art()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var morning = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1, depotFrom: new TimeOnly(7, 0), depotTo: new TimeOnly(12, 0));
        _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee2, depotFrom: new TimeOnly(13, 0), depotTo: new TimeOnly(18, 0));
        var vehicle = _world.Assign(task, OrderResourceKinds.Vehicle, AssignmentWorld.Vehicle1, depotFrom: new TimeOnly(7, 0), depotTo: new TimeOnly(18, 0));
        _world.User = TaskTestUser.Reader();

        var forenoon = await _world.BusyHandler().Handle(
            new ListBusyResources(TaskWorld.TaskDate, TaskWorld.TaskDate, new TimeOnly(8, 0), new TimeOnly(12, 0)), CancellationToken.None);
        var vehicles = await _world.BusyHandler().Handle(
            new ListBusyResources(TaskWorld.TaskDate, TaskWorld.TaskDate, Kind: OrderResourceKinds.Vehicle), CancellationToken.None);
        var nextDay = await _world.BusyHandler().Handle(
            new ListBusyResources(TaskWorld.TaskDate.AddDays(1), TaskWorld.TaskDate.AddDays(1)), CancellationToken.None);

        forenoon.Value.Select(entry => entry.AssignmentId).Should().BeEquivalentTo(new[] { morning.Id.Value, vehicle.Id.Value });
        vehicles.Value.Should().ContainSingle().Which.ResourceId.Should().Be(AssignmentWorld.Vehicle1);
        nextDay.Value.Should().BeEmpty();
    }

    [Fact]
    public void Validator_lehnt_unvollstaendige_Angaben_ab()
    {
        var validator = new AddTaskAssignmentValidator();

        var kind = validator.Validate(new AddTaskAssignment(Guid.NewGuid(), Guid.NewGuid(), new NewTaskAssignment { ResourceKind = 7, ResourceId = Guid.NewGuid() }));
        var timeWithoutDate = validator.Validate(new AddTaskAssignment(Guid.NewGuid(), Guid.NewGuid(), new NewTaskAssignment
        {
            ResourceKind = OrderResourceKinds.Employee,
            ResourceId = Guid.NewGuid(),
            DepotTimeFrom = new TimeOnly(7, 0),
            DepotTimeTo = new TimeOnly(9, 0),
        }));
        var offRaster = validator.Validate(new AddTaskAssignment(Guid.NewGuid(), Guid.NewGuid(), new NewTaskAssignment
        {
            ResourceKind = OrderResourceKinds.Employee,
            ResourceId = Guid.NewGuid(),
            DateFrom = TaskWorld.TaskDate,
            DepotTimeFrom = new TimeOnly(7, 10),
            DepotTimeTo = new TimeOnly(9, 0),
        }));

        kind.IsValid.Should().BeFalse();
        timeWithoutDate.IsValid.Should().BeFalse();
        offRaster.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Belegung_umfasst_hoechstens_400_Tage()
    {
        var validator = new ListBusyResourcesValidator();

        validator.Validate(new ListBusyResources(TaskWorld.TaskDate, TaskWorld.TaskDate.AddDays(400))).IsValid.Should().BeTrue();
        validator.Validate(new ListBusyResources(TaskWorld.TaskDate, TaskWorld.TaskDate.AddDays(401))).IsValid.Should().BeFalse();
        validator.Validate(new ListBusyResources(TaskWorld.TaskDate, TaskWorld.TaskDate, new TimeOnly(9, 0), null)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Disponieren_verlangt_vorlaeufig_das_Aenderungsrecht_C049()
    {
        OrderSchedulingPermission.Required.Should().Be(OrderPermissions.Edit);
    }
}
