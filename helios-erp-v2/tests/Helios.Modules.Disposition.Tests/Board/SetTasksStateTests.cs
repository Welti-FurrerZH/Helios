using FluentAssertions;
using FluentResults;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Disposition.Tests.Board;

/// <summary>
/// <see cref="SetTasksState"/> («Auftrag disponieren», «Auftragsstatus zurücksetzen»; Entwurf
/// Disposition 5.2, F-06) und <see cref="CheckBoardConflicts"/> (R-22).
/// </summary>
public sealed class SetTasksStateTests
{
    private readonly BoardWorld _world = new();

    private static DispoAssignment Anna(bool wish = true, int scheduleState = 0) =>
        BoardWorld.Assignment(DispoResourceKinds.Employee, BoardWorld.Anna, BoardWorld.Mover, wish, scheduleState);

    private Task<Result<IReadOnlyList<TaskStateResult>>> SetAsync(BoardTaskMode mode, params DispoTask[] tasks) =>
        _world.StateHandler().Handle(new SetTasksState(tasks.Select(task => new BoardTaskRef(task.TaskId, task.Version)).ToList(), mode), CancellationToken.None);

    // ---- Sammelbefehl --------------------------------------------------------------------------

    [Fact]
    public async Task Disponieren_sperrt_jede_Etappe_mit_ihrem_gespeicherten_Stand_und_meldet_die_uebrigen()
    {
        var location = Guid.NewGuid();
        var own = BoardWorld.Assignment(2, BoardWorld.Lorry, BoardWorld.Truck, wish: true, scheduleState: 0, from: new TimeOnly(9, 0), to: new TimeOnly(11, 0));
        var notified = Anna() with { IsLeader = true, IsBroken = true, SmsStatus = 1, SmsRemarks = "pünktlich", Mobile = "+41 79 111 11 11", LocationId = location };
        var ready = _world.Replace(_world.AddTask(assignments: [notified, own]), task => task with { DispoLocationId = location, IsOpportunitySlip = true });
        var empty = _world.AddTask();
        var locked = _world.AddTask(status: 25, locked: true, assignments: [Anna(false, 1)]);
        var beyond = _world.AddTask(status: 30, locked: true);

        var result = await SetAsync(BoardTaskMode.Locked, ready, empty, locked, beyond);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(entry => (entry.TaskId, entry.Succeeded)).Should().Equal(
            (ready.TaskId, true), (empty.TaskId, false), (locked.TaskId, false), (beyond.TaskId, false));
        result.Value[0].Message.Should().BeNull();
        result.Value[1].Message.Should().Contain("mindestens eine Zuteilung");
        result.Value[2].Message.Should().Contain("ist schon disponiert");
        result.Value[3].Message.Should().Contain("rückgemeldet oder verrechnet");

        var (taskId, version, scheduling) = _world.Orders.Applied.Should().ContainSingle().Subject;
        taskId.Should().Be(ready.TaskId);
        version.Should().Be(ready.Version);
        scheduling.Mode.Should().Be(DispoSchedulingMode.Locked);
        scheduling.DateFrom.Should().BeNull("Datum und Zeiten der Etappe bleiben");
        scheduling.DispoLocationId.Should().Be(location);
        scheduling.IsOpportunitySlip.Should().BeTrue();
        scheduling.TransferStatus.Should().Be(1, "«Disponieren» markiert die Übertragung");
        scheduling.Resources.Should().BeEquivalentTo(
        [
            new DispoScheduledResource
            {
                ResourceKind = 1, ResourceId = BoardWorld.Anna, FunctionId = BoardWorld.Mover, IsLeader = true, IsBroken = true,
                SmsStatus = 1, SmsRemarks = "pünktlich", Mobile = "+41 79 111 11 11", LocationId = location,
            },
            new DispoScheduledResource
            {
                ResourceKind = 2, ResourceId = BoardWorld.Lorry, FunctionId = BoardWorld.Truck, TimeFrom = new TimeOnly(9, 0), TimeTo = new TimeOnly(11, 0),
                SmsRemarks = string.Empty, Mobile = string.Empty,
            },
        ]);
    }

    [Fact]
    public async Task Zuruecksetzen_gibt_disponierte_und_vorlaeufige_Etappen_frei()
    {
        var locked = _world.Replace(_world.AddTask(status: 25, locked: true, assignments: [Anna(false, 1)]), task => task with { TransferStatus = 1, IsOpportunitySlip = true });
        var transferred = _world.Replace(_world.AddTask(temporary: true), task => task with { TransferStatus = 5 });
        var open = _world.AddTask();

        var result = await SetAsync(BoardTaskMode.Reset, locked, transferred, open);

        result.Value.Select(entry => entry.Succeeded).Should().Equal(true, true, false);
        result.Value[2].Message.Should().Contain("ist nicht disponiert");
        _world.Orders.Applied.Should().HaveCount(2);
        var first = _world.Orders.Applied[0].Scheduling;
        first.Mode.Should().Be(DispoSchedulingMode.Reset);
        first.Resources.Should().BeNull();
        first.TransferStatus.Should().Be(0, "die Markierung fällt");
        first.IsOpportunitySlip.Should().BeTrue();
        _world.Orders.Applied[1].Scheduling.TransferStatus.Should().Be(5, "was schon übertragen ist, bleibt");
    }

    [Fact]
    public async Task Vorlaeufig_disponieren_behaelt_den_Uebertragungsstatus()
    {
        var open = _world.AddTask(assignments: [Anna()]);
        var already = _world.AddTask(temporary: true);

        var result = await SetAsync(BoardTaskMode.Temporary, open, already);

        result.Value.Select(entry => entry.Succeeded).Should().Equal(true, false);
        result.Value[1].Message.Should().Contain("schon vorläufig disponiert");
        _world.Orders.Applied.Single().Scheduling.Mode.Should().Be(DispoSchedulingMode.Temporary);
        _world.Orders.Applied.Single().Scheduling.TransferStatus.Should().Be(0);
    }

    [Fact]
    public async Task Unbekannte_veraltete_und_fremde_Etappen_werden_mit_Grund_gemeldet()
    {
        var foreign = _world.AddTask(department: BoardWorld.Foreign, assignments: [Anna()]);
        var stale = _world.AddTask(assignments: [Anna()]);
        var noFunction = _world.AddTask(assignments: [BoardWorld.Assignment(1, BoardWorld.Beat, null, wish: true, scheduleState: 0)]);
        var unknown = Guid.NewGuid();
        var command = new SetTasksState(
            [new BoardTaskRef(unknown, 1), new BoardTaskRef(foreign.TaskId, foreign.Version), new BoardTaskRef(stale.TaskId, stale.Version + 1), new BoardTaskRef(noFunction.TaskId, noFunction.Version)],
            BoardTaskMode.Locked);

        var result = await _world.StateHandler().Handle(command, CancellationToken.None);

        result.Value.Should().OnlyContain(entry => !entry.Succeeded);
        result.Value[0].Message.Should().Be("Die Etappe gibt es nicht (mehr).");
        result.Value[1].Message.Should().Contain("nicht Ihr Bereich");
        result.Value[2].Message.Should().Contain("inzwischen von jemand anderem geändert");
        result.Value[3].Message.Should().Contain("fehlt bei einer Zuteilung die Funktion");
        _world.Orders.Applied.Should().BeEmpty();
    }

    [Fact]
    public async Task Etappe_mit_Konflikten_bleibt_und_wird_mit_den_Konflikten_gemeldet()
    {
        var conflicting = _world.AddTask(assignments: [Anna()]);
        var clean = _world.AddTask(assignments: [BoardWorld.Assignment(1, BoardWorld.Beat, BoardWorld.Driver, wish: true, scheduleState: 0)]);
        _world.Resources.Absences.Add(new DispoAbsence(1, BoardWorld.Anna, BoardWorld.Day, null, null, 9));

        var result = await SetAsync(BoardTaskMode.Locked, conflicting, clean);

        result.Value.Select(entry => entry.Succeeded).Should().Equal(false, true);
        result.Value[0].Message.Should().Contain("Muster Anna: Ausfall am 01.12.2026 (ganzer Tag).").And.Contain("einzeln speichern");
        _world.Orders.Applied.Should().ContainSingle().Which.TaskId.Should().Be(clean.TaskId);
        _world.Resources.AbsenceCalls.Should().Be(1, "derselbe Tag wird je Befehl nur einmal gelesen");
        _world.Orders.BusyCalls.Should().Be(1);
    }

    [Fact]
    public async Task Veraltete_Marke_beim_Auftrag_meldet_die_Etappe_ein_anderer_Fehler_bricht_ab()
    {
        var raced = _world.AddTask(assignments: [Anna()]);
        var fine = _world.AddTask(assignments: [BoardWorld.Assignment(1, BoardWorld.Beat, BoardWorld.Driver, wish: true, scheduleState: 0)]);
        var broken = _world.AddTask(assignments: [BoardWorld.Assignment(2, BoardWorld.Lorry, BoardWorld.Truck, wish: true, scheduleState: 0)]);
        var never = _world.AddTask(temporary: true);
        _world.Orders.ApplyResults[raced.TaskId] = Result.Fail(new ConflictError("Die Bestellung wurde inzwischen geändert."));

        var continued = await SetAsync(BoardTaskMode.Locked, raced, fine);
        _world.Orders.ApplyResults[broken.TaskId] = Result.Fail(new BusinessRuleError("Das Datum liegt nach dem Abschluss des Dossiers."));
        var aborted = await SetAsync(BoardTaskMode.Reset, _world.Replace(broken, task => task with { IsTemporarilyScheduled = true }), never);

        continued.Value.Select(entry => entry.Succeeded).Should().Equal(false, true);
        continued.Value[0].Message.Should().Be("Die Bestellung wurde inzwischen geändert.");
        aborted.IsFailed.Should().BeTrue("der Auftrag könnte die Etappe schon teilweise geändert haben");
        aborted.Errors[0].Message.Should().Be("Das Datum liegt nach dem Abschluss des Dossiers.");
        _world.Orders.Applied.Select(entry => entry.TaskId).Should().Equal(raced.TaskId, fine.TaskId, broken.TaskId);
    }

    [Fact]
    public async Task Ohne_Recht_und_mit_ungueltiger_Liste_geschieht_nichts()
    {
        var task = _world.AddTask(assignments: [Anna()]);
        var validator = new SetTasksStateValidator();
        var reference = new BoardTaskRef(task.TaskId, task.Version);
        _world.User = BoardTestUser.Viewer();

        var result = await SetAsync(BoardTaskMode.Locked, task);

        result.HasError<ForbiddenError>().Should().BeTrue();
        _world.Orders.Applied.Should().BeEmpty();
        validator.Validate(new SetTasksState([reference], BoardTaskMode.Locked)).IsValid.Should().BeTrue();
        validator.Validate(new SetTasksState([], BoardTaskMode.Locked)).IsValid.Should().BeFalse();
        validator.Validate(new SetTasksState(null!, BoardTaskMode.Locked)).IsValid.Should().BeFalse();
        validator.Validate(new SetTasksState([reference, reference], BoardTaskMode.Locked)).IsValid.Should().BeFalse();
        validator.Validate(new SetTasksState([new BoardTaskRef(Guid.Empty, 1)], BoardTaskMode.Locked)).IsValid.Should().BeFalse();
        validator.Validate(new SetTasksState([reference], (BoardTaskMode)7)).IsValid.Should().BeFalse();
        validator.Validate(new SetTasksState(Enumerable.Range(0, 201).Select(_ => new BoardTaskRef(Guid.NewGuid(), 1)).ToList(), BoardTaskMode.Reset)).IsValid.Should().BeFalse();
    }

    // ---- Konflikte prüfen ----------------------------------------------------------------------

    [Fact]
    public async Task Konfliktpruefung_liefert_Ausfall_und_Einsatz_ohne_zu_speichern()
    {
        _world.User = BoardTestUser.Viewer();
        var task = _world.AddTask(assignments: [Anna()]);
        var other = _world.AddTask(department: BoardWorld.Foreign);
        _world.AddDetail(other);
        _world.Orders.Busy.Add(new DispoBusy(Guid.NewGuid(), task.TaskId, 1, BoardWorld.Anna, BoardWorld.Day, BoardWorld.Day, BoardWorld.Seven, BoardWorld.Five, true, false));
        _world.Orders.Busy.Add(new DispoBusy(Guid.NewGuid(), other.TaskId, 1, BoardWorld.Beat, BoardWorld.Day.AddDays(1), BoardWorld.Day.AddDays(1), null, null, false, true));
        _world.Resources.Absences.Add(new DispoAbsence(2, BoardWorld.Lorry, BoardWorld.Day, new TimeOnly(8, 0), new TimeOnly(10, 0), 1));
        var query = new CheckBoardConflicts(
            task.TaskId,
            BoardWorld.Day,
            BoardWorld.Day.AddDays(1),
            [
                BoardWorld.Change(1, BoardWorld.Anna, BoardWorld.Mover),
                BoardWorld.Change(1, BoardWorld.Beat, BoardWorld.Driver, new TimeOnly(8, 0), new TimeOnly(9, 0)),
                BoardWorld.Change(2, BoardWorld.Lorry, null),
            ]);

        var result = await _world.ConflictsHandler().Handle(query, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(
        [
            new BoardConflictDto(1, BoardWorld.Beat, "assignment", BoardWorld.Day.AddDays(1), null, null, other.TaskId, $"Keller Beat: Einsatz in Auftrag {BoardText.TaskLabel(other.OrderNumber, 1)} am 02.12.2026 (ganzer Tag)."),
            new BoardConflictDto(2, BoardWorld.Lorry, "absence", BoardWorld.Day, new TimeOnly(8, 0), new TimeOnly(10, 0), null, "7 MAN: Ausfall am 01.12.2026 von 08:00 bis 10:00."),
        ]);
        _world.Orders.Applied.Should().BeEmpty();
    }

    [Fact]
    public async Task Konfliktpruefung_verlangt_das_Leserecht_und_den_eigenen_Bereich()
    {
        var foreign = _world.AddTask(department: BoardWorld.Foreign);
        var query = new CheckBoardConflicts(foreign.TaskId, BoardWorld.Day, null, [BoardWorld.Change(1, BoardWorld.Anna, BoardWorld.Mover)]);

        var refused = await _world.ConflictsHandler().Handle(query, CancellationToken.None);
        var missing = await _world.ConflictsHandler().Handle(query with { TaskId = Guid.NewGuid() }, CancellationToken.None);
        _world.User = new BoardTestUser();
        var forbidden = await _world.ConflictsHandler().Handle(query, CancellationToken.None);

        BoardWorld.RuleOf(refused).Should().Be(BoardRules.DepartmentNotAllowed);
        missing.HasError<NotFoundError>().Should().BeTrue();
        forbidden.HasError<ForbiddenError>().Should().BeTrue();
    }

    [Fact]
    public async Task Konfliktpruefung_ohne_angeschlossenen_Auftrag_prueft_mit_dem_Bereich_des_Benutzers()
    {
        var temp = Guid.NewGuid();
        _world.Resources.Agency.Add(new DispoAgencyResource(3, temp, 1, "Temp Tina", null, "Agentur A", BoardWorld.Mover, false, false, BoardWorld.Department, [new DispoPeriod(BoardWorld.Day, BoardWorld.Day)]));
        _world.Resources.Absences.Add(new DispoAbsence(1, BoardWorld.Anna, BoardWorld.Day, null, null, 9));
        var query = new CheckBoardConflicts(Guid.NewGuid(), BoardWorld.Day, null, [BoardWorld.Change(1, BoardWorld.Anna, BoardWorld.Mover), BoardWorld.Change(3, temp, BoardWorld.Mover)]);

        var result = await _world.ConflictsHandler(new UnavailableBoardTaskLookup()).Handle(query, CancellationToken.None);

        result.Value.Select(conflict => (conflict.ResourceId, conflict.Kind)).Should().BeEquivalentTo([(BoardWorld.Anna, "absence_full_day"), (temp, "inactive")]);
    }

    [Fact]
    public void Eingaben_der_Konfliktpruefung_werden_geprueft()
    {
        var validator = new CheckBoardConflictsValidator();
        var id = Guid.NewGuid();

        validator.Validate(new CheckBoardConflicts(id, BoardWorld.Day, null, [])).IsValid.Should().BeTrue();
        validator.Validate(new CheckBoardConflicts(Guid.Empty, BoardWorld.Day, null, [])).IsValid.Should().BeFalse();
        validator.Validate(new CheckBoardConflicts(id, default, null, [])).IsValid.Should().BeFalse();
        validator.Validate(new CheckBoardConflicts(id, BoardWorld.Day, BoardWorld.Day.AddDays(-1), [])).IsValid.Should().BeFalse();
        validator.Validate(new CheckBoardConflicts(id, BoardWorld.Day, null, [BoardWorld.Change(0, BoardWorld.Anna, null)])).IsValid.Should().BeFalse();
    }
}
