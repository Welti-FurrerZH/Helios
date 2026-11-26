using FluentAssertions;
using Helios.Modules.Order.Application.Feedback.Integration;
using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Feedback.Tasks;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Integration.Tablet;

/// <summary>
/// Verbuchung einer Rückdatei des Tablets (Entwurf XOR 5.5 Schritt 6, 6.2; XR-21 bis XR-28) über den
/// Speicherdienst der Rückmeldung: Herkunft «Schnittstelle», Pause, Liefermengen, Status 54; von Hand
/// erfasste und gesperrte Zeilen bleiben.
/// </summary>
public sealed class ApplyTabletReturnTests
{
    private static readonly Guid Employee1 = TaskReportWorld.Employee1;
    private static readonly Guid Employee2 = TaskReportWorld.Employee2;
    private static readonly Guid Vehicle1 = TaskReportWorld.Vehicle1;

    [Fact]
    public async Task Neue_Personenzeile_traegt_Stunden_Pause_und_Herkunft_Schnittstelle_Etappe_bleibt_disponiert()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order, transferStatus: TabletTaskRules.TransferInPortal);
        var assignment = world.Inner.Assign(task, OrderResourceKinds.Employee, Employee1, TaskWorld.Function);

        var result = await world.Book(task, [TabletTestWorld.Person(Employee1, 7.5m, 0.5m, assignment.Id.Value)]);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        result.Value.ChangedRows.Should().Be(1);
        var row = world.Inner.Reports.Of(task)!.Resources.Single();
        row.HoursWorked.Should().Be(7.5m);
        row.BreakHours.Should().Be(0.5m, "die Pause schreibt nur die Schnittstelle");
        row.Origin.Should().Be(FeedbackOrigins.Interface);
        row.AssignmentId.Should().Be(assignment.Id);
        row.FunctionId.Should().Be(TaskWorld.Function, "die Funktion kommt aus der Zuteilung (XR-22)");
        row.DateFrom.Should().Be(task.DateFrom);
        task.TransferStatus.Should().Be(TabletTaskRules.TransferFinished, "XR-26");
        task.Status.Should().Be(OrderStatusRules.Dispatched, "C-075: die Etappe bleibt disponiert");
        world.Inner.Reports.Of(task)!.Status.Should().Be(OrderStatusRules.Reported, "die Rückmeldung selbst trägt 30");
    }

    [Fact]
    public async Task Dieselbe_Rueckdatei_zweimal_aendert_beim_zweiten_Mal_nichts()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        var assignment = world.Inner.Assign(task, OrderResourceKinds.Employee, Employee1);
        IReadOnlyList<TabletResourceRow> rows = [TabletTestWorld.Person(Employee1, 8m, 1m, assignment.Id.Value)];

        (await world.Book(task, rows)).IsSuccess.Should().BeTrue();
        var revision = world.Inner.Reports.Of(task)!.Revision;
        var again = await world.Book(task, rows);

        again.IsSuccess.Should().BeTrue();
        again.Value.ChangedRows.Should().Be(0);
        world.Inner.Reports.Of(task)!.Revision.Should().Be(revision, "ohne Änderung wird der Speicherdienst nicht gerufen");
        world.Inner.Reports.Of(task)!.Resources.Should().ContainSingle();
    }

    [Fact]
    public async Task Fahrzeug_bekommt_nur_Kilometer_die_Stunden_der_bestehenden_Zeile_bleiben()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        var report = world.Inner.AddReport(task);
        TaskReportWorld.Attach(report, TaskReportWorld.Data(OrderResourceKinds.Vehicle, Vehicle1, hours: 2m, kilometres: 10m), breakHours: 0.25m);

        var result = await world.Book(task, [TabletTestWorld.Vehicle(Vehicle1, 55m)]);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        var row = report.Resources.Single();
        row.Kilometres.Should().Be(55m);
        row.HoursWorked.Should().Be(2m, "berichtigt XF-16: die Fahrzeugzeile setzt die Stunden nicht auf 0");
        row.BreakHours.Should().Be(0.25m, "ohne Angabe bleibt die gespeicherte Pause");
    }

    [Fact]
    public async Task Von_Hand_erfasste_Zeile_bleibt_unberuehrt_mit_Warnung()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        var report = world.Inner.AddReport(task, TaskReportWorld.Data(OrderResourceKinds.Employee, Employee1, hours: 6m));

        var result = await world.Book(task, [TabletTestWorld.Person(Employee1, 9m)]);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        result.Value.Warnings.Should().Contain(TabletReturnWarnings.ManualRowKept);
        report.Resources.Single().HoursWorked.Should().Be(6m, "XR-25: von Hand Erfasstes bleibt");
        task.TransferStatus.Should().Be(TabletTaskRules.TransferFinished);
    }

    [Fact]
    public async Task Verrechnete_Zeile_wird_nicht_ueberschrieben_eine_verlangte_Aenderung_ist_ein_Fehler()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        var report = world.Inner.AddReport(task);
        TaskReportWorld.Attach(report, TaskReportWorld.Data(OrderResourceKinds.Employee, Employee1, hours: 8m), invoiceId: TaskReportWorld.Invoice);

        var changed = await world.Book(task, [TabletTestWorld.Person(Employee1, 9m)]);

        changed.IsFailed.Should().BeTrue("A-093: als Fehler der Verbuchung gemeldet, nicht still überschrieben");
        TaskReportWorld.RuleOf(changed).Should().Be(TaskReportRules.RowLockedRule);
        report.Resources.Single().HoursWorked.Should().Be(8m);
        task.TransferStatus.Should().Be(TabletTaskRules.TransferMarked, "die gescheiterte Verbuchung ändert nichts");
    }

    [Fact]
    public async Task Verrechnete_Zeile_mit_denselben_Werten_ist_kein_Fehler()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        var report = world.Inner.AddReport(task);
        TaskReportWorld.Attach(report, TaskReportWorld.Data(OrderResourceKinds.Employee, Employee1, hours: 8m) with
        {
            TimeFrom = new TimeOnly(7, 30),
            TimeTo = new TimeOnly(16, 0),
        }, isPayrollTransferred: true);

        var same = await world.Book(task, [TabletTestWorld.Person(Employee1, 8m)]);

        same.IsSuccess.Should().BeTrue(same.Errors.FirstOrDefault()?.Message);
        same.Value.ChangedRows.Should().Be(0);
        task.TransferStatus.Should().Be(TabletTaskRules.TransferFinished);
    }

    [Fact]
    public async Task Die_juengste_Datei_gilt_eine_Schnittstellenzeile_die_sie_nicht_mehr_nennt_entfaellt()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        world.Inner.Assign(task, OrderResourceKinds.Employee, Employee1);
        world.Inner.Assign(task, OrderResourceKinds.Employee, Employee2);

        (await world.Book(task, [TabletTestWorld.Person(Employee1, 8m), TabletTestWorld.Person(Employee2, 4m)])).IsSuccess.Should().BeTrue();
        var second = await world.Book(task, [TabletTestWorld.Person(Employee1, 8.5m)]);

        second.IsSuccess.Should().BeTrue(second.Errors.FirstOrDefault()?.Message);
        var rows = world.Inner.Reports.Of(task)!.Resources.Where(row => !row.IsDeleted).ToList();
        rows.Should().ContainSingle(row => row.ResourceId == Employee1).Which.HoursWorked.Should().Be(8.5m);
        rows.Should().NotContain(row => row.ResourceId == Employee2, "XR-21: die jüngste Datei gilt");
    }

    [Fact]
    public async Task Unbekannte_Zuteilung_wird_ueber_die_Ressource_verbucht_mit_Warnung()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        var assignment = world.Inner.Assign(task, OrderResourceKinds.Employee, Employee1);

        var result = await world.Book(task, [TabletTestWorld.Person(Employee1, 5m, assignmentId: Guid.NewGuid())]);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        result.Value.Warnings.Should().Contain(TabletReturnWarnings.AssignmentUnknown);
        world.Inner.Reports.Of(task)!.Resources.Single().AssignmentId.Should().Be(assignment.Id, "berichtigt XF-14: Zuteilung über die Ressource");
    }

    [Fact]
    public async Task Unbekannte_nicht_zugeteilte_Ressource_faellt_mit_Warnung_weg_statt_die_Datei_scheitern_zu_lassen()
    {
        var world = new TabletTestWorld();
        world.Inner.ResourcesAre();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);

        var result = await world.Book(task, [TabletTestWorld.Person(Employee2, 5m)]);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        result.Value.Warnings.Should().Contain(TabletReturnWarnings.ResourceUnknown);
        result.Value.ReportId.Should().BeNull();
        task.TransferStatus.Should().Be(TabletTaskRules.TransferFinished);
    }

    [Fact]
    public async Task Liefermenge_wird_gesetzt_nicht_erhoeht_Mengen_je_Artikel_zusammengezaehlt()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        var position = world.Inner.AddPosition(order, task, groupType: 1);
        position.SetDeliveredQuantity(3m);

        var result = await world.Book(task, [], [new TabletMaterialRow(position.ItemId, 4m), new TabletMaterialRow(position.ItemId, 2m)]);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        result.Value.ChangedPositions.Should().Be(1);
        position.DeliveredQuantity.Should().Be(6m, "XR-28: gesetzt, nicht 3 + 6");
        position.Status.Should().BeLessThan(OrderStatusRules.Reported, "C-075: Positionen werden nicht gehoben");
    }

    [Fact]
    public async Task Verrechnete_Position_mit_anderer_Liefermenge_laesst_die_Verbuchung_scheitern()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        var position = world.Inner.AddPosition(order, task, groupType: 1, status: OrderStatusRules.InvoiceCaptured);

        var result = await world.Book(task, [], [new TabletMaterialRow(position.ItemId, 4m)]);

        result.IsFailed.Should().BeTrue();
        TaskReportWorld.RuleOf(result).Should().Be(ApplyTabletReturnHandler.PositionInvoicedRule);
        position.DeliveredQuantity.Should().Be(0m);
    }

    [Fact]
    public async Task Artikel_der_auf_dem_Tablet_dazukam_wird_Position_mit_Status_30_und_Preis()
    {
        var world = new TabletTestWorld();
        var itemId = world.CatalogKnows();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);

        var result = await world.Book(task, [], [new TabletMaterialRow(itemId, 5m)]);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        result.Value.AddedPositions.Should().Be(1);
        var position = world.Base.Positions.Alive.Single(candidate => candidate.ItemId == itemId);
        position.Quantity.Should().Be(5m);
        position.DeliveredQuantity.Should().Be(5m);
        position.Status.Should().Be(OrderStatusRules.Reported);
        position.UnitPrice.Should().Be(12.5m);
        position.TaskId.Should().Be(task.Id);
    }

    [Fact]
    public async Task Ohne_Recht_der_Schnittstelle_ist_die_Verbuchung_verboten()
    {
        var world = new TabletTestWorld { User = TaskTestUser.Editor() };
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);

        var result = await world.Book(task, [TabletTestWorld.Person(Employee1, 5m)]);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public void Pause_ohne_Angabe_laesst_die_gespeicherte_stehen_die_Maske_aendert_sie_nicht()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var task = world.AddMarkedTask(order);
        var report = world.Inner.AddReport(task);
        var row = TaskReportWorld.Attach(report, TaskReportWorld.Data(OrderResourceKinds.Employee, Employee1, hours: 8m), breakHours: 0.75m);

        report.ApplyResources([row.ToData() with { HoursWorked = 7m }], FeedbackOrigins.Screen);
        row.BreakHours.Should().Be(0.75m);

        report.ApplyResources([row.ToData() with { BreakHours = 1.004m }], FeedbackOrigins.Interface);
        row.BreakHours.Should().Be(1m, "kaufmännisch auf zwei Stellen");
    }
}
