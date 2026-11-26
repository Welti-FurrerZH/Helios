using FluentAssertions;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Feedback.Tasks;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Feedback.Tasks;

/// <summary>
/// Reiter «Arbeitszeiten», Suchen und Laden (Entwurf Rückmeldung 5.6): Statusfenster und Filter
/// (RF-20 bis RF-23), Laden mit Vorschlag (RF-24, RF-25), Rechte (RF-48).
/// </summary>
public sealed class TaskReportQueryTests
{
    private const int Employee = OrderResourceKinds.Employee;
    private const int Vehicle = OrderResourceKinds.Vehicle;

    private static readonly Guid _dossier = Guid.Parse("0193a5c0-0000-7000-8000-0000000000a7");

    private readonly TaskReportWorld _world = new();

    private static SearchFeedbackTasks Search(
        int? orderNumber = null,
        Guid? dossierId = null,
        DateOnly? dateFrom = null,
        DateOnly? dateTo = null,
        bool reported = false,
        bool notScheduled = false,
        int page = 1,
        int pageSize = 25) =>
        new(orderNumber, dossierId, dateFrom, dateTo, reported, notScheduled, page, pageSize);

    private static FeedbackTaskRow Hit(int orderNumber, int taskNumber, Guid? dossierId = null, int status = 25) => new(
        Guid.NewGuid(),
        taskNumber,
        status,
        TaskReportWorld.Day,
        null,
        new TimeOnly(8, 0),
        new TimeOnly(16, 0),
        Guid.NewGuid(),
        orderNumber,
        null,
        TaskWorld.Customer,
        dossierId,
        HasReport: status >= 30);

    // ---- Suchdialog ------------------------------------------------------------------------------

    [Theory]
    [InlineData(false, false, 25, 29)]
    [InlineData(true, false, 30, 40)]
    [InlineData(false, true, 15, 29)]
    [InlineData(true, true, 15, 29)]
    public async Task RF20_Die_Suche_uebergibt_das_Statusfenster(bool reported, bool notScheduled, int from, int to)
    {
        var result = await _world.SearchHandler().Handle(
            Search(dateFrom: TaskReportWorld.Day, reported: reported, notScheduled: notScheduled),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.Reader.Criteria!.StatusFrom.Should().Be(from);
        _world.Reader.Criteria.StatusTo.Should().Be(to);
    }

    [Fact]
    public async Task RF21_Filter_gehen_unveraendert_an_die_Lesesicht_und_geblaettert_wird_auf_dem_Server()
    {
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 31);

        var result = await _world.SearchHandler().Handle(
            Search(orderNumber: 300_017, dossierId: _dossier, dateFrom: from, dateTo: to, page: 3, pageSize: 50),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.Reader.Criteria.Should().Be(new FeedbackTaskCriteria(25, 29, 300_017, _dossier, from, to));
        _world.Reader.Skip.Should().Be(100);
        _world.Reader.Take.Should().Be(50);
        result.Value.Page.Should().Be(3);
        result.Value.PageSize.Should().Be(50);
    }

    [Fact]
    public async Task F_Rm_09_Die_Suche_nur_mit_Datum_bis_ist_gueltig_und_erreicht_die_Lesesicht()
    {
        var to = new DateOnly(2026, 12, 31);
        var query = Search(dateTo: to);

        var validation = new SearchFeedbackTasksValidator().Validate(query);
        var result = await _world.SearchHandler().Handle(query, CancellationToken.None);

        validation.IsValid.Should().BeTrue("das Original scheiterte an dieser Suche mit einem Fehler der Anweisung");
        result.IsSuccess.Should().BeTrue();
        _world.Reader.Criteria!.DateFrom.Should().BeNull();
        _world.Reader.Criteria.DateTo.Should().Be(to);
    }

    [Fact]
    public async Task RF23_Treffer_behalten_die_Reihenfolge_und_erhalten_die_Dossiernummer_in_einem_Aufruf()
    {
        _world.DossierIs(_dossier, 2026_0042);
        _world.Reader.Rows.AddRange([Hit(300_001, 1, _dossier), Hit(300_001, 2, _dossier), Hit(300_002, 1), Hit(300_003, 4, Guid.NewGuid(), status: 30)]);
        _world.Reader.TotalCount = 137;

        var result = await _world.SearchHandler().Handle(Search(dateFrom: TaskReportWorld.Day), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.TotalCount.Should().Be(137);
        result.Value.Items.Select(item => (item.OrderNumber, item.TaskNumber)).Should().Equal((300_001, 1), (300_001, 2), (300_002, 1), (300_003, 4));
        result.Value.Items.Select(item => item.DossierNumber).Should().Equal(2026_0042L, 2026_0042L, null, null);
        var first = result.Value.Items[0];
        var hit = _world.Reader.Rows[0];
        first.TaskId.Should().Be(hit.TaskId);
        first.OrderId.Should().Be(hit.OrderId);
        first.Status.Should().Be(25);
        first.CustomerId.Should().Be(TaskWorld.Customer);
        first.DossierId.Should().Be(_dossier);
        first.DateFrom.Should().Be(TaskReportWorld.Day);
        first.TimeFrom.Should().Be(new TimeOnly(8, 0));
        first.TimeTo.Should().Be(new TimeOnly(16, 0));
        first.HasReport.Should().BeFalse();
        result.Value.Items[3].HasReport.Should().BeTrue();
        await _world.Dossiers.Received(1).GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RF48_Suchen_und_Laden_verlangen_das_Leserecht_der_Rueckmeldung()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.User = new TaskTestUser(Helios.Modules.Order.Application.Common.OrderPermissions.View, FeedbackPermissions.Edit);

        var search = await _world.SearchHandler().Handle(Search(dateFrom: TaskReportWorld.Day), CancellationToken.None);
        var load = await _world.LoadHandler().Handle(new GetOrderFeedback(task.Id.Value), CancellationToken.None);

        search.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        load.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Reader.Calls.Should().Be(0);
    }

    // ---- Laden -----------------------------------------------------------------------------------

    [Fact]
    public async Task RF24_Laden_zeigt_Etappen_ohne_Rueckmeldung_ab_dem_Status_der_gewaehlten_bis_34_und_alle_mit_Rueckmeldung()
    {
        var order = _world.AddOrder();
        var captured = _world.AddTask(order, number: 1, status: 15);
        var selected = _world.AddTask(order, number: 2, status: 25);
        var printed = _world.AddTask(order, number: 3, status: 26);
        var reportedWithoutReport = _world.AddTask(order, number: 4, status: 30);
        var aboveWindow = _world.AddTask(order, number: 5, status: 35);
        var earlierWithReport = _world.AddTask(order, number: 6, status: 20);
        _world.AddReport(earlierWithReport, TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 2m));
        var otherOrder = _world.AddOrder(300_002);
        _world.AddTask(otherOrder, number: 1, status: 25);

        var result = await _world.LoadHandler().Handle(new GetOrderFeedback(selected.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.SelectedTaskId.Should().Be(selected.Id.Value);
        result.Value.Tasks.Select(task => task.TaskId).Should().Equal(
            selected.Id.Value,
            printed.Id.Value,
            reportedWithoutReport.Id.Value,
            earlierWithReport.Id.Value);
        result.Value.Tasks.Select(task => task.TaskId).Should().NotContain(new[] { captured.Id.Value, aboveWindow.Id.Value });
        result.Value.Tasks.Single(task => task.TaskId == earlierWithReport.Id.Value).ReportId.Should().NotBeNull();
        result.Value.Tasks.Single(task => task.TaskId == selected.Id.Value).ReportId.Should().BeNull();
    }

    [Fact]
    public async Task RF25_Der_Vorschlag_kommt_aus_den_Zuteilungen_ohne_Ist_Zeile_mit_der_Depot_Zeit_und_steht_hinter_den_gespeicherten()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 30, name: "Büroumzug");
        var employee = _world.Assign(task, Employee, TaskReportWorld.Employee1);
        var second = _world.Assign(task, Employee, TaskReportWorld.Employee2, functionId: TaskReportWorld.Driver);
        var vehicle = _world.Assign(task, Vehicle, TaskReportWorld.Vehicle1);
        var deleted = _world.Assign(task, Vehicle, Guid.Parse("0193a5c0-0000-7000-8000-00000000f102"));
        _world.Assignments.Remove(deleted);
        var report = _world.AddReport(task, TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 8m, assignmentId: employee.Id));

        var result = await _world.LoadHandler().Handle(new GetOrderFeedback(task.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var loaded = result.Value.Tasks.Single();
        loaded.TaskName.Should().Be("Büroumzug");
        loaded.Description.Should().Be("Büroumzug");
        loaded.IsReportable.Should().BeTrue();
        loaded.IsLocked.Should().BeFalse();
        loaded.ReportId.Should().Be(report.Id.Value);
        loaded.ReportStatus.Should().Be(30);
        loaded.ReportVersion.Should().Be(report.Version);
        loaded.Resources.Should().HaveCount(3);

        var saved = loaded.Resources[0];
        saved.Id.Should().Be(report.Resources.Single().Id.Value);
        saved.HoursWorked.Should().Be(8m);
        saved.Origin.Should().Be(FeedbackOrigins.Screen);

        var proposals = loaded.Resources.Skip(1).ToList();
        proposals.Should().OnlyContain(row => row.Id == null && row.HoursWorked == 0m && row.Kilometres == 0m);
        proposals.Select(row => row.AssignmentId).Should().Equal(second.Id.Value, vehicle.Id.Value);
        proposals[0].FunctionId.Should().Be(TaskReportWorld.Driver);
        proposals[0].DateFrom.Should().Be(TaskReportWorld.Day);
        proposals[0].DateTo.Should().Be(TaskReportWorld.Day);
        proposals[0].TimeFrom.Should().Be(new TimeOnly(7, 0), "der Vorschlag trägt die Depot-Zeit der Zuteilung, nicht die Kunden-Zeit");
        proposals[0].TimeTo.Should().Be(new TimeOnly(17, 0));
        proposals[1].ResourceKind.Should().Be(Vehicle);
    }

    [Fact]
    public async Task F_Rm_07_Mitarbeiter_und_Fahrzeug_mit_gleichem_Schluessel_werden_beide_vorgeschlagen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        var sameKey = Guid.Parse("0193a5c0-0000-7000-8000-00000000000c");
        _world.Assign(task, Employee, sameKey);
        _world.Assign(task, Vehicle, sameKey);

        var result = await _world.LoadHandler().Handle(new GetOrderFeedback(task.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Tasks.Single().Resources.Select(row => row.ResourceKind).Should().Equal(
            new[] { Employee, Vehicle },
            "das Original liess je Etappe und Ressourcennummer nur eine Zeile, ohne Rücksicht auf die Art");
    }

    [Fact]
    public async Task F_Rm_08_Laden_speichert_nichts_und_aendert_keinen_Status()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 25);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);

        var first = await _world.LoadHandler().Handle(new GetOrderFeedback(task.Id.Value), CancellationToken.None);
        var second = await _world.LoadHandler().Handle(new GetOrderFeedback(task.Id.Value), CancellationToken.None);

        first.IsSuccess.Should().BeTrue();
        second.Value.Tasks.Single().Resources.Should().ContainSingle();
        _world.Reports.All.Should().BeEmpty("das Original reservierte schon beim Laden Schlüssel");
        _world.Reports.Adds.Should().Be(0);
        _world.Assignments.Adds.Should().Be(0);
        _world.Tasks.Touched.Should().BeEmpty();
        task.Status.Should().Be(25);
        order.Status.Should().Be(15);
    }

    [Fact]
    public async Task RF45_Eine_verrechnete_Rueckmeldung_ist_gesperrt_und_erhaelt_keine_Vorschlaege()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 30);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);
        _world.Assign(task, Vehicle, TaskReportWorld.Vehicle1);
        var report = _world.AddReport(task, TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 8m));
        report.Resources.Single().SetInvoice(TaskReportWorld.Invoice);
        report.RaiseStatus(40);

        var result = await _world.LoadHandler().Handle(new GetOrderFeedback(task.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var loaded = result.Value.Tasks.Single();
        loaded.IsLocked.Should().BeTrue();
        loaded.ReportStatus.Should().Be(40);
        loaded.Resources.Should().ContainSingle().Which.IsInvoiced.Should().BeTrue();
    }

    [Fact]
    public async Task Laden_liefert_die_Kopfzeile_mit_Dossiernummer_und_Referenzauftrag_und_die_Pause_der_Schnittstelle()
    {
        _world.DossierIs(_dossier, 2026_0042);
        var source = _world.AddOrder(300_001);
        var order = _world.AddOrder(300_044, dossierId: _dossier, sourceOrderId: source.Id);
        var task = _world.AddTask(order, status: 30);
        var report = _world.AddReport(task);
        TaskReportWorld.Attach(
            report,
            TaskReportWorld.Data(Employee, TaskReportWorld.Employee1, hours: 7.5m),
            breakHours: 0.5m,
            isPayrollTransferred: true);

        var result = await _world.LoadHandler().Handle(new GetOrderFeedback(task.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var loaded = result.Value;
        loaded.OrderId.Should().Be(order.Id.Value);
        loaded.OrderNumber.Should().Be(300_044);
        loaded.SourceOrderNumber.Should().Be(300_001);
        loaded.OrderTitle.Should().Be("Umzug Muster");
        loaded.OrderStatus.Should().Be(15);
        loaded.CustomerId.Should().Be(TaskWorld.Customer);
        loaded.DossierId.Should().Be(_dossier);
        loaded.DossierNumber.Should().Be(2026_0042L);
        loaded.DepartmentId.Should().Be(TaskWorld.Department);
        var row = loaded.Tasks.Single().Resources.Single();
        row.BreakHours.Should().Be(0.5m);
        row.IsPayrollTransferred.Should().BeTrue();
        row.IsInvoiced.Should().BeFalse();
        row.Origin.Should().Be(FeedbackOrigins.Interface);
        loaded.Tasks.Single().TimeFrom.Should().Be(new TimeOnly(8, 0));
    }

    [Fact]
    public async Task Die_gewaehlte_Etappe_erscheint_auch_ueber_34_ist_dann_aber_nicht_rueckmeldbar()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, status: 40);
        _world.Assign(task, Employee, TaskReportWorld.Employee1);

        var result = await _world.LoadHandler().Handle(new GetOrderFeedback(task.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var loaded = result.Value.Tasks.Single();
        loaded.IsReportable.Should().BeFalse();
        loaded.Resources.Should().BeEmpty();
    }

    [Fact]
    public async Task Laden_einer_unbekannten_oder_geloeschten_Etappe_wird_nicht_gefunden()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.Base.Tasks.Remove(task);

        var unknown = await _world.LoadHandler().Handle(new GetOrderFeedback(Guid.NewGuid()), CancellationToken.None);
        var deleted = await _world.LoadHandler().Handle(new GetOrderFeedback(task.Id.Value), CancellationToken.None);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        deleted.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }
}
