#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Feedback.Import;

/// <summary>
/// Der Ablauf der Befehle «order-task-reports» und «order-position-reports» ohne Datenbank (Paket
/// R5; Entwurf Rückmeldung, Abschnitt 7): Die Exporte liegen als Dateien vor und werden als Strom in
/// kleinen Blöcken gelesen, die Nachschlagetabellen kommen aus dem Test, gespeichert wird nichts
/// (Probelauf). Geprüft werden Zuordnung, Zählung je Grund und die Wiederholbarkeit: Ein zweiter
/// Lauf legt nichts neu an, ein geänderter Export wird nachgeführt.
/// </summary>
public sealed class OrderReportImportFlowTests : IDisposable
{
    private static readonly Guid _tenant = Id(1);
    private static readonly Guid _order1 = Id(11);
    private static readonly Guid _order2 = Id(12);
    private static readonly Guid _task100 = Id(100);
    private static readonly Guid _task101 = Id(101);
    private static readonly Guid _task102 = Id(102);
    private static readonly Guid _task104 = Id(104);
    private static readonly Guid _employee5 = Id(205);
    private static readonly Guid _employee6 = Id(206);
    private static readonly Guid _vehicle7 = Id(307);
    private static readonly Guid _agencyEmployee5 = Id(405);
    private static readonly Guid _function3 = Id(503);
    private static readonly Guid _assignment900 = Id(900);
    private static readonly Guid _assignment901 = Id(901);
    private static readonly Guid _position700 = Id(700);
    private static readonly Guid _position701 = Id(701);
    private static readonly Guid _position702 = Id(702);
    private static readonly Guid _position705 = Id(705);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-r5-" + Guid.NewGuid().ToString("N"));

    public OrderReportImportFlowTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ----- order-task-reports -----

    [Fact]
    public async Task Rueckmeldungen_und_Ist_Zeilen_werden_zugeordnet_und_je_Grund_gezaehlt()
    {
        var run = await RunTaskReportsAsync(Write("tblPostOrderTask.json", ReportRows()), Write("tblPostOrderTaskResource.json", ResourceRows()));
        var report = run.Report;

        report.DryRun.Should().BeTrue();
        report.SourceRows.Should().Be(24);
        report.OtherCompany.Should().Be(2);
        report.Imported.Should().Be(9);
        report.SkippedDeleted.Should().Be(6);
        report.NotImported.Should().Be(4);
        report.Failed.Should().Be(3);
        report.Updated.Should().Be(0);

        // Je Tabelle.
        report.Counts["tblPostOrderTask: Quellzeilen"].Should().Be(9);
        report.Counts["tblPostOrderTask: übernommen"].Should().Be(3);
        report.Counts["tblPostOrderTask: gelöscht oder verdrängt und nicht übernommen"].Should().Be(3);
        report.Counts["tblPostOrderTask: nicht übernehmbar"].Should().Be(1);
        report.Counts["tblPostOrderTask: fehlgeschlagen"].Should().Be(1);
        report.Counts["tblPostOrderTaskResource: Quellzeilen"].Should().Be(15);
        report.Counts["tblPostOrderTaskResource: übernommen"].Should().Be(6);
        report.Counts["tblPostOrderTaskResource: gelöscht oder verdrängt und nicht übernommen"].Should().Be(3);
        report.Counts["tblPostOrderTaskResource: nicht übernehmbar"].Should().Be(3);
        report.Counts["tblPostOrderTaskResource: fehlgeschlagen"].Should().Be(2);

        // Je Grund.
        report.Counts["nicht übernommen: im Altsystem gelöscht"].Should().Be(2);
        report.Counts["nicht übernommen: Etappe im Altsystem gelöscht"].Should().Be(1);
        report.Counts["nicht übernommen: " + OrderTaskReportTables.OtherReportOfTask].Should().Be(1);
        report.Counts["nicht übernommen: " + OrderTaskReportTables.ReportDeleted].Should().Be(1);
        report.Counts["nicht übernommen: " + OrderTaskReportTables.OtherRowOfResourceDay].Should().Be(1);
        report.Counts["Status 7 der Rückmeldung übernommen als 30"].Should().Be(1);
        report.Counts["Ist-Zeilen einer weiteren Rückmeldung an die geltende Rückmeldung der Etappe gehängt"].Should().Be(1);

        // Reg. C-060: Spesen und Beträge werden gezählt, nicht übernommen.
        run.Tables.ResourceRun.Findings.CountOf("Spesen ungleich 0 (decExpenses); nicht übernommen (Reg. C-060)").Should().Be(1);
        run.Tables.ResourceRun.Findings.CountOf("Betrag ungleich 0 (decAmount); nicht übernommen (Reg. C-060)").Should().Be(1);

        // Gelöschte Zeilen stehen mit ihren alten Schlüsseln im Bericht, je Tabelle unter ihrer Schlüsselspalte.
        run.Tables.Run.Findings.CountOf(OrderReportSkips.Deleted).Should().Be(1);
        run.Tables.ResourceRun.Findings.CountOf(OrderReportSkips.Deleted).Should().Be(1);
        run.Tables.Run.Findings.CountOf(OrderReportSkips.Because("Etappe im Altsystem gelöscht")).Should().Be(1);
        run.Tables.ResourceRun.Findings.CountOf(OrderReportSkips.Because(OrderTaskReportTables.ReportDeleted)).Should().Be(1);
        report.Issues.Should().Contain("1 × im Altsystem gelöscht (dbStatus = 'D'); nicht übernommen (intPostOrderTaskID: 4).");
        report.Issues.Should().Contain("1 × im Altsystem gelöscht (dbStatus = 'D'); nicht übernommen (intPostTaskResourceID: 16).");
        report.Issues.Should().Contain(issue => issue.StartsWith("intOrderTaskID: 1 Schlüssel ohne Etappe im neuen System (intOrderTaskID: 103)", StringComparison.Ordinal) && issue.EndsWith("(intPostOrderTaskID: 5).", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("intOrderTaskID: 1 Schlüssel ohne Etappe im neuen System (intOrderTaskID: 103)", StringComparison.Ordinal) && issue.EndsWith("(intPostTaskResourceID: 20).", StringComparison.Ordinal));

        // Keine Stunde fehlt unbemerkt.
        var dropped = run.Tables.Dropped;
        dropped.HoursOf(OrderTaskReportTables.OtherRowOfResourceDay).Should().Be(8m);
        dropped.HoursOf(OrderTaskReportTables.ResourceNotMappable).Should().Be(3m);
        dropped.HoursOf(OrderTaskReportTables.ResourceMissing).Should().Be(2.5m);
        dropped.HoursOf(OrderTaskReportTables.WithoutReport).Should().Be(6m);
        dropped.RowsOf(OrderTaskReportTables.TaskMissing).Should().Be(2);
        dropped.HoursOf(OrderTaskReportTables.TaskMissing).Should().Be(12m);
        dropped.TotalHours.Should().Be(31.5m);

        report.Issues.Should().Contain(issue => issue.StartsWith("1 übernommene Ist-Zeilen tragen im Altsystem einen Rechnungsbezug", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains("tblPostOrderTaskExtra.json' fehlt", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("1 × weitere Rückmeldung derselben Etappe", StringComparison.Ordinal) && issue.EndsWith("(intPostOrderTaskID: 1).", StringComparison.Ordinal));

        // Der Bericht nennt nur alte Schlüssel, keine Inhalte und keine Namen.
        report.Issues.Should().NotContain(issue =>
            issue.Contains("Umzug", StringComparison.Ordinal) || issue.Contains("dkeller", StringComparison.Ordinal) || issue.Contains("mstuder", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Die_Rueckmeldung_traegt_die_Werte_des_Altsystems()
    {
        var run = await RunTaskReportsAsync(Write("tblPostOrderTask.json", ReportRows()), Write("tblPostOrderTaskResource.json", ResourceRows()));

        run.Reports.Select(report => report.LegacyId).Should().BeEquivalentTo(new int?[] { 2, 3, 9 });

        var invoiced = run.Reports.Single(report => report.LegacyId == 2);
        invoiced.TenantId.Should().Be(_tenant);
        invoiced.TaskId.Value.Should().Be(_task100);
        invoiced.OrderId.Value.Should().Be(_order1);
        invoiced.Status.Should().Be(35);
        invoiced.IsAutomatic.Should().BeFalse();
        invoiced.Description.Should().Be("Umzug Büro (Nachtrag)");
        invoiced.DateFrom.Should().Be(new DateOnly(2021, 3, 4));
        invoiced.DateTo.Should().Be(new DateOnly(2021, 3, 5));
        invoiced.TimeFrom.Should().Be(new TimeOnly(8, 0));
        invoiced.TimeTo.Should().Be(new TimeOnly(17, 0));
        invoiced.CreatedBy.Should().Be("mstuder");
        invoiced.ModifiedBy.Should().Be("altsystem:dkeller");

        var automatic = run.Reports.Single(report => report.LegacyId == 3);
        automatic.TaskId.Value.Should().Be(_task101);
        automatic.Status.Should().Be(30, "der Altwert 7 ist kein Status der Rückmeldung");
        automatic.IsAutomatic.Should().BeTrue("Text der Rechnung und keine Ist-Zeile");
        automatic.DateFrom.Should().Be(new DateOnly(2021, 4, 1), "01.01.1900 wird das Datum der Etappe");
        automatic.DateTo.Should().BeNull();
        automatic.TimeFrom.Should().BeNull();
        automatic.TimeTo.Should().BeNull();

        var withRows = run.Reports.Single(report => report.LegacyId == 9);
        withRows.TaskId.Value.Should().Be(_task104);
        withRows.OrderId.Value.Should().Be(_order2, "massgebend ist der Auftrag der Etappe");
        withRows.Status.Should().Be(45);
        withRows.IsAutomatic.Should().BeFalse("die Etappe hat Ist-Zeilen");
    }

    [Fact]
    public async Task Die_Ist_Zeilen_haengen_an_der_geltenden_Rueckmeldung_ihrer_Etappe()
    {
        var run = await RunTaskReportsAsync(Write("tblPostOrderTask.json", ReportRows()), Write("tblPostOrderTaskResource.json", ResourceRows()));
        var winner = run.Reports.Single(report => report.LegacyId == 2);
        var other = run.Reports.Single(report => report.LegacyId == 9);

        run.Resources.Select(resource => resource.LegacyId).Should().BeEquivalentTo(new int?[] { 11, 12, 15, 18, 21, 22 });

        var employee = run.Resources.Single(resource => resource.LegacyId == 11);
        employee.ReportId.Should().Be(winner.Id);
        employee.TaskId.Value.Should().Be(_task100);
        employee.AssignmentId!.Value.Value.Should().Be(_assignment900);
        employee.ResourceKind.Should().Be(OrderResourceKinds.Employee);
        employee.ResourceId.Should().Be(_employee5);
        employee.FunctionId.Should().Be(_function3);
        employee.DateFrom.Should().Be(new DateOnly(2021, 3, 4));
        employee.DateTo.Should().Be(new DateOnly(2021, 3, 4));
        employee.TimeFrom.Should().Be(new TimeOnly(7, 0));
        employee.HoursWorked.Should().Be(4m);
        employee.Origin.Should().Be(FeedbackOrigins.Import);
        employee.InvoiceId.Should().BeNull("den Rechnungsbezug trägt «order-report-links» nach");
        employee.ModifiedBy.Should().Be("altsystem:dkeller");

        var vehicle = run.Resources.Single(resource => resource.LegacyId == 12);
        vehicle.ReportId.Should().Be(winner.Id, "die Zeile der verdrängten Rückmeldung 1 hängt an der geltenden Rückmeldung 2");
        vehicle.ResourceKind.Should().Be(OrderResourceKinds.Vehicle);
        vehicle.ResourceId.Should().Be(_vehicle7);
        vehicle.Kilometres.Should().Be(120.5m);
        vehicle.AssignmentId.Should().BeNull();

        var agency = run.Resources.Single(resource => resource.LegacyId == 15);
        agency.ReportId.Should().Be(other.Id);
        agency.ResourceKind.Should().Be(OrderResourceKinds.AgencyEmployee);
        agency.ResourceId.Should().Be(_agencyEmployee5);

        run.Resources.Single(resource => resource.LegacyId == 18).AssignmentId.Should().BeNull("die Zuteilung 901 gehört zu einer anderen Etappe");

        var payroll = run.Resources.Single(resource => resource.LegacyId == 22);
        payroll.DateFrom.Should().Be(new DateOnly(2021, 5, 3));
        payroll.DateTo.Should().Be(new DateOnly(2021, 5, 3), "«Datum bis» vor «Datum von» wird «Datum von»");
        payroll.BreakHours.Should().Be(0m, "eine negative Pause wird 0");
        payroll.IsPayrollTransferred.Should().BeTrue();
        payroll.PayrollTransferredAt.Should().Be(new DateTime(2021, 6, 1, 10, 0, 0));
        payroll.InvoiceId.Should().BeNull("999999 ist der Platzhalter «keine Rechnung»");
        payroll.IsLocked.Should().BeTrue("an den Lohn übertragen");
    }

    [Fact]
    public async Task Ein_zweiter_Lauf_legt_nichts_neu_an_und_aendert_nichts()
    {
        var reportFile = Write("tblPostOrderTask.json", ReportRows());
        var resourceFile = Write("tblPostOrderTaskResource.json", ResourceRows());
        var first = await RunTaskReportsAsync(reportFile, resourceFile);

        var second = await RunTaskReportsAsync(reportFile, resourceFile, first.Reports, first.Resources);

        second.Reports.Should().BeEmpty();
        second.Resources.Should().BeEmpty();
        second.Report.Imported.Should().Be(0);
        second.Report.Updated.Should().Be(0);
        second.Report.Unchanged.Should().Be(9);
        second.Report.MarkedDeleted.Should().Be(0);
        second.Report.NotUpdatedChanged.Should().Be(0);
        second.Report.SkippedDeleted.Should().Be(first.Report.SkippedDeleted);
        second.Report.NotImported.Should().Be(first.Report.NotImported);
        second.Report.Failed.Should().Be(first.Report.Failed, "was fehlschlug, wird wieder versucht");
        second.Report.Counts["tblPostOrderTask: unverändert"].Should().Be(3);
        second.Report.Counts["tblPostOrderTaskResource: unverändert"].Should().Be(6);
        first.Resources.Single(resource => resource.LegacyId == 11).HoursWorked.Should().Be(4m);
    }

    [Fact]
    public async Task Ein_geaenderter_Export_wird_nachgefuehrt_ausser_wo_das_neue_System_schon_geaendert_hat()
    {
        var first = await RunTaskReportsAsync(Write("tblPostOrderTask.json", ReportRows()), Write("tblPostOrderTaskResource.json", ResourceRows()));
        var touched = first.Resources.Single(resource => resource.LegacyId == 12);
        touched.SetModified(DateTimeOffset.UtcNow, "anna");

        var reports = ReportRows();
        reports.Single(row => (int)row["intPostOrderTaskID"]! == 2)["intStatus"] = 40;
        reports.Single(row => (int)row["intPostOrderTaskID"]! == 2)["strDescription"] = "Umzug Büro, zweiter Nachtrag";
        var resources = ResourceRows();
        resources.Single(row => (int)row["intPostTaskResourceID"]! == 11)["decHoursWorked"] = "5.50";
        resources.Single(row => (int)row["intPostTaskResourceID"]! == 12)["decKm"] = "130.00";
        resources.Single(row => (int)row["intPostTaskResourceID"]! == 21)["dbStatus"] = "D";

        var second = await RunTaskReportsAsync(
            Write("tblPostOrderTask.json", reports),
            Write("tblPostOrderTaskResource.json", resources),
            first.Reports,
            first.Resources);

        second.Report.Imported.Should().Be(0);
        second.Report.Updated.Should().Be(2);
        second.Report.NotUpdatedChanged.Should().Be(1);
        second.Report.MarkedDeleted.Should().Be(1);
        second.Report.Unchanged.Should().Be(5);

        var report = first.Reports.Single(entry => entry.LegacyId == 2);
        report.Status.Should().Be(40);
        report.Description.Should().Be("Umzug Büro, zweiter Nachtrag");
        first.Resources.Single(resource => resource.LegacyId == 11).HoursWorked.Should().Be(5.5m);
        touched.Kilometres.Should().Be(120.5m, "im neuen System geändert: bleibt unberührt");
        first.Resources.Single(resource => resource.LegacyId == 21).IsDeleted.Should().BeTrue("im Altsystem inzwischen gelöscht");
    }

    [Fact]
    public async Task Eine_im_neuen_System_erfasste_Rueckmeldung_wird_nicht_ueberschrieben()
    {
        var reportFile = Write("tblPostOrderTask.json", [ReportRow(2, 100, status: 35)]);
        var resourceFile = Write("tblPostOrderTaskResource.json", [ResourceRow(11, 2, 100, hours: "4.00")]);

        var run = await RunTaskReportsAsync(reportFile, resourceFile, tasksReportedHere: [_task100]);

        run.Reports.Should().BeEmpty();
        run.Resources.Should().BeEmpty();
        run.Report.NotImported.Should().Be(1);
        run.Report.Failed.Should().Be(1, "die Ist-Zeile findet keine übernommene Rückmeldung");
        run.Tables.Dropped.HoursOf(OrderTaskReportTables.ReportMissing).Should().Be(4m);
    }

    [Fact]
    public async Task Eine_im_neuen_System_erfasste_Ist_Zeile_derselben_Ressource_am_selben_Tag_bleibt()
    {
        var reportFile = Write("tblPostOrderTask.json", [ReportRow(2, 100, status: 35)]);
        var first = await RunTaskReportsAsync(reportFile, Write("tblPostOrderTaskResource.json", []));
        var report = first.Reports.Single();

        // In der Maske wurde für Mitarbeiter 5 am 04.03.2021 schon eine Zeile erfasst (ohne alten Schlüssel).
        var enteredHere = new Dictionary<OrderReportResourceKey, int?>
        {
            [new OrderReportResourceKey(report.Id.Value, OrderResourceKinds.Employee, _employee5, new DateOnly(2021, 3, 4))] = null,
        };
        var resourceFile = Write(
            "tblPostOrderTaskResource.json",
            [ResourceRow(11, 2, 100, hours: "4.00"), ResourceRow(12, 2, 100, type: 2, resource: 7, km: "50.00")]);

        var second = await RunTaskReportsAsync(reportFile, resourceFile, first.Reports, resourceKeys: enteredHere);

        second.Resources.Select(resource => resource.LegacyId).Should().BeEquivalentTo(new int?[] { 12 });
        second.Report.Failed.Should().Be(1);
        second.Tables.Dropped.HoursOf(OrderTaskReportTables.ResourceDayTaken).Should().Be(4m);
    }

    [Fact]
    public async Task Ein_Export_mit_doppeltem_Schluessel_bricht_ab_bevor_etwas_entsteht()
    {
        var reportFile = Write("tblPostOrderTask.json", [ReportRow(2, 100), ReportRow(2, 101)]);
        var resourceFile = Write("tblPostOrderTaskResource.json", [ResourceRow(11, 2, 100, hours: "4.00")]);
        var created = new List<object>();

        var act = () => RunTaskReportsAsync(reportFile, resourceFile, createdSink: created);

        (await act.Should().ThrowAsync<InvalidDataException>()).WithMessage("*intPostOrderTaskID mehrfach: 2*");
        created.Should().BeEmpty();
    }

    [Fact]
    public async Task Zuschlaege_werden_gezaehlt_und_nicht_uebernommen()
    {
        var extraFile = Write(
            "tblPostOrderTaskExtra.json",
            [
                new() { ["intPostExtraID"] = 1, ["intPostTaskResourceID"] = 11, ["intType"] = 1, ["decAmount"] = "20.00", ["intCompanyID"] = 1, ["dbStatus"] = "U" },
                new() { ["intPostExtraID"] = 2, ["intPostTaskResourceID"] = 11, ["intType"] = 1, ["decAmount"] = "5.00", ["intCompanyID"] = 1, ["dbStatus"] = "D" },
                new() { ["intPostExtraID"] = 3, ["intPostTaskResourceID"] = 12, ["intType"] = 2, ["decAmount"] = "7.00", ["intCompanyID"] = 2, ["dbStatus"] = "U" },
            ]);

        var run = await RunTaskReportsAsync(
            Write("tblPostOrderTask.json", [ReportRow(2, 100)]),
            Write("tblPostOrderTaskResource.json", [ResourceRow(11, 2, 100, hours: "4.00")]),
            extraFile: extraFile);

        run.Report.Counts["tblPostOrderTaskExtra: Quellzeilen"].Should().Be(3);
        run.Tables.ResourceRun.Findings.CountOf("Zuschlag (tblPostOrderTaskExtra); nicht übernommen (Reg. C-060)").Should().Be(1);
        run.Report.Issues.Should().Contain(issue => issue.EndsWith("(intPostExtraID: 1).", StringComparison.Ordinal));
        run.Report.Issues.Should().NotContain(issue => issue.Contains("fehlt", StringComparison.Ordinal));
        run.Report.Imported.Should().Be(2);
    }

    // ----- order-position-reports -----

    [Fact]
    public async Task Amortisationszeilen_werden_zugeordnet_und_je_Grund_gezaehlt()
    {
        var run = await RunPositionReportsAsync(Write("tblPostOrderDetail.json", PositionRows()));
        var report = run.Report;

        report.SourceRows.Should().Be(13);
        report.OtherCompany.Should().Be(1);
        report.Imported.Should().Be(5);
        report.SkippedDeleted.Should().Be(3);
        report.NotImported.Should().Be(1);
        report.Failed.Should().Be(3);
        report.Counts["nicht übernommen: im Altsystem gelöscht"].Should().Be(1);
        report.Counts["nicht übernommen: Auftrag im Altsystem gelöscht"].Should().Be(1);
        report.Counts["nicht übernommen: " + OrderPositionReportTable.OtherRowOfPosition].Should().Be(1);
        report.Counts["Artikel heute weder Verkauf (1) noch Miete (3); übernommen (fehlt wie im Original im Druck)"].Should().Be(1);

        var findings = run.Table.Run.Findings;
        findings.CountOf(OrderReportSkips.Deleted).Should().Be(1);
        findings.CountOf(OrderReportSkips.Because("Auftrag im Altsystem gelöscht")).Should().Be(1);
        findings.CountOf("ohne Artikel (intItemID leer oder 0; Scheinzeile, F-Rm-12); nicht übernommen").Should().Be(1);
        findings.CountOf("Betrag des Altsystems (decGrossAmount) weicht von Menge × Preis ab; neu gerechnet (RF-10, F-Rm-14)").Should().Be(1);
        findings.CountOf("Etappe der Position weicht von der Etappe der Zeile ab; massgebend ist die Zeile").Should().Be(1);
        findings.CountOf("für die Position besteht im neuen System bereits eine andere Amortisationszeile; nicht übernommen (ein späterer Lauf versucht es wieder)").Should().Be(1);
        report.Issues.Should().Contain(issue => issue.StartsWith("intItemID: 1 Schlüssel ohne Artikel im neuen System (intItemID: 999)", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains("(intOrderDID: 702)", StringComparison.Ordinal) && issue.Contains("Position im Altsystem gelöscht", StringComparison.Ordinal));
        report.Issues.Should().NotContain(issue => issue.Contains("Karton", StringComparison.Ordinal));

        run.Created.Select(entry => entry.LegacyId).Should().BeEquivalentTo(new int?[] { 31, 32, 35, 36, 41 });

        var winner = run.Created.Single(entry => entry.LegacyId == 31);
        winner.OrderId.Value.Should().Be(_order1);
        winner.TaskId.Value.Should().Be(_task100);
        winner.PositionId!.Value.Value.Should().Be(_position700);
        winner.ItemId.Should().Be(Id(50));
        winner.ItemNumber.Should().Be("A-50");
        winner.ItemName.Should().Be("Karton");
        winner.GroupTypeNumber.Should().Be(1);
        winner.AmortizedQuantity.Should().Be(3m);
        winner.UnitPrice.Should().Be(10m);
        winner.Amount.Should().Be(30m, "gerechnet, nicht der stehengebliebene Betrag 20.00 des Altsystems");

        var additional = run.Created.Single(entry => entry.LegacyId == 32);
        additional.IsAdditional.Should().BeTrue();
        additional.Amount.Should().Be(6m);

        run.Created.Single(entry => entry.LegacyId == 35).PositionId.Should().BeNull("die Position ist gelöscht; die Zeile bleibt wie im Druck des Originals");
        run.Created.Single(entry => entry.LegacyId == 36).PositionId.Should().BeNull("die Position fehlt im neuen System");

        var otherTask = run.Created.Single(entry => entry.LegacyId == 41);
        otherTask.TaskId.Value.Should().Be(_task101, "massgebend ist die Etappe der Zeile");
        otherTask.PositionId!.Value.Value.Should().Be(_position701);
    }

    [Fact]
    public async Task Ein_zweiter_Lauf_der_Amortisationszeilen_legt_nichts_neu_an_ein_geaenderter_wird_nachgefuehrt()
    {
        var first = await RunPositionReportsAsync(Write("tblPostOrderDetail.json", PositionRows()));

        var second = await RunPositionReportsAsync(Write("tblPostOrderDetail.json", PositionRows()), first.Created);

        second.Created.Should().BeEmpty();
        second.Report.Imported.Should().Be(0);
        second.Report.Updated.Should().Be(0);
        second.Report.Unchanged.Should().Be(5);
        second.Report.Failed.Should().Be(first.Report.Failed);
        second.Report.SkippedDeleted.Should().Be(first.Report.SkippedDeleted);

        var rows = PositionRows();
        rows.Single(row => (int)row["intPostOrderDID"]! == 31)["decQtyPost"] = "4.00";
        var third = await RunPositionReportsAsync(Write("tblPostOrderDetail.json", rows), first.Created);

        third.Report.Imported.Should().Be(0);
        third.Report.Updated.Should().Be(1);
        third.Report.Unchanged.Should().Be(4);
        var changed = first.Created.Single(entry => entry.LegacyId == 31);
        changed.AmortizedQuantity.Should().Be(4m);
        changed.Amount.Should().Be(40m);
    }

    // ----- Abfragen der Nachschlagetabellen -----

    [Fact]
    public void Die_Abfragen_der_Nachschlagetabellen_lassen_sich_nach_SQL_uebersetzen()
    {
        using var context = CreateContext();

        OrderReportLookups.ReportsQuery(context, _tenant).Select(report => new { report.Id, report.TaskId, report.LegacyId }).ToQueryString()
            .Should().Contain("order_task_reports").And.NotContain("order_task_report_resources", "die Ist-Zeilen werden hier nicht mitgeladen");
        OrderReportLookups.AssignmentsQuery(context, _tenant, [900, 901]).Select(assignment => new { assignment.Id, assignment.TaskId, assignment.LegacyId }).ToQueryString()
            .Should().Contain("order_task_assignments").And.Contain("legacy_id");
        OrderReportLookups.ResourceKeysQuery(context, _tenant, [_task100, _task101]).Select(row => new { row.ReportId, row.ResourceKind, row.ResourceId, row.DateFrom, row.LegacyId }).ToQueryString()
            .Should().Contain("order_task_report_resources").And.Contain("report_id");
        OrderReportLookups.PositionsQuery(context, _tenant, [700, 701]).Select(position => new { position.Id, position.TaskId, position.IsDeleted, position.LegacyId }).ToQueryString()
            .Should().Contain("order_positions").And.Contain("legacy_id");
        OrderReportLookups.PositionReportsQuery(context, _tenant, [_position700, _position701]).Select(report => new { report.PositionId, report.LegacyId }).ToQueryString()
            .Should().Contain("order_position_reports").And.Contain("position_id");
    }

    // ----- Aufbau -----

    private static Guid Id(int number) => new(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-7000-8000-{number:D12}"));

    private static OrderDbContext CreateContext()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(_tenant));
        var options = new DbContextOptionsBuilder<OrderDbContext>()
            .UseNpgsql("Host=localhost;Database=helios_model_only")
            .Options;
        return new OrderDbContext(options, tenantContext);
    }

    private static Dictionary<int, OrderTaskTarget> Tasks() => new()
    {
        [100] = new OrderTaskTarget(_task100, _order1, IsOption: false, IsDeleted: false),
        [101] = new OrderTaskTarget(_task101, _order1, IsOption: false, IsDeleted: false),
        [102] = new OrderTaskTarget(_task102, _order2, IsOption: false, IsDeleted: true),
        [104] = new OrderTaskTarget(_task104, _order2, IsOption: false, IsDeleted: false),
    };

    private string Write(string fileName, List<Dictionary<string, object?>> rows)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllText(path, JsonSerializer.Serialize(rows));
        return path;
    }

    private sealed record TaskReportRun(
        OrderImportReport Report,
        OrderTaskReportTables Tables,
        List<OrderTaskReport> Reports,
        List<OrderTaskReportResource> Resources);

    /// <summary>
    /// Ein Probelauf des Befehls «order-task-reports» in Blöcken zu drei Zeilen. Bereits übernommene
    /// Zeilen (eines früheren Laufs) werden dem Kontext angehängt, wie wenn sie geladen worden wären.
    /// </summary>
    private static async Task<TaskReportRun> RunTaskReportsAsync(
        string reportFile,
        string resourceFile,
        IReadOnlyList<OrderTaskReport>? knownReports = null,
        IReadOnlyList<OrderTaskReportResource>? knownResources = null,
        string? extraFile = null,
        HashSet<Guid>? tasksReportedHere = null,
        List<object>? createdSink = null,
        Dictionary<OrderReportResourceKey, int?>? resourceKeys = null)
    {
        knownReports ??= [];
        knownResources ??= [];
        await using var context = CreateContext();
        var reports = new List<OrderTaskReport>();
        var resources = new List<OrderTaskReportResource>();
        context.ChangeTracker.Tracked += (_, args) =>
        {
            if (args.Entry.State != EntityState.Added)
            {
                return;
            }

            createdSink?.Add(args.Entry.Entity);
            switch (args.Entry.Entity)
            {
                case OrderTaskReport report:
                    reports.Add(report);
                    break;
                case OrderTaskReportResource resource:
                    resources.Add(resource);
                    break;
            }
        };

        var importReport = new OrderImportReport { Command = OrderTaskReportImport.Command, DryRun = true, LegacyCompanyId = 1 };
        var assignments = new Dictionary<int, OrderReportAssignmentTarget>
        {
            [900] = new(_assignment900, _task100),
            [901] = new(_assignment901, _task101),
        };
        var tables = new OrderTaskReportTables
        {
            Run = new OrderImportRun(_tenant, dryRun: true, legacyCompanyId: 1, importReport),
            Context = context,
            BlockSize = 3,
            Tasks = Tasks(),
            Functions = new Dictionary<int, Guid> { [3] = _function3 },
            Resources = new OrderResourceTargets(
                new Dictionary<int, Guid> { [5] = _employee5, [6] = _employee6 },
                new Dictionary<int, Guid> { [7] = _vehicle7 },
                new Dictionary<int, Guid> { [5] = _agencyEmployee5 },
                new Dictionary<int, Guid>()),
            KnownReports = knownReports.ToDictionary(report => report.LegacyId!.Value, report => report.Id.Value),
            KnownResources = knownResources.ToDictionary(resource => resource.LegacyId!.Value, resource => resource.Id.Value),
            ReportsByTask = knownReports.Where(report => !report.IsDeleted).ToDictionary(report => report.TaskId.Value, report => report.Id.Value),
            TasksReportedHere = tasksReportedHere ?? [],
            LoadReports = (ids, _) => Task.FromResult(Attach(context, knownReports.Where(report => ids.Contains(report.LegacyId!.Value)))),
            LoadResources = (ids, _) => Task.FromResult(Attach(context, knownResources.Where(resource => ids.Contains(resource.LegacyId!.Value)))),
            LoadAssignments = (ids, _) => Task.FromResult(assignments.Where(entry => ids.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value)),
            LoadResourceKeys = (ids, _) => Task.FromResult((resourceKeys ?? []).Where(entry => ids.Contains(entry.Key.ReportId)).ToDictionary(entry => entry.Key, entry => entry.Value)),
        };

        await tables.RunAsync(reportFile, resourceFile, extraFile, CancellationToken.None);

        context.ChangeTracker.Entries().Should().BeEmpty("nach jedem Block ist der Kontext leer; im Probelauf wird nichts gespeichert");
        return new TaskReportRun(importReport, tables, reports, resources);
    }

    private sealed record PositionReportRun(OrderImportReport Report, OrderPositionReportTable Table, List<OrderPositionReport> Created);

    private static async Task<PositionReportRun> RunPositionReportsAsync(string file, IReadOnlyList<OrderPositionReport>? known = null)
    {
        known ??= [];
        await using var context = CreateContext();
        var created = new List<OrderPositionReport>();
        context.ChangeTracker.Tracked += (_, args) =>
        {
            if (args.Entry.State == EntityState.Added && args.Entry.Entity is OrderPositionReport report)
            {
                created.Add(report);
            }
        };

        var importReport = new OrderImportReport { Command = OrderPositionReportImport.Command, DryRun = true, LegacyCompanyId = 1 };
        var positions = new Dictionary<int, OrderReportPositionTarget>
        {
            [700] = new(_position700, _task100, IsDeleted: false),
            [701] = new(_position701, _task100, IsDeleted: false),
            [702] = new(_position702, _task101, IsDeleted: true),
            [705] = new(_position705, _task101, IsDeleted: false),
        };

        // Für die Position 705 besteht eine im neuen System erfasste Amortisationszeile.
        var taken = new Dictionary<Guid, int?> { [_position705] = null };
        var table = new OrderPositionReportTable
        {
            Run = new OrderImportRun(_tenant, dryRun: true, legacyCompanyId: 1, importReport),
            Context = context,
            BlockSize = 3,
            Tasks = Tasks(),
            Items = new Dictionary<int, OrderPositionItem>
            {
                [50] = new(Id(50), "A-50", "Karton", 1, 1, false, true, false, null),
                [51] = new(Id(51), "A-51", "Kleiderbox", 1, 3, false, true, false, null),
                [52] = new(Id(52), "A-52", "Montage", 2, 2, false, true, false, null),
            },
            Known = known.ToDictionary(report => report.LegacyId!.Value, report => report.Id.Value),
            LoadExisting = (ids, _) => Task.FromResult(Attach(context, known.Where(report => ids.Contains(report.LegacyId!.Value)))),
            LoadPositions = (ids, _) => Task.FromResult(positions.Where(entry => ids.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value)),
            LoadPositionReports = (ids, _) => Task.FromResult(taken.Where(entry => ids.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value)),
        };

        await table.RunAsync(file, CancellationToken.None);

        context.ChangeTracker.Entries().Should().BeEmpty();
        return new PositionReportRun(importReport, table, created);
    }

    private static List<TEntity> Attach<TEntity>(OrderDbContext context, IEnumerable<TEntity> entities)
        where TEntity : class
    {
        var list = entities.ToList();
        foreach (var entity in list)
        {
            context.Attach(entity);
        }

        return list;
    }

    // ----- Exporte, wie sie scripts/20_export_masterdata.py schreibt (Dezimalzahlen und Daten als Text) -----

    private static Dictionary<string, object?> ReportRow(
        int id,
        int? task,
        int? status = 30,
        string? description = "Umzug Büro",
        string dbStatus = "U",
        int company = 1,
        bool isTaskDeleted = false,
        int order = 1,
        string? from = "2021-03-04 00:00:00",
        string? to = "2021-03-05 00:00:00",
        string? timeFrom = "1900-01-01 08:00:00",
        string? timeTo = "1900-01-01 17:00:00") => new()
        {
            ["intPostOrderTaskID"] = id,
            ["intOrderTaskID"] = task,
            ["intOrderID"] = order,
            ["intTaskOrderID"] = 1,
            ["IsOrderDeleted"] = 0,
            ["IsTaskDeleted"] = isTaskDeleted ? 1 : 0,
            ["dtmTaskDateFrom"] = "2021-04-01 00:00:00",
            ["intStatus"] = status,
            ["strDescription"] = description,
            ["dtmDateFrom"] = from,
            ["dtmDateTo"] = to,
            ["dtmTimeFrom"] = timeFrom,
            ["dtmTimeTo"] = timeTo,
            ["intCompanyID"] = company,
            ["dbStatus"] = dbStatus,
            ["intCreatedBy"] = 12,
            ["strCreatedByName"] = "mstuder",
            ["dtmCreatedDate"] = "2021-03-03 10:00:00",
            ["intUpdatedBy"] = 17,
            ["strUpdatedByName"] = "dkeller",
            ["dtmUpdatedDate"] = "2021-03-05 08:00:00",
        };

    /// <summary>Neun Zeilen: 2, 3 und 9 werden übernommen (siehe Erwartungen im ersten Test).</summary>
    private static List<Dictionary<string, object?>> ReportRows() =>
    [
        ReportRow(1, 100),                                                   // verdrängt von 2 (gleiche Etappe, tieferer Schlüssel)
        ReportRow(2, 100, status: 35, description: "Umzug Büro (Nachtrag)"),
        ReportRow(3, 101, status: 7, description: "automatisch rückgemeldet", from: "1900-01-01 00:00:00", to: null, timeFrom: "1900-01-01 00:00:00", timeTo: "1900-01-01 00:00:00"),
        ReportRow(4, 100, dbStatus: "D"),                                    // gelöscht
        ReportRow(5, 103),                                                   // Etappe fehlt im neuen System
        ReportRow(6, 105, isTaskDeleted: true),                              // Etappe im Altsystem gelöscht
        ReportRow(7, 100, company: 2),                                       // andere Firma
        ReportRow(8, 102),                                                   // Etappe im neuen System gelöscht
        ReportRow(9, 104, status: 45, description: "automatisch rückgemeldet", order: 9),   // hat Ist-Zeilen; intOrderID weicht ab
    ];

    private static Dictionary<string, object?> ResourceRow(
        int id,
        int report,
        int? task,
        int type = 1,
        int resource = 5,
        string? hours = "0.00",
        string? km = "0.00",
        string from = "2021-03-04 00:00:00",
        string? to = "2021-03-04 00:00:00",
        int assignment = 0,
        int function = 0,
        int invoice = 0,
        string dbStatus = "U",
        int company = 1,
        bool isReportDeleted = false,
        string? breakHours = "0.00",
        string? expenses = "0.00",
        string? amount = "0.00",
        bool isTransferred = false,
        string? transferredAt = "1900-01-01 00:00:00") => new()
        {
            ["intPostTaskResourceID"] = id,
            ["intPostOrderTaskID"] = report,
            ["intOrderTaskID"] = task,
            ["IsReportDeleted"] = isReportDeleted ? 1 : 0,
            ["IsOrderDeleted"] = 0,
            ["IsTaskDeleted"] = 0,
            ["dtmTaskDateFrom"] = "2021-04-01 00:00:00",
            ["intTaskResourceID"] = assignment,
            ["intInvoiceID"] = invoice,
            ["intResourceType"] = type,
            ["intResourceID"] = resource,
            ["intFunctionID"] = function,
            ["dtmDateFrom"] = from,
            ["dtmDateTo"] = to,
            ["dtmTimeFrom"] = "1900-01-01 07:00:00",
            ["dtmTimeTo"] = "1900-01-01 12:00:00",
            ["decHoursWorked"] = hours,
            ["decKm"] = km,
            ["decBreak"] = breakHours,
            ["decExpenses"] = expenses,
            ["decAmount"] = amount,
            ["dtmAbacusTransferDate"] = transferredAt,
            ["IsTransferred"] = isTransferred ? 1 : 0,
            ["intCompanyID"] = company,
            ["dbStatus"] = dbStatus,
            ["intCreatedBy"] = 12,
            ["strCreatedByName"] = "mstuder",
            ["dtmCreatedDate"] = "2021-03-04 18:00:00",
            ["intUpdatedBy"] = 17,
            ["strUpdatedByName"] = "dkeller",
            ["dtmUpdatedDate"] = "2021-03-05 08:00:00",
        };

    /// <summary>Fünfzehn Zeilen: 11, 12, 15, 18, 21 und 22 werden übernommen.</summary>
    private static List<Dictionary<string, object?>> ResourceRows() =>
    [
        ResourceRow(10, 1, 100, hours: "8.00", assignment: 900, function: 3),          // verdrängt von 11 (gleiche Ressource, gleiches Datum)
        ResourceRow(11, 2, 100, hours: "4.00", assignment: 900, function: 3),
        ResourceRow(12, 1, 100, type: 2, resource: 7, km: "120.50"),                   // Zeile der verdrängten Rückmeldung 1
        ResourceRow(13, 2, 100, resource: 0, hours: "3.00"),                           // Ressource nicht zuordenbar
        ResourceRow(14, 2, 100, resource: 99, hours: "2.50"),                          // Ressource fehlt im neuen System
        ResourceRow(15, 9, 104, resource: 100005, hours: "6.00"),                      // Agenturmitarbeiter 5
        ResourceRow(16, 2, 100, resource: 6, hours: "1.00", dbStatus: "D"),            // gelöscht
        ResourceRow(17, 4, 100, resource: 6, hours: "1.00", isReportDeleted: true),    // Rückmeldung gelöscht
        ResourceRow(18, 9, 104, resource: 6, hours: "1.00", assignment: 901, expenses: "12.50", amount: "3.00"),
        ResourceRow(19, 77, null, resource: 6, hours: "6.00"),                         // ohne Rückmeldung
        ResourceRow(20, 5, 103, resource: 6, hours: "7.00"),                           // Etappe fehlt im neuen System
        ResourceRow(21, 9, 104, type: 2, resource: 7, km: "10.00", from: "2021-05-02 00:00:00", to: "2021-05-02 00:00:00", invoice: 4711),
        ResourceRow(22, 9, 104, hours: "2.00", from: "2021-05-03 00:00:00", to: "2021-05-01 00:00:00", invoice: 999999, breakHours: "-1.00", isTransferred: true, transferredAt: "2021-06-01 10:00:00"),
        ResourceRow(23, 2, 100, resource: 6, hours: "9.00", company: 2),               // andere Firma
        ResourceRow(24, 8, 102, resource: 6, hours: "5.00"),                           // Etappe im neuen System gelöscht
    ];

    private static Dictionary<string, object?> PositionRow(
        int id,
        int position,
        int? task,
        int item,
        string quantity = "1.00",
        string price = "10.00",
        string? gross = null,
        string dbStatus = "U",
        int company = 1,
        bool isOrderDeleted = false,
        bool isPositionDeleted = false) => new()
        {
            ["intPostOrderDID"] = id,
            ["intOrderDID"] = position,
            ["intOrderID"] = 1,
            ["intOrderTaskID"] = task,
            ["IsOrderDeleted"] = isOrderDeleted ? 1 : 0,
            ["IsTaskDeleted"] = 0,
            ["IsPositionDeleted"] = isPositionDeleted ? 1 : 0,
            ["intItemID"] = item,
            ["decQtyPost"] = quantity,
            ["decPrice"] = price,
            ["decGrossAmount"] = gross ?? (decimal.Parse(quantity, CultureInfo.InvariantCulture) * decimal.Parse(price, CultureInfo.InvariantCulture)).ToString("0.00", CultureInfo.InvariantCulture),
            ["intCompanyID"] = company,
            ["dbStatus"] = dbStatus,
            ["intCreatedBy"] = 12,
            ["strCreatedByName"] = "mstuder",
            ["dtmCreatedDate"] = "2021-03-04 18:00:00",
            ["intUpdatedBy"] = 17,
            ["strUpdatedByName"] = "dkeller",
            ["dtmUpdatedDate"] = "2021-03-05 08:00:00",
        };

    /// <summary>Dreizehn Zeilen: 31, 32, 35, 36 und 41 werden übernommen.</summary>
    private static List<Dictionary<string, object?>> PositionRows() =>
    [
        PositionRow(30, 700, 100, 50, quantity: "2.00"),                               // verdrängt von 31 (gleiche Position)
        PositionRow(31, 700, 100, 50, quantity: "3.00", gross: "20.00"),               // Betrag des Altsystems weicht ab
        PositionRow(32, 0, 100, 51, quantity: "1.50", price: "4.00"),                  // Zusatzposition
        PositionRow(33, 0, 100, 0),                                                    // Scheinzeile ohne Artikel
        PositionRow(34, 0, 100, 999),                                                  // Artikel fehlt im neuen System
        PositionRow(35, 702, 101, 50, isPositionDeleted: true),                        // Position gelöscht
        PositionRow(36, 703, 101, 51),                                                 // Position fehlt im neuen System
        PositionRow(37, 701, 100, 50, dbStatus: "D"),                                  // gelöscht
        PositionRow(38, 701, 100, 50, isOrderDeleted: true),                           // Auftrag im Altsystem gelöscht
        PositionRow(39, 0, 199, 50),                                                   // Etappe fehlt im neuen System
        PositionRow(40, 705, 101, 50),                                                 // Position trägt schon eine Zeile des neuen Systems
        PositionRow(41, 701, 101, 52),                                                 // Position einer anderen Etappe, Artikel der Art 2
        PositionRow(42, 700, 100, 50, company: 2),                                     // andere Firma
    ];
}
#endif
