using FluentAssertions;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Feedback.Tasks;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Feedback.Tasks;

/// <summary>
/// Reiter «Arbeitszeiten», Speichern (Entwurf Rückmeldung 5.7, RF-31 bis RF-48) samt den
/// Berichtigungen gegenüber <c>usp_ORDE_SavePostOrder</c> (F-Rm-01 bis F-Rm-07, A-Rm-06).
/// </summary>
public sealed class SaveTaskReportTests
{
    private const int Employee = OrderResourceKinds.Employee;
    private const int Vehicle = OrderResourceKinds.Vehicle;

    private readonly TaskReportWorld _world = new();

    // ---- Grundablauf und Status (RF-37, Entwurf 3.9) ---------------------------------------------

    [Fact]
    public async Task Erstes_Speichern_legt_die_Rueckmeldung_mit_30_an_und_hebt_Etappe_und_Auftrag()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        var assignment = _world.Assign(task, Employee, TaskReportWorld.Employee1);

        var result = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 8.5m));

        result.IsSuccess.Should().BeTrue();
        var report = _world.Reports.Of(task)!;
        result.Value.Should().Be(report.Id.Value);
        _world.Reports.Adds.Should().Be(1);
        report.Status.Should().Be(30);
        report.IsAutomatic.Should().BeFalse();
        report.Description.Should().Be("Umzug");
        report.DateFrom.Should().Be(TaskReportWorld.Day);
        report.TimeFrom.Should().Be(new TimeOnly(8, 0), "die Rückmeldung schreibt die Kunden-Zeit der Etappe ab");
        report.Revision.Should().Be(1);
        var row = report.Resources.Single();
        row.HoursWorked.Should().Be(8.5m);
        row.Origin.Should().Be(FeedbackOrigins.Screen);
        row.AssignmentId.Should().Be(assignment.Id);
        task.Status.Should().Be(30);
        order.Status.Should().Be(30);
    }

    [Fact]
    public async Task F_Rm_01_Nur_Dienstleistungspositionen_dieser_Etappe_steigen_und_verrechnete_bleiben()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, number: 1, status: 25);
        var otherTask = _world.AddTask(order, number: 2, status: 25);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        var open = _world.AddPosition(order, task);
        var otherTaskService = _world.AddPosition(order, otherTask);
        var transferred = _world.AddPosition(order, task, status: 45);
        var markedInvoiced = _world.AddPosition(order, task, status: 99);
        var invoicedElsewhere = _world.AddPosition(order, otherTask, status: 35);
        var sale = _world.AddPosition(order, task, groupType: 1);

        var result = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 8m));

        result.IsSuccess.Should().BeTrue();
        open.Status.Should().Be(30, "die Dienstleistung der rückgemeldeten Etappe steigt auf 30");
        otherTaskService.Status.Should().Be(15, "das Original setzte auch die Positionen anderer Etappen auf 30");
        transferred.Status.Should().Be(45, "das Original setzte verrechnete Positionen ohne Vergleich auf 30 zurück");
        markedInvoiced.Status.Should().Be(99);
        invoicedElsewhere.Status.Should().Be(35);
        sale.Status.Should().Be(15, "nur Positionen der Art Dienstleistung folgen der Rückmeldung");
        otherTask.Status.Should().Be(25);
    }

    [Fact]
    public async Task RF37_Der_Status_sinkt_durch_das_Rueckmelden_nie()
    {
        var order = _world.AddOrder();
        order.RaiseStatus(35);
        var task = _world.AddTask(order, status: 34);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);

        var result = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 2m));

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(35);
        task.Status.Should().Be(34);
    }

    // ---- Zeilen ohne Stunden (RF-33, F-Rm-04) ----------------------------------------------------

    [Fact]
    public async Task F_Rm_04_Ein_Fahrzeug_nur_mit_Kilometern_wird_gespeichert_und_leere_Zeilen_fallen_weg()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        _world.Assign(task, Vehicle, TaskReportWorld.Vehicle1);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);

        var result = await _world.Save(
            task,
            null,
            TaskReportWorld.Row(Vehicle, TaskReportWorld.Vehicle1, hours: 0m, kilometres: 42m),
            TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 0m),
            TaskReportWorld.Row(Employee, Guid.Empty));

        result.IsSuccess.Should().BeTrue();
        var row = _world.Reports.Of(task)!.Resources.Single();
        row.ResourceKind.Should().Be(Vehicle);
        row.Kilometres.Should().Be(42m);
        row.HoursWorked.Should().Be(0m);
        task.Status.Should().Be(30, "auch Kilometer ohne Stunden sind eine Rückmeldung");
    }

    [Fact]
    public async Task F_Rm_04_Die_letzte_Zeile_laesst_sich_entfernen_und_der_Status_bleibt()
    {
        var order = _world.AddOrder();
        order.RaiseStatus(30);
        var task = _world.AddTask(order, status: 30);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        var position = _world.AddPosition(order, task, status: 30);
        var report = _world.AddReport(task, TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 8m));
        var saved = report.Resources.Single();

        var result = await _world.Save(task, report.Version, TaskReportWorld.Unchanged(saved) with { HoursWorked = 0m });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(report.Id.Value);
        report.Resources.Should().BeEmpty("das Original liess die letzte Zeile stehen");
        report.Status.Should().Be(30);
        task.Status.Should().Be(30);
        order.Status.Should().Be(30);
        position.Status.Should().Be(30);
        _world.Reports.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Ohne_zaehlende_Zeile_und_ohne_Rueckmeldung_wird_nichts_gespeichert_und_kein_Status_aendert()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        var position = _world.AddPosition(order, task);

        var result = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee1), TaskReportWorld.Row(Vehicle, Guid.Empty));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(Guid.Empty);
        _world.Reports.All.Should().BeEmpty();
        task.Status.Should().Be(25);
        order.Status.Should().Be(15);
        position.Status.Should().Be(15);
        _world.Tasks.Touched.Should().BeEmpty();
    }

    // ---- Zuteilung nachführen (RF-38, F-Rm-02, F-Rm-03, A-Rm-06) -----------------------------------

    [Fact]
    public async Task F_Rm_03_Eine_nicht_disponierte_Ressource_wird_der_Etappe_zugeteilt_und_die_Versionsmarke_wechselt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 15);

        var result = await _world.Save(
            task,
            null,
            TaskReportWorld.Row(Employee, TaskReportWorld.Employee2, hours: 6m, functionId: TaskReportWorld.Driver, timeFrom: new TimeOnly(6, 45), timeTo: new TimeOnly(13, 10)));

        result.IsSuccess.Should().BeTrue("das Original scheiterte hier an der Spaltenzahl der Zuteilung");
        var assignment = _world.Assignments.Of(task).Single();
        assignment.ResourceKind.Should().Be(Employee);
        assignment.ResourceId.Should().Be(TaskReportWorld.Employee2);
        assignment.FunctionId.Should().Be(TaskReportWorld.Driver);
        assignment.DateFrom.Should().Be(TaskReportWorld.Day);
        assignment.DateTo.Should().Be(TaskReportWorld.Day);
        assignment.DepotTimeFrom.Should().Be(new TimeOnly(6, 45));
        assignment.DepotTimeTo.Should().Be(new TimeOnly(13, 10));
        assignment.CustomerTimeFrom.Should().Be(new TimeOnly(6, 45));
        assignment.CustomerTimeTo.Should().Be(new TimeOnly(13, 10));
        assignment.ScheduleState.Should().Be(OrderTaskAssignment.ScheduledState);
        assignment.IsWish.Should().BeFalse();
        _world.Reports.Of(task)!.Resources.Single().AssignmentId.Should().Be(assignment.Id);
        _world.Tasks.Touched.Should().Equal(task.Id);
        task.Status.Should().Be(30, "rückmelden geht auch ohne Disposition (RF-47)");
    }

    [Fact]
    public async Task F_Rm_02_Die_neue_Zuteilung_gilt_nur_fuer_die_Zeile_dieser_Etappe()
    {
        var order = _world.AddOrder(300_001);
        var task = _world.AddTask(order, status: 25);
        var otherOrder = _world.AddOrder(300_002);
        var otherTask = _world.AddTask(otherOrder, status: 30);
        var otherAssignment = _world.Assign(otherTask, Employee, TaskReportWorld.Employee2);
        var otherReport = _world.AddReport(
            otherTask,
            TaskReportWorld.Data(Employee, TaskReportWorld.Employee2, hours: 4m, assignmentId: otherAssignment.Id));

        var result = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee2, hours: 6m));

        result.IsSuccess.Should().BeTrue();
        var created = _world.Assignments.Of(task).Single();
        _world.Reports.Of(task)!.Resources.Single().AssignmentId.Should().Be(created.Id);
        otherReport.Resources.Single().AssignmentId.Should().Be(
            otherAssignment.Id,
            "das Original gab jeder Ist-Zeile der Ressource, in allen Aufträgen, den Schlüssel der neuen Zuteilung");
        otherReport.Revision.Should().Be(1);
        _world.Reports.Updates.Should().Be(0);
        _world.Assignments.Of(otherTask).Should().ContainSingle();
    }

    [Fact]
    public async Task RF38_Ist_Zeilen_derselben_Ressource_an_zwei_Tagen_erhalten_eine_Zuteilung_ueber_beide_Tage()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        var nextDay = TaskReportWorld.Day.AddDays(1);

        var result = await _world.Save(
            task,
            null,
            TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 8m, date: nextDay),
            TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 7m));

        result.IsSuccess.Should().BeTrue();
        var assignment = _world.Assignments.Of(task).Single();
        assignment.DateFrom.Should().Be(TaskReportWorld.Day);
        assignment.DateTo.Should().Be(nextDay);
        _world.Reports.Of(task)!.Resources.Should().HaveCount(2).And.OnlyContain(row => row.AssignmentId == assignment.Id);
    }

    [Fact]
    public async Task A_Rm_06_Eine_bestehende_Zuteilung_bleibt_samt_Zusatzfeldern_unveraendert()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        var assignment = _world.Assign(task, Employee, TaskReportWorld.Employee1, data: new OrderTaskAssignmentData
        {
            ResourceKind = Employee,
            ResourceId = TaskReportWorld.Employee1,
            FunctionId = TaskReportWorld.Driver,
            DateFrom = TaskReportWorld.Day,
            DateTo = TaskReportWorld.Day,
            DepotTimeFrom = new TimeOnly(7, 0),
            DepotTimeTo = new TimeOnly(17, 0),
            CustomerTimeFrom = new TimeOnly(8, 0),
            CustomerTimeTo = new TimeOnly(16, 0),
            IsWish = false,
            IsLeader = true,
            IsBroken = true,
            ScheduleState = OrderTaskAssignment.ScheduledState,
            SmsStatus = 2,
            SmsRemarks = "Bitte um 06:45 im Depot",
            Mobile = "+41 79 000 00 00",
            LocationId = TaskReportWorld.Location,
        });
        var before = assignment.ToData();

        var result = await _world.Save(
            task,
            null,
            TaskReportWorld.Row(
                Employee,
                TaskReportWorld.Employee1,
                hours: 9.25m,
                assignmentId: assignment.Id.Value,
                date: TaskReportWorld.Day.AddDays(1),
                functionId: Guid.Parse("0193a5c0-0000-7000-8000-0000000000f8"),
                timeFrom: new TimeOnly(6, 0),
                timeTo: new TimeOnly(15, 15)));

        result.IsSuccess.Should().BeTrue();
        assignment.ToData().Should().Be(
            before,
            "das Original überschrieb Datum, Kunden-Zeit und Funktion der Zuteilung mit den Ist-Werten; SMS-Bemerkung, Mobil, Standort und «benachrichtigt» bleiben");
        _world.Assignments.Adds.Should().Be(0);
        _world.Tasks.Touched.Should().BeEmpty("ohne Änderung an den Zuteilungen wechselt die Versionsmarke nicht über Touch");
        _world.Reports.Of(task)!.Resources.Single().AssignmentId.Should().Be(assignment.Id);
    }

    [Fact]
    public async Task RF38_Eine_fremde_Zuteilung_in_der_Anfrage_wird_durch_die_der_Etappe_ersetzt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, number: 1, status: 25);
        var otherTask = _world.AddTask(order, number: 2, status: 25);
        var own = _world.Assign(task, Employee, TaskReportWorld.Employee1);
        var foreign = _world.Assign(otherTask, Employee, TaskReportWorld.Employee1);

        var result = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 3m, assignmentId: foreign.Id.Value));

        result.IsSuccess.Should().BeTrue();
        _world.Reports.Of(task)!.Resources.Single().AssignmentId.Should().Be(own.Id);
    }

    // ---- Abgleich je Zeile und Sperren (RF-39, RF-45, F-Rm-05) -------------------------------------

    [Fact]
    public async Task RF39_Speichern_aendert_legt_an_und_loescht_je_Zeile()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 30);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        _world.Assign(task, Employee, TaskReportWorld.Employee2);
        _world.Assign(task, Vehicle, TaskReportWorld.Vehicle1);
        var report = _world.AddReport(
            task,
            TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 8m),
            TaskReportWorld.Data(Employee, TaskReportWorld.Employee2, hours: 7m));
        var first = report.Resources.Single(row => row.ResourceId == TaskReportWorld.Employee1);

        var result = await _world.Save(
            task,
            report.Version,
            TaskReportWorld.Unchanged(first) with { HoursWorked = 6m },
            TaskReportWorld.Row(Vehicle, TaskReportWorld.Vehicle1, hours: 5m, kilometres: 120m));

        result.IsSuccess.Should().BeTrue();
        report.Resources.Should().HaveCount(2);
        report.Resources.Should().Contain(first);
        first.HoursWorked.Should().Be(6m);
        report.Resources.Should().NotContain(row => row.ResourceId == TaskReportWorld.Employee2);
        report.Resources.Single(row => row.ResourceKind == Vehicle).Kilometres.Should().Be(120m);
        report.Revision.Should().Be(2);
    }

    [Fact]
    public async Task F_Rm_05_Pause_Herkunft_und_Uebertragung_an_den_Lohn_bleiben_beim_Speichern_erhalten()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 30);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        _world.Assign(task, Employee, TaskReportWorld.Employee2);
        var report = _world.AddReport(task);
        var transferredAt = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Unspecified);
        var fromTablet = TaskReportWorld.Attach(report, TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 8m), breakHours: 0.5m);
        var paid = TaskReportWorld.Attach(
            report,
            TaskReportWorld.Data(Employee, TaskReportWorld.Employee2, hours: 7m),
            breakHours: 0.25m,
            isPayrollTransferred: true,
            payrollTransferredAt: transferredAt);

        var result = await _world.Save(
            task,
            report.Version,
            TaskReportWorld.Unchanged(fromTablet) with { HoursWorked = 9m },
            TaskReportWorld.Unchanged(paid));

        result.IsSuccess.Should().BeTrue();
        report.Resources.Should().Contain(fromTablet).And.Contain(paid);
        fromTablet.HoursWorked.Should().Be(9m);
        fromTablet.BreakHours.Should().Be(0.5m, "das Original schrieb die Pause des Tablets beim Speichern auf 0");
        fromTablet.Origin.Should().Be(FeedbackOrigins.Interface);
        paid.IsPayrollTransferred.Should().BeTrue();
        paid.PayrollTransferredAt.Should().Be(transferredAt, "das Original leerte das Übertragungsdatum und liess das Kennzeichen stehen");
        paid.BreakHours.Should().Be(0.25m);
    }

    [Fact]
    public async Task RF45_Eine_an_den_Lohn_uebertragene_Zeile_laesst_sich_nicht_aendern()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 30);
        var report = _world.AddReport(task);
        var paid = TaskReportWorld.Attach(report, TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 7m), isPayrollTransferred: true);

        var result = await _world.Save(task, report.Version, TaskReportWorld.Unchanged(paid) with { HoursWorked = 9m });

        result.IsFailed.Should().BeTrue();
        TaskReportWorld.RuleOf(result).Should().Be(TaskReportRules.RowLockedRule);
        paid.HoursWorked.Should().Be(7m);
        _world.Reports.Updates.Should().Be(0);
    }

    [Fact]
    public async Task RF45_Eine_verrechnete_Zeile_laesst_sich_nicht_loeschen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 30);
        var report = _world.AddReport(task);
        var invoiced = TaskReportWorld.Attach(report, TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 7m), invoiceId: TaskReportWorld.Invoice);

        var result = await _world.Save(task, report.Version);

        result.IsFailed.Should().BeTrue();
        TaskReportWorld.RuleOf(result).Should().Be(TaskReportRules.RowLockedRule);
        report.Resources.Should().Contain(invoiced);
    }

    [Fact]
    public async Task F_Rm_05_Eine_verrechnete_Rueckmeldung_ist_gesperrt_und_wird_nicht_neu_mit_30_geschrieben()
    {
        var order = _world.AddOrder();
        order.RaiseStatus(35);
        var task = _world.AddTask(order, status: 30);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        var report = _world.AddReport(task, TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 8m));
        report.RaiseStatus(35);
        var saved = report.Resources.Single();

        var result = await _world.Save(task, report.Version, TaskReportWorld.Unchanged(saved) with { HoursWorked = 1m });

        result.IsFailed.Should().BeTrue();
        TaskReportWorld.RuleOf(result).Should().Be(TaskReportRules.ReportLockedRule);
        report.Status.Should().Be(35, "das Original schrieb die Rückmeldung mit Status 30 neu, auch wenn sie verrechnet war");
        saved.HoursWorked.Should().Be(8m);
        order.Status.Should().Be(35);
    }

    // ---- Prüfungen (RF-31, RF-36, RF-47) und Gleichzeitigkeit --------------------------------------

    [Fact]
    public async Task RF36_Dieselbe_Ressource_am_selben_Tag_zweimal_wird_abgelehnt_und_nichts_aendert_sich()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        var position = _world.AddPosition(order, task);

        var result = await _world.Save(
            task,
            null,
            TaskReportWorld.Row(Employee, TaskReportWorld.Employee2, hours: 4m),
            TaskReportWorld.Row(Employee, TaskReportWorld.Employee2, hours: 3m));

        result.IsFailed.Should().BeTrue();
        TaskReportWorld.RuleOf(result).Should().Be(TaskReportRules.DuplicateResourceRule);
        _world.Reports.All.Should().BeEmpty("ein Befehl, eine Klammer: ein Fehler lässt alles unverändert (F-Rm-06)");
        _world.Assignments.Adds.Should().Be(0);
        _world.Tasks.Touched.Should().BeEmpty();
        task.Status.Should().Be(25);
        order.Status.Should().Be(15);
        position.Status.Should().Be(15);
    }

    [Fact]
    public async Task F_Rm_07_Mitarbeiter_und_Fahrzeug_mit_gleichem_Schluessel_werden_beide_gespeichert()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        var sameKey = Guid.Parse("0193a5c0-0000-7000-8000-00000000000c");

        var result = await _world.Save(
            task,
            null,
            TaskReportWorld.Row(Employee, sameKey, hours: 8m),
            TaskReportWorld.Row(Vehicle, sameKey, hours: 8m, kilometres: 30m));

        result.IsSuccess.Should().BeTrue();
        _world.Reports.Of(task)!.Resources.Select(row => row.ResourceKind).Should().BeEquivalentTo(new[] { Employee, Vehicle });
        _world.Assignments.Of(task).Select(assignment => assignment.ResourceKind).Should().BeEquivalentTo(new[] { Employee, Vehicle });
    }

    [Fact]
    public async Task RF31_Datum_bis_vor_Datum_von_wird_zu_Datum_von()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);

        var result = await _world.Save(
            task,
            null,
            TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 8m, dateTo: TaskReportWorld.Day.AddDays(-3)));

        result.IsSuccess.Should().BeTrue();
        _world.Reports.Of(task)!.Resources.Single().DateTo.Should().Be(TaskReportWorld.Day);
    }

    [Fact]
    public async Task RF31_Eine_unbekannte_Ressource_wird_abgelehnt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        _world.ResourcesAre();

        var result = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee2, hours: 4m));

        result.IsFailed.Should().BeTrue();
        TaskReportWorld.RuleOf(result).Should().Be(FeedbackErrors.ResourceUnknownRule);
        _world.Reports.All.Should().BeEmpty();
    }

    [Fact]
    public async Task RF31_Eine_nicht_aktive_Ressource_ist_nur_erlaubt_wenn_sie_der_Etappe_zugeteilt_ist()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        var directory = _world.ResourcesAre(
            new OrderResourceReference(Employee, TaskReportWorld.Employee1, IsActive: false, TaskWorld.Department, null),
            new OrderResourceReference(Employee, TaskReportWorld.Employee2, IsActive: false, TaskWorld.Department, null));

        var notAssigned = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee2, hours: 4m));
        var assigned = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 4m));

        notAssigned.IsFailed.Should().BeTrue();
        TaskReportWorld.RuleOf(notAssigned).Should().Be(FeedbackErrors.ResourceUnknownRule);
        assigned.IsSuccess.Should().BeTrue();
        await directory.DidNotReceive().FindAsync(Employee, TaskReportWorld.Employee1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RF31_Eine_aktive_nicht_zugeteilte_Ressource_wird_einmal_nachgefragt_und_angenommen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        var directory = _world.ResourcesAre(new OrderResourceReference(Vehicle, TaskReportWorld.Vehicle1, IsActive: true, TaskWorld.Department, null));

        var result = await _world.Save(
            task,
            null,
            TaskReportWorld.Row(Vehicle, TaskReportWorld.Vehicle1, kilometres: 12m),
            TaskReportWorld.Row(Vehicle, TaskReportWorld.Vehicle1, kilometres: 15m, date: TaskReportWorld.Day.AddDays(1)));

        result.IsSuccess.Should().BeTrue();
        await directory.Received(1).FindAsync(Vehicle, TaskReportWorld.Vehicle1, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(15, true)]
    [InlineData(20, true)]
    [InlineData(30, true)]
    [InlineData(34, true)]
    [InlineData(35, false)]
    [InlineData(40, false)]
    public async Task RF47_Rueckmelden_ist_bei_einem_Etappenstatus_von_15_bis_34_moeglich(int status, bool allowed)
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: status);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);

        var result = await _world.Save(task, null, TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 1m));

        result.IsSuccess.Should().Be(allowed);
        if (!allowed)
        {
            TaskReportWorld.RuleOf(result).Should().Be(FeedbackErrors.TaskNotReportableRule);
            _world.Reports.All.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Konflikt_wenn_die_Etappe_inzwischen_eine_Rueckmeldung_hat_oder_die_Versionsmarke_nicht_stimmt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 30);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        var report = _world.AddReport(task, TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 8m));
        var row = TaskReportWorld.Unchanged(report.Resources.Single()) with { HoursWorked = 2m };
        var fresh = _world.AddTask(order, number: 2, status: 25);

        var withoutVersion = await _world.Save(task, null, row);
        var staleVersion = await _world.Save(task, report.Version + 1, row);
        var versionWithoutReport = await _world.Save(fresh, 3u, TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 1m));

        withoutVersion.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        staleVersion.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        versionWithoutReport.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        report.Resources.Single().HoursWorked.Should().Be(8m);
        _world.Reports.Of(fresh).Should().BeNull();
    }

    [Fact]
    public async Task Unbekannte_Etappe_wird_nicht_gefunden()
    {
        var result = await _world.SaveHandler().Handle(
            new SaveTaskReport(Guid.NewGuid(), null, null, [TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 1m)]),
            CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Beschreibung (RF-40) -------------------------------------------------------------------

    [Fact]
    public async Task RF40_Die_Beschreibung_ist_frei_und_bleibt_ohne_Angabe_stehen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25, name: "Klaviertransport");
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        var handler = _world.SaveHandler();
        var row = TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 8m);

        var first = await handler.Handle(new SaveTaskReport(task.Id.Value, null, "Flügel in den 3. Stock", [row]), CancellationToken.None);
        var report = _world.Reports.Of(task)!;
        var afterFirst = report.Description;
        var saved = TaskReportWorld.Unchanged(report.Resources.Single());
        var second = await handler.Handle(new SaveTaskReport(task.Id.Value, report.Version, null, [saved]), CancellationToken.None);
        var afterSecond = report.Description;
        var third = await handler.Handle(new SaveTaskReport(task.Id.Value, report.Version, "Nur Erdgeschoss", [saved]), CancellationToken.None);

        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue();
        third.IsSuccess.Should().BeTrue();
        afterFirst.Should().Be("Flügel in den 3. Stock");
        afterSecond.Should().Be("Flügel in den 3. Stock");
        report.Description.Should().Be("Nur Erdgeschoss");
        report.Revision.Should().Be(3, "jedes Speichern wechselt die Versionsmarke der Rückmeldung");
    }

    // ---- Rechte (RF-46, RF-48) ------------------------------------------------------------------

    [Fact]
    public async Task RF48_Speichern_verlangt_das_Recht_der_Rueckmeldung_und_nicht_das_der_Auftragsmaske()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        var row = TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 8m);

        _world.User = new TaskTestUser(FeedbackPermissions.View);
        var viewOnly = await _world.Save(task, null, row);
        _world.User = new TaskTestUser(OrderPermissions.View, OrderPermissions.Edit, OrderPermissions.Delete);
        var orderRightsOnly = await _world.Save(task, null, row);
        _world.User = new TaskTestUser(FeedbackPermissions.Edit);
        var editor = await _world.Save(task, null, row);

        viewOnly.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        orderRightsOnly.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        editor.IsSuccess.Should().BeTrue();
        _world.Base.Guard.Calls.Should().Be(0, "die Sperren des Auftrags aus Dossier und Kunde gelten für die Rückmeldung nicht (RF-46)");
    }

    // ---- Andockstelle für die Schnittstelle (Entwurf 6.4) -----------------------------------------

    [Fact]
    public async Task Der_Speicherdienst_laeuft_ohne_Benutzer_und_Versionsmarke_mit_Herkunft_Schnittstelle_und_ist_wiederholbar()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        var assignment = _world.Assign(task, Employee, TaskReportWorld.Employee1);
        _world.User = new TaskTestUser();
        var writer = _world.Writer();
        var request = new TaskReportWrite
        {
            TaskId = task.Id.Value,
            Rows = [TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 7.75m, assignmentId: assignment.Id)],
            Origin = FeedbackOrigins.Interface,
            CheckVersion = false,
            RaiseStatus = false,
        };

        var first = await writer.SaveAsync(request, CancellationToken.None);
        var second = await writer.SaveAsync(
            request with { Rows = [TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 8m, assignmentId: assignment.Id)] },
            CancellationToken.None);

        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue();
        second.Value.Should().Be(first.Value);
        var report = _world.Reports.Of(task)!;
        var row = report.Resources.Single();
        row.Origin.Should().Be(FeedbackOrigins.Interface);
        row.HoursWorked.Should().Be(8m);
        report.Status.Should().Be(30);
        task.Status.Should().Be(25, "ob die Schnittstelle Etappe und Auftrag hebt, legt ihr Entwurf fest; heute tut sie es nicht");
        order.Status.Should().Be(15);
    }

    [Fact]
    public void AddOrderTaskReports_traegt_den_Speicherdienst_ein()
    {
        var services = new ServiceCollection().AddOrderTaskReports();

        services.Should().ContainSingle(descriptor =>
            descriptor.ServiceType == typeof(ITaskReportWriter)
            && descriptor.ImplementationType == typeof(TaskReportWriter)
            && descriptor.Lifetime == ServiceLifetime.Scoped);
    }
}
