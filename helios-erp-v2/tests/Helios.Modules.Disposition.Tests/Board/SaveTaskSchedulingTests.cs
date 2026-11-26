using FluentAssertions;
using FluentResults;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Disposition.Tests.Board;

/// <summary>
/// <see cref="SaveTaskScheduling"/> (Entwurf Disposition 4.2, 4.3, 5.2, 5.3, 8.3): Recht, Bereich,
/// Versionsmarke, Regeln R-12 bis R-20 und R-25, Konflikte R-22/R-24, dann genau ein Schreibaufruf
/// des Auftrags.
/// </summary>
public sealed class SaveTaskSchedulingTests
{
    private static readonly Guid Location = Guid.Parse("0193a5c0-0000-7000-8000-00000000a0c1");

    private readonly BoardWorld _world = new();

    private static BoardResourceChange Anna(TimeOnly? from = null, TimeOnly? to = null, bool leader = false) =>
        BoardWorld.Change(DispoResourceKinds.Employee, BoardWorld.Anna, BoardWorld.Mover, from, to, leader);

    private static BoardResourceChange Lorry() => BoardWorld.Change(DispoResourceKinds.Vehicle, BoardWorld.Lorry, BoardWorld.Truck);

    // ---- Recht, Bereich, Versionsmarke ---------------------------------------------------------

    [Fact]
    public async Task Ohne_Recht_zum_Aendern_wird_nichts_gespeichert()
    {
        _world.User = BoardTestUser.Viewer();
        var task = _world.AddTask();

        var result = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Locked, task, Anna()));

        result.HasError<ForbiddenError>().Should().BeTrue();
        _world.Orders.Applied.Should().BeEmpty();
    }

    [Fact]
    public async Task Unbekannte_Etappe_fremder_Bereich_und_veraltete_Marke_werden_abgelehnt()
    {
        var foreign = _world.AddTask(department: BoardWorld.Foreign);
        var own = _world.AddTask();
        var missing = own with { TaskId = Guid.NewGuid() };

        var notFound = await _world.SaveAsync(missing, BoardWorld.TaskChange(BoardTaskMode.Temporary, own, Anna()));
        var refused = await _world.SaveAsync(foreign, BoardWorld.TaskChange(BoardTaskMode.Temporary, foreign, Anna()));
        var stale = await _world.SaveAsync(own, BoardWorld.TaskChange(BoardTaskMode.Temporary, own, Anna()), version: own.Version - 1);

        notFound.HasError<NotFoundError>().Should().BeTrue();
        refused.HasError<ForbiddenError>().Should().BeTrue();
        BoardWorld.RuleOf(refused).Should().Be(BoardRules.DepartmentNotAllowed);
        stale.HasError<ConflictError>().Should().BeTrue();
        _world.Orders.Applied.Should().BeEmpty();
    }

    [Fact]
    public async Task Administrator_speichert_auch_im_fremden_Bereich()
    {
        _world.User = BoardTestUser.Administrator();
        var foreign = _world.AddTask(department: BoardWorld.Foreign);

        var result = await _world.SaveAsync(foreign, BoardWorld.TaskChange(BoardTaskMode.Temporary, foreign));

        result.IsSuccess.Should().BeTrue();
    }

    // ---- Regeln --------------------------------------------------------------------------------

    [Fact]
    public async Task R12_Rueckgemeldete_Etappe_laesst_sich_nicht_aendern()
    {
        var task = _world.AddTask(status: 30, locked: true);

        var result = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Locked, task, Anna()));

        BoardWorld.RuleOf(result).Should().Be(BoardRules.Beyond);
        _world.Orders.Applied.Should().BeEmpty();
    }

    [Fact]
    public async Task R13_Zuteilung_ohne_Funktion_wird_abgelehnt()
    {
        var task = _world.AddTask();

        var result = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, BoardWorld.Change(1, BoardWorld.Anna, null)));

        BoardWorld.RuleOf(result).Should().Be(BoardRules.FunctionRequired);
    }

    [Fact]
    public async Task R14_Hoechstens_ein_Teamleiter_und_nur_Personen()
    {
        var task = _world.AddTask();
        var beat = BoardWorld.Change(1, BoardWorld.Beat, BoardWorld.Driver, leader: true);
        var lorryLeads = Lorry() with { IsLeader = true };

        var two = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna(leader: true), beat));
        var vehicle = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, lorryLeads));
        var one = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna(leader: true), Lorry()));

        BoardWorld.RuleOf(two).Should().Be(BoardRules.LeaderSingle);
        BoardWorld.RuleOf(vehicle).Should().Be(BoardRules.LeaderSingle);
        one.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(8, 0, 7, 0)]
    [InlineData(8, 10, 12, 0)]
    [InlineData(8, 0, 8, 0)]
    public async Task R15_Zeit_der_Zuteilung_Start_vor_Ende_im_Raster(int fromHour, int fromMinute, int toHour, int toMinute)
    {
        var task = _world.AddTask();

        var result = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna(new TimeOnly(fromHour, fromMinute), new TimeOnly(toHour, toMinute))));
        var half = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna(new TimeOnly(8, 0), null)));

        BoardWorld.RuleOf(result).Should().Be(BoardRules.TimeWindow);
        BoardWorld.RuleOf(half).Should().Be(BoardRules.TimeWindow);
    }

    [Fact]
    public async Task R19_Sperren_verlangt_Zuteilung_und_Depot_Zeit()
    {
        var task = _world.AddTask();
        var untimed = _world.AddTask(timed: false);

        var empty = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Locked, task));
        var noTime = await _world.SaveAsync(untimed, BoardWorld.TaskChange(BoardTaskMode.Locked, untimed, Anna()));
        var temporary = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task));

        BoardWorld.RuleOf(empty).Should().Be(BoardRules.LockIncomplete);
        BoardWorld.RuleOf(noTime).Should().Be(BoardRules.LockIncomplete);
        temporary.IsSuccess.Should().BeTrue("«Tmp» verlangt keine Zuteilung");
    }

    [Fact]
    public async Task R25_Dieselbe_Ressource_zweimal_wird_abgelehnt()
    {
        var task = _world.AddTask();

        var result = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna(), Anna(new TimeOnly(8, 0), new TimeOnly(9, 0))));

        BoardWorld.RuleOf(result).Should().Be(BoardRules.DuplicateResource);
    }

    [Fact]
    public async Task Datum_einer_gesperrten_Etappe_laesst_sich_nur_bei_Status_25_verschieben()
    {
        var dispatched = _world.AddTask(status: 25, locked: true);
        var printed = _world.AddTask(status: 26, locked: true);
        var moved = BoardWorld.Day.AddDays(2);

        var allowed = await _world.SaveAsync(dispatched, BoardWorld.TaskChange(BoardTaskMode.Locked, dispatched, Anna()) with { DateFrom = moved });
        var refused = await _world.SaveAsync(printed, BoardWorld.TaskChange(BoardTaskMode.Locked, printed, Anna()) with { DateFrom = moved });
        var sameDay = await _world.SaveAsync(printed, BoardWorld.TaskChange(BoardTaskMode.Locked, printed, Anna()) with { DateTo = printed.DateFrom });

        allowed.IsSuccess.Should().BeTrue();
        BoardWorld.RuleOf(refused).Should().Be(BoardRules.Locked);
        sameDay.IsSuccess.Should().BeTrue("«Datum bis» am selben Tag ist keine Verschiebung");
        _world.Orders.Applied.Should().HaveCount(2);
        _world.Orders.Applied[0].Scheduling.DateFrom.Should().Be(moved);
        _world.Orders.Applied[1].Scheduling.DateTo.Should().BeNull();
    }

    // ---- Was der Auftrag erhält ----------------------------------------------------------------

    [Fact]
    public async Task Sperren_uebergibt_Datum_Zeiten_Kennzeichen_und_alle_Zuteilungen()
    {
        var task = _world.AddTask();
        var change = BoardWorld.TaskChange(
            BoardTaskMode.Locked,
            task,
            Anna(new TimeOnly(8, 0), new TimeOnly(12, 0), leader: true) with { IsNotified = true, SmsStatus = 1, SmsRemarks = "bitte pünktlich", Mobile = "+41 79 000 00 00", LocationId = Location },
            Lorry()) with
        {
            DispoLocationId = Location,
            TransferStatus = 1,
            IsOpportunitySlip = true,
        };

        var result = await _world.SaveAsync(task, change);

        result.IsSuccess.Should().BeTrue();
        result.Value.Conflicts.Should().BeEmpty();
        var (taskId, version, scheduling) = _world.Orders.Applied.Should().ContainSingle().Subject;
        taskId.Should().Be(task.TaskId);
        version.Should().Be(task.Version);
        scheduling.Mode.Should().Be(DispoSchedulingMode.Locked);
        scheduling.DateFrom.Should().Be(task.DateFrom);
        scheduling.DateTo.Should().BeNull();
        scheduling.DepotTimeFrom.Should().Be(BoardWorld.Seven);
        scheduling.DepotTimeTo.Should().Be(BoardWorld.Five);
        scheduling.CustomerTimeFrom.Should().Be(new TimeOnly(8, 0));
        scheduling.CustomerTimeTo.Should().Be(new TimeOnly(16, 0));
        scheduling.DispoLocationId.Should().Be(Location);
        scheduling.TransferStatus.Should().Be(1);
        scheduling.IsOpportunitySlip.Should().BeTrue();
        scheduling.Resources.Should().BeEquivalentTo(
        [
            new DispoScheduledResource
            {
                ResourceKind = 1, ResourceId = BoardWorld.Anna, FunctionId = BoardWorld.Mover, TimeFrom = new TimeOnly(8, 0), TimeTo = new TimeOnly(12, 0),
                IsLeader = true, IsBroken = true, SmsStatus = 1, SmsRemarks = "bitte pünktlich", Mobile = "+41 79 000 00 00", LocationId = Location,
            },
            new DispoScheduledResource { ResourceKind = 2, ResourceId = BoardWorld.Lorry, FunctionId = BoardWorld.Truck },
        ]);
    }

    [Fact]
    public async Task G1_SMS_Felder_bleiben_ohne_Angabe_wie_der_Auftrag_sie_fuehrt_und_R20_ein_gesendeter_Status_bleibt()
    {
        var sent = BoardWorld.Assignment(1, BoardWorld.Anna, BoardWorld.Mover) with { SmsStatus = 3, SmsRemarks = "kommt später", Mobile = "+41 79 111 11 11", IsBroken = true };
        var marked = BoardWorld.Assignment(1, BoardWorld.Beat, BoardWorld.Driver) with { SmsStatus = 1 };
        var task = _world.AddTask(status: 25, locked: true, assignments: [sent, marked]);
        var beat = BoardWorld.Change(1, BoardWorld.Beat, BoardWorld.Driver) with { SmsStatus = 0, SmsRemarks = string.Empty };

        await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Locked, task, Anna() with { SmsStatus = 0, IsNotified = true }, beat));

        var resources = _world.Orders.Applied.Single().Scheduling.Resources!;
        resources[0].SmsStatus.Should().Be(3, "R-20: ab «gesendet» schaltet die Tafel nicht mehr um");
        resources[0].SmsRemarks.Should().Be("kommt später");
        resources[0].Mobile.Should().Be("+41 79 111 11 11");
        resources[0].IsBroken.Should().BeTrue();
        resources[1].SmsStatus.Should().Be(0);
        resources[1].SmsRemarks.Should().BeEmpty("eine leere Bemerkung ist eine Angabe");
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 0, 0)]
    [InlineData(0, 4, 0)]
    [InlineData(2, 0, 2)]
    [InlineData(5, 1, 5)]
    public void R20_SMS_Kennzeichen_wechselt_nur_zwischen_0_und_1(int current, int wanted, int expected)
    {
        var before = BoardWorld.Assignment(1, BoardWorld.Anna, BoardWorld.Mover) with { SmsStatus = current };

        BoardScheduling.SmsStatus(before, wanted).Should().Be(expected);
        BoardScheduling.SmsStatus(null, wanted).Should().Be(wanted is 0 or 1 ? wanted : 0);
    }

    [Fact]
    public async Task R16_Zuteilungen_mit_der_Zeit_der_Etappe_folgen_abweichende_behalten_ihre_Zeit()
    {
        var follows = BoardWorld.Assignment(1, BoardWorld.Anna, BoardWorld.Mover);
        var own = BoardWorld.Assignment(1, BoardWorld.Beat, BoardWorld.Driver, from: new TimeOnly(9, 0), to: new TimeOnly(11, 0));
        var task = _world.AddTask(temporary: true, assignments: [follows, own]);
        var change = BoardWorld.TaskChange(
            BoardTaskMode.Temporary,
            task,
            Anna(BoardWorld.Seven, BoardWorld.Five),
            BoardWorld.Change(1, BoardWorld.Beat, BoardWorld.Driver, new TimeOnly(9, 0), new TimeOnly(11, 0))) with
        {
            DepotTimeFrom = new TimeOnly(6, 0),
            DepotTimeTo = new TimeOnly(15, 0),
            CustomerTimeFrom = new TimeOnly(7, 0),
            CustomerTimeTo = new TimeOnly(14, 0),
        };

        await _world.SaveAsync(task, change);

        var resources = _world.Orders.Applied.Single().Scheduling.Resources!;
        resources[0].TimeFrom.Should().BeNull("die Zuteilung folgt der neuen Zeit der Etappe");
        resources[0].TimeTo.Should().BeNull();
        resources[1].TimeFrom.Should().Be(new TimeOnly(9, 0));
        resources[1].TimeTo.Should().Be(new TimeOnly(11, 0));
    }

    [Fact]
    public async Task R17_Zeitaenderung_an_einer_freien_Etappe_setzt_Tmp_ohne_Aenderung_bleibt_sie_frei()
    {
        var task = _world.AddTask();
        var other = _world.AddTask();

        await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Reset, task, Anna()) with { DepotTimeFrom = new TimeOnly(6, 0) });
        await _world.SaveAsync(other, BoardWorld.TaskChange(BoardTaskMode.Reset, other, Anna()) with { IsOpportunitySlip = true });

        _world.Orders.Applied[0].Scheduling.Mode.Should().Be(DispoSchedulingMode.Temporary);
        _world.Orders.Applied[0].Scheduling.DepotTimeFrom.Should().Be(new TimeOnly(6, 0));
        _world.Orders.Applied[0].Scheduling.Resources.Should().ContainSingle();
        var released = _world.Orders.Applied[1].Scheduling;
        released.Mode.Should().Be(DispoSchedulingMode.Reset);
        released.DateFrom.Should().BeNull("beim Freigeben bleiben Datum und Zeiten");
        released.Resources.Should().BeNull("der Auftrag nimmt beim Freigeben alle Zuteilungen zurück");
        released.IsOpportunitySlip.Should().BeTrue();
    }

    [Fact]
    public async Task Zeit_festlegen_bringt_eine_Etappe_ohne_Zeit_an_den_gewaehlten_Tag()
    {
        var wish = BoardWorld.Assignment(1, BoardWorld.Anna, BoardWorld.Mover, wish: true, scheduleState: 0) with { DepotTimeFrom = null, DepotTimeTo = null, CustomerTimeFrom = null, CustomerTimeTo = null };
        var task = _world.AddTask(date: BoardWorld.Day.AddDays(-200), timed: false, assignments: [wish]);
        var change = BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna()) with { DateFrom = BoardWorld.Day, DepotTimeFrom = BoardWorld.Seven, DepotTimeTo = new TimeOnly(18, 0) };

        var result = await _world.SaveAsync(task, change);

        result.IsSuccess.Should().BeTrue();
        var scheduling = _world.Orders.Applied.Single().Scheduling;
        scheduling.Mode.Should().Be(DispoSchedulingMode.Temporary);
        scheduling.DateFrom.Should().Be(BoardWorld.Day);
        scheduling.DepotTimeTo.Should().Be(new TimeOnly(18, 0));
        scheduling.Resources.Should().ContainSingle().Which.TimeFrom.Should().BeNull();
    }

    [Fact]
    public async Task R20_Abgeschlossene_Uebertragung_bleibt()
    {
        var task = _world.Replace(_world.AddTask(status: 25, locked: true), entry => entry with { TransferStatus = 54 });

        await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Locked, task, Anna()) with { TransferStatus = 0 });

        _world.Orders.Applied.Single().Scheduling.TransferStatus.Should().Be(54);
    }

    // ---- Konflikte (R-22, R-24) ----------------------------------------------------------------

    [Fact]
    public async Task Konflikt_ohne_Bestaetigung_wird_mit_der_Liste_abgelehnt_mit_Bestaetigung_gespeichert()
    {
        var task = _world.AddTask();
        _world.Resources.Absences.Add(new DispoAbsence(1, BoardWorld.Anna, BoardWorld.Day, null, null, 9));
        var change = BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna(), Lorry());

        var refused = await _world.SaveAsync(task, change);
        var appliedAfterRefusal = _world.Orders.Applied.Count;
        var accepted = await _world.SaveAsync(task, change, accept: true);

        BoardWorld.RuleOf(refused).Should().Be(BoardRules.Conflicts);
        var listed = refused.Errors[0].Metadata[BoardRules.ConflictsMetadataKey].Should().BeAssignableTo<IReadOnlyList<BoardConflictDto>>().Subject;
        listed.Should().ContainSingle().Which.Should().Be(new BoardConflictDto(1, BoardWorld.Anna, "absence_full_day", BoardWorld.Day, null, null, null, "Muster Anna: Ausfall am 01.12.2026 (ganzer Tag)."));
        refused.Errors[0].Metadata[BoardRules.CanAcceptMetadataKey].Should().Be(true);
        appliedAfterRefusal.Should().Be(0);
        accepted.IsSuccess.Should().BeTrue();
        accepted.Value.Conflicts.Should().ContainSingle().Which.Kind.Should().Be("absence_full_day");
        _world.Orders.Applied.Should().ContainSingle();
    }

    [Fact]
    public async Task Andere_Zuteilung_und_Absenz_mit_Zeit_zaehlen_nur_wenn_sich_die_Fenster_schneiden()
    {
        var task = _world.AddTask();
        var other = _world.AddTask(department: BoardWorld.Foreign);
        _world.AddDetail(other);
        _world.Orders.Busy.Add(new DispoBusy(Guid.NewGuid(), task.TaskId, 1, BoardWorld.Anna, BoardWorld.Day, BoardWorld.Day, BoardWorld.Seven, BoardWorld.Five, false, true));
        _world.Orders.Busy.Add(new DispoBusy(Guid.NewGuid(), other.TaskId, 1, BoardWorld.Anna, BoardWorld.Day, BoardWorld.Day, new TimeOnly(16, 0), new TimeOnly(19, 0), true, false));
        _world.Orders.Busy.Add(new DispoBusy(Guid.NewGuid(), other.TaskId, 2, BoardWorld.Lorry, BoardWorld.Day, BoardWorld.Day, BoardWorld.Five, new TimeOnly(19, 0), false, true));
        _world.Resources.Absences.Add(new DispoAbsence(2, BoardWorld.Lorry, BoardWorld.Day, new TimeOnly(5, 0), BoardWorld.Seven, 1));
        _world.Resources.Absences.Add(new DispoAbsence(1, BoardWorld.Beat, BoardWorld.Day, new TimeOnly(10, 0), new TimeOnly(11, 0), 2));

        var result = await _world.SaveAsync(task, BoardWorld.TaskChange(
            BoardTaskMode.Temporary,
            task,
            Anna(),
            Lorry(),
            BoardWorld.Change(1, BoardWorld.Beat, BoardWorld.Driver, new TimeOnly(11, 0), new TimeOnly(12, 0))));

        var listed = (IReadOnlyList<BoardConflictDto>)result.Errors[0].Metadata[BoardRules.ConflictsMetadataKey];
        var only = listed.Should().ContainSingle("Fenster, die sich nur berühren, schneiden sich nicht; die eigene Etappe zählt nicht").Subject;
        only.Kind.Should().Be("assignment");
        only.OtherTaskId.Should().Be(other.TaskId);
        only.Text.Should().Be($"Muster Anna: Wunsch in Auftrag {BoardText.TaskLabel(other.OrderNumber, 1)} am 01.12.2026 von 16:00 bis 19:00.");
    }

    [Fact]
    public async Task Nicht_aktive_neue_Ressource_laesst_sich_nicht_bestaetigen_eine_bestehende_bleibt()
    {
        var retired = Guid.NewGuid();
        _world.Resources.Staff.Add(new DispoStaff(retired, "Ehemalig Emil", 14, BoardWorld.Department, 1, BoardWorld.Mover, 0, 0, string.Empty, false));
        var fresh = _world.AddTask();
        var old = _world.AddTask(temporary: true, assignments: [BoardWorld.Assignment(1, retired, BoardWorld.Mover)]);
        var emil = BoardWorld.Change(1, retired, BoardWorld.Mover);

        var refused = await _world.SaveAsync(fresh, BoardWorld.TaskChange(BoardTaskMode.Temporary, fresh, emil), accept: true);
        var kept = await _world.SaveAsync(old, BoardWorld.TaskChange(BoardTaskMode.Temporary, old, emil));

        BoardWorld.RuleOf(refused).Should().Be(BoardRules.Conflicts);
        refused.Errors[0].Metadata[BoardRules.CanAcceptMetadataKey].Should().Be(false);
        refused.Errors[0].Message.Should().Contain("Ehemalig Emil ist nicht aktiv");
        kept.IsSuccess.Should().BeTrue("R-22 e trifft nur neue Zuteilungen");
    }

    [Fact]
    public async Task Einstellung_Block_lehnt_Konflikte_auch_mit_Bestaetigung_ab()
    {
        _world.Options = _world.Options with { ConflictPolicy = DispositionConflictPolicy.Block };
        var task = _world.AddTask();
        _world.Resources.Absences.Add(new DispoAbsence(1, BoardWorld.Anna, BoardWorld.Day, null, null, 9));

        var result = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna()), accept: true);

        BoardWorld.RuleOf(result).Should().Be(BoardRules.Conflicts);
        result.Errors[0].Metadata[BoardRules.CanAcceptMetadataKey].Should().Be(false);
        _world.Orders.Applied.Should().BeEmpty();
    }

    [Fact]
    public async Task Agentur_Ressource_ausserhalb_ihres_Zeitraums_warnt()
    {
        var temp = Guid.NewGuid();
        _world.Resources.Agency.Add(new DispoAgencyResource(3, temp, 1, "Temp Tina", null, "Agentur A", BoardWorld.Mover, false, true, BoardWorld.Department, [new DispoPeriod(BoardWorld.Day.AddDays(-9), BoardWorld.Day.AddDays(-1))]));
        var task = _world.AddTask();

        var result = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, BoardWorld.Change(3, temp, BoardWorld.Mover)));

        var listed = (IReadOnlyList<BoardConflictDto>)result.Errors[0].Metadata[BoardRules.ConflictsMetadataKey];
        listed.Should().ContainSingle().Which.Should().Be(new BoardConflictDto(3, temp, "agency_period", BoardWorld.Day, null, null, null, "Temp Tina: am 01.12.2026 ausserhalb des Gültigkeitszeitraums der Agentur-Ressource."));
    }

    [Fact]
    public async Task Fehler_des_Auftrags_gehen_unveraendert_an_die_Oberflaeche()
    {
        var task = _world.AddTask();
        _world.Orders.ApplyResults[task.TaskId] = Result.Fail(new ConflictError("Die Bestellung wurde inzwischen von jemand anderem geändert."));

        var result = await _world.SaveAsync(task, BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna()));

        result.HasError<ConflictError>().Should().BeTrue();
        result.Errors[0].Message.Should().Be("Die Bestellung wurde inzwischen von jemand anderem geändert.");
    }

    [Fact]
    public async Task Ohne_angeschlossenen_Auftrag_scheitert_das_Speichern_mit_dem_Fehler_des_Ports()
    {
        var task = _world.AddTask();
        var handler = new SaveTaskSchedulingHandler(_world.Orders, new UnavailableBoardTaskLookup(), _world.Resources, _world.Names, _world.Options, _world.User);

        var result = await handler.Handle(new SaveTaskScheduling(task.TaskId, task.Version, BoardWorld.TaskChange(BoardTaskMode.Temporary, task), false), CancellationToken.None);

        BoardWorld.RuleOf(result).Should().Be("integration.board_task_lookup.unavailable");
        _world.Orders.Applied.Should().BeEmpty();
    }

    [Fact]
    public void Eingaben_werden_geprueft()
    {
        var validator = new SaveTaskSchedulingValidator();
        var task = _world.AddTask();
        var change = BoardWorld.TaskChange(BoardTaskMode.Temporary, task, Anna());
        SaveTaskScheduling With(BoardTaskChange value) => new(task.TaskId, task.Version, value, false);

        validator.Validate(With(change)).IsValid.Should().BeTrue();
        validator.Validate(new SaveTaskScheduling(Guid.Empty, 1, change, false)).IsValid.Should().BeFalse();
        validator.Validate(new SaveTaskScheduling(task.TaskId, 1, null!, false)).IsValid.Should().BeFalse();
        validator.Validate(With(change with { Mode = (BoardTaskMode)9 })).IsValid.Should().BeFalse();
        validator.Validate(With(change with { DateFrom = default })).IsValid.Should().BeFalse();
        validator.Validate(With(change with { DateTo = task.DateFrom.AddDays(-1) })).IsValid.Should().BeFalse();
        validator.Validate(With(change with { DateTo = task.DateFrom.AddDays(93) })).IsValid.Should().BeFalse();
        validator.Validate(With(change with { DepotTimeTo = null })).IsValid.Should().BeFalse();
        validator.Validate(With(change with { TransferStatus = -1 })).IsValid.Should().BeFalse();
        validator.Validate(With(change with { Resources = [BoardWorld.Change(5, BoardWorld.Anna, BoardWorld.Mover)] })).IsValid.Should().BeFalse();
        validator.Validate(With(change with { Resources = [BoardWorld.Change(1, Guid.Empty, BoardWorld.Mover)] })).IsValid.Should().BeFalse();
        validator.Validate(With(change with { Resources = null! })).IsValid.Should().BeTrue("ohne Liste hat die Etappe keine Zuteilungen");
    }
}
