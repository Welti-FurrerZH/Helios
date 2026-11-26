using FluentAssertions;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Tests.Feedback.Domain;

/// <summary>
/// Rückmeldung einer Etappe mit ihren Ist-Zeilen (Entwurf Rückmeldung 3.3, 3.4; RF-31, RF-33, RF-36,
/// RF-39, RF-45) samt den Berichtigungen F-Rm-02, F-Rm-04, F-Rm-05, F-Rm-06 und F-Rm-07.
/// </summary>
public sealed class OrderTaskReportTests
{
    private const int Employee = OrderResourceKinds.Employee;
    private const int Vehicle = OrderResourceKinds.Vehicle;

    private static readonly Guid Invoice = Guid.Parse("0193a5c0-0000-7000-8000-000000000901");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

    // ---- Anlegen ---------------------------------------------------------------------------------

    [Fact]
    public void Anlegen_schreibt_Datum_und_Kunden_Zeit_der_Etappe_ab_mit_Status_30()
    {
        var task = FeedbackTestData.Task();

        var report = OrderTaskReport.Create(OrderTaskReportId.New(), task, null, isAutomatic: false);

        report.TaskId.Should().Be(task.Id);
        report.OrderId.Should().Be(task.OrderId);
        report.Status.Should().Be(OrderStatusRules.Reported);
        report.Description.Should().Be("Umzug Muster", "Vorgabe ist die Bezeichnung der Etappe (RF-40)");
        report.DateFrom.Should().Be(task.DateFrom);
        report.DateTo.Should().Be(task.DateTo);
        report.TimeFrom.Should().Be(new TimeOnly(7, 30), "Kunden-Zeit, nicht Depot-Zeit");
        report.TimeTo.Should().Be(new TimeOnly(16, 0));
        report.Revision.Should().Be(0);
        report.IsAutomatic.Should().BeFalse();
        report.IsLocked.Should().BeFalse();
        report.HasReportedRows.Should().BeFalse();
        report.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Anlegen_nimmt_eine_eigene_Beschreibung_und_kuerzt_Leerraum()
    {
        var report = OrderTaskReport.Create(OrderTaskReportId.New(), FeedbackTestData.Task(), "  Klavier im 3. Stock\r\nohne Lift  ", isAutomatic: true, legacyId: 77);

        report.Description.Should().Be("Klavier im 3. Stock\nohne Lift");
        report.IsAutomatic.Should().BeTrue();
        report.LegacyId.Should().Be(77);

        report.SetDescription(null);
        report.Description.Should().BeEmpty();
        report.Invoking(r => r.SetDescription(new string('x', OrderTaskReport.DescriptionMaxLength + 1)))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TaskReportRules.DescriptionTooLongRule);
    }

    [Fact]
    public void Anlegen_verlangt_Id_und_Etappe()
    {
        var task = FeedbackTestData.Task();

        FluentActions.Invoking(() => OrderTaskReport.Create(OrderTaskReportId.Empty, task, null, false)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => OrderTaskReport.Create(OrderTaskReportId.New(), null!, null, false)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Uebernahme_behaelt_Status_und_Zeiten_des_Altsystems_und_lehnt_fremde_Statuswerte_ab()
    {
        var report = OrderTaskReport.CreateImported(
            OrderTaskReportId.New(),
            OrderTaskId.New(),
            OrderEntryId.New(),
            OrderStatusRules.InvoiceTransferred,
            isAutomatic: false,
            "verrechnet",
            new DateOnly(2019, 3, 4),
            null,
            new TimeOnly(8, 0),
            null,
            legacyId: 123);

        report.Status.Should().Be(45);
        report.IsLocked.Should().BeTrue();
        report.Description.Should().Be("verrechnet");
        report.DateTo.Should().BeNull();
        report.LegacyId.Should().Be(123);

        FluentActions.Invoking(() => OrderTaskReport.CreateImported(
                OrderTaskReportId.New(), OrderTaskId.New(), OrderEntryId.New(), 25, false, null, FeedbackTestData.Day, null, null, null, 1))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TaskReportRules.StatusInvalidRule);
    }

    // ---- RF-33 (F-Rm-04) -------------------------------------------------------------------------

    /// <summary>
    /// Berichtigt F-Rm-04: Im Original geht ein Fahrzeug mit Kilometern ohne Stunden verloren, weil
    /// nur Zeilen mit Stunden ≠ 0 gespeichert werden.
    /// </summary>
    [Fact]
    public void Ein_Fahrzeug_mit_Kilometern_ohne_Stunden_wird_gespeichert_eine_leere_Zeile_faellt_weg()
    {
        var report = FeedbackTestData.Report();

        var created = report.ApplyResources(
            [
                FeedbackTestData.Row(Vehicle, FeedbackTestData.Truck, hours: 0m, kilometres: 12m),
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 0.25m),
                FeedbackTestData.Row(Employee, FeedbackTestData.Beat),
                new TaskReportResourceData(),
            ],
            FeedbackOrigins.Screen);

        created.Select(row => (row.ResourceKind, row.ResourceId, row.HoursWorked, row.Kilometres)).Should().Equal(
            (Vehicle, FeedbackTestData.Truck, 0m, 12m),
            (Employee, FeedbackTestData.Anna, 0.25m, 0m));
        report.Resources.Should().HaveCount(2);
        report.Resources.Should().OnlyContain(row => row.Origin == FeedbackOrigins.Screen && row.TaskId == report.TaskId && row.ReportId == report.Id);
        report.HasReportedRows.Should().BeTrue();
        report.Revision.Should().Be(1);
    }

    /// <summary>
    /// Berichtigt F-Rm-04: Im Original lässt sich die letzte Zeile nicht entfernen (bleibt keine
    /// Zeile mit Stunden, geschieht für die Etappe gar nichts). Hier werden die Zeilen entfernt; der
    /// Status der Rückmeldung bleibt (Entwurf 3.9).
    /// </summary>
    [Fact]
    public void Die_letzte_Zeile_laesst_sich_entfernen_und_der_Status_bleibt()
    {
        var report = FeedbackTestData.Report();
        var saved = report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m)], FeedbackOrigins.Screen).Single();

        var created = report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 0m, id: saved.Id)], FeedbackOrigins.Screen);

        created.Should().BeEmpty();
        report.Resources.Should().BeEmpty();
        report.HasReportedRows.Should().BeFalse();
        report.Status.Should().Be(OrderStatusRules.Reported);
        report.Revision.Should().Be(2);

        report.ApplyResources([], FeedbackOrigins.Screen).Should().BeEmpty();
        report.Revision.Should().Be(3, "jedes Speichern wechselt die Versionsmarke der Rückmeldung");
    }

    [Fact]
    public void Automatisch_bleibt_die_Rueckmeldung_bis_jemand_Ist_Zeilen_speichert()
    {
        var report = FeedbackTestData.Report(isAutomatic: true);

        report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna)], FeedbackOrigins.Screen);
        report.IsAutomatic.Should().BeTrue("ohne Stunden und Kilometer wurde nichts rückgemeldet");

        report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 4m)], FeedbackOrigins.Screen);
        report.IsAutomatic.Should().BeFalse();
    }

    // ---- RF-31 -----------------------------------------------------------------------------------

    [Fact]
    public void Eine_Zeile_mit_Stunden_braucht_Ressource_und_Datum()
    {
        var report = FeedbackTestData.Report();

        Rejects(report, [FeedbackTestData.Row(Employee, Guid.Empty, hours: 2m)], TaskReportRules.ResourceRequiredRule);
        Rejects(report, [FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 2m) with { DateFrom = default }], TaskReportRules.DateFromRequiredRule);
        Rejects(report, [FeedbackTestData.Row(7, FeedbackTestData.Anna, hours: 2m)], TaskReportRules.ResourceKindInvalidRule);
        Rejects(report, [FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 2m, kilometres: 3m)], TaskReportRules.KilometresNotAllowedRule);
        Rejects(report, [FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: -1m)], TaskReportRules.HoursInvalidRule);
        Rejects(report, [FeedbackTestData.Row(Vehicle, FeedbackTestData.Truck, kilometres: -1m)], TaskReportRules.KilometresInvalidRule);

        report.Resources.Should().BeEmpty();
        report.Revision.Should().Be(0);
    }

    [Fact]
    public void Datum_bis_vor_Datum_von_wird_Datum_von()
    {
        var report = FeedbackTestData.Report();

        var row = report.ApplyResources(
            [FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m) with { DateTo = FeedbackTestData.Day.AddDays(-3) }],
            FeedbackOrigins.Screen).Single();

        row.DateFrom.Should().Be(FeedbackTestData.Day);
        row.DateTo.Should().Be(FeedbackTestData.Day);
    }

    // ---- RF-36 (F-Rm-07) -------------------------------------------------------------------------

    /// <summary>Berichtigt F-Rm-07: Mitarbeiter 12 und Fahrzeug 12 sind zwei Ressourcen.</summary>
    [Fact]
    public void Mitarbeiter_und_Fahrzeug_mit_gleichem_Schluessel_sind_zwei_Zeilen()
    {
        var report = FeedbackTestData.Report();

        var created = report.ApplyResources(
            [
                FeedbackTestData.Row(Employee, FeedbackTestData.Twelve, hours: 8m),
                FeedbackTestData.Row(Vehicle, FeedbackTestData.Twelve, hours: 8m, kilometres: 60m),
                FeedbackTestData.Row(Employee, FeedbackTestData.Twelve, hours: 6m, date: FeedbackTestData.Day.AddDays(1)),
            ],
            FeedbackOrigins.Screen);

        created.Should().HaveCount(3);
    }

    [Fact]
    public void Dieselbe_Ressource_am_selben_Tag_nur_einmal()
    {
        var report = FeedbackTestData.Report();
        var saved = report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m)], FeedbackOrigins.Screen).Single();

        Rejects(
            report,
            [
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m, id: saved.Id),
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 2m),
            ],
            TaskReportRules.DuplicateResourceRule);

        report.Resources.Should().ContainSingle().Which.HoursWorked.Should().Be(8m);
    }

    // ---- RF-39 (F-Rm-05) -------------------------------------------------------------------------

    /// <summary>
    /// Berichtigt F-Rm-05: Das Original löscht alle Zeilen und schreibt sie neu; die Pause des
    /// Tablets wird 0. Hier wird je Zeile abgeglichen, und Pause und Herkunft bleiben.
    /// </summary>
    [Fact]
    public void Aendern_einer_Zeile_behaelt_Id_Pause_Herkunft_und_alten_Schluessel()
    {
        var report = FeedbackTestData.Report();
        var assignment = OrderTaskAssignmentId.New();
        var tablet = FeedbackTestData.Imported(
            report,
            FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m) with { AssignmentId = assignment },
            breakHours: 0.75m,
            origin: FeedbackOrigins.Interface);

        var created = report.ApplyResources(
            [
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 7.5m, id: tablet.Id) with
                {
                    FunctionId = null,
                    TimeTo = new TimeOnly(15, 30),
                },
            ],
            FeedbackOrigins.Screen);

        created.Should().BeEmpty("die Zeile wurde geändert, nicht neu angelegt");
        var row = report.Resources.Should().ContainSingle().Subject;
        row.Should().BeSameAs(tablet);
        row.HoursWorked.Should().Be(7.5m);
        row.FunctionId.Should().BeNull();
        row.TimeTo.Should().Be(new TimeOnly(15, 30));
        row.BreakHours.Should().Be(0.75m);
        row.Origin.Should().Be(FeedbackOrigins.Interface);
        row.LegacyId.Should().Be(4711);
        row.AssignmentId.Should().Be(assignment, "die Maske nennt keine Zuteilung; die bestehende bleibt");
    }

    [Fact]
    public void Eine_Zeile_ohne_Id_trifft_die_wegfallende_Zeile_derselben_Ressource_am_selben_Tag()
    {
        var report = FeedbackTestData.Report();
        var tablet = FeedbackTestData.Imported(report, FeedbackTestData.Row(Vehicle, FeedbackTestData.Truck, kilometres: 30m), breakHours: 0.5m);

        var created = report.ApplyResources([FeedbackTestData.Row(Vehicle, FeedbackTestData.Truck, hours: 2m, kilometres: 35m)], FeedbackOrigins.Screen);

        created.Should().BeEmpty();
        var row = report.Resources.Should().ContainSingle().Subject;
        row.Id.Should().Be(tablet.Id);
        row.Kilometres.Should().Be(35m);
        row.HoursWorked.Should().Be(2m);
        row.BreakHours.Should().Be(0.5m);
    }

    [Fact]
    public void Nicht_genannte_Zeilen_werden_entfernt_und_neue_angelegt()
    {
        var report = FeedbackTestData.Report();
        var first = report.ApplyResources(
            [
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m),
                FeedbackTestData.Row(Employee, FeedbackTestData.Beat, hours: 8m),
            ],
            FeedbackOrigins.Screen);
        var anna = first.Single(row => row.ResourceId == FeedbackTestData.Anna);

        var created = report.ApplyResources(
            [
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 9m, id: anna.Id),
                FeedbackTestData.Row(Vehicle, FeedbackTestData.Truck, kilometres: 12m),
            ],
            FeedbackOrigins.Interface);

        created.Should().ContainSingle().Which.Origin.Should().Be(FeedbackOrigins.Interface);
        report.Resources.Select(row => row.ResourceId).Should().BeEquivalentTo([FeedbackTestData.Anna, FeedbackTestData.Truck]);
        report.Resources.Single(row => row.ResourceId == FeedbackTestData.Anna).Origin.Should().Be(FeedbackOrigins.Screen);
    }

    /// <summary>
    /// Wechselt eine gespeicherte Zeile die Ressource, gilt sie als neue Zeile: Sie erscheint im
    /// Ergebnis, damit der Befehl ihr die Zuteilung nachführt (RF-38), und erbt weder Pause noch
    /// Zuteilung der alten Ressource.
    /// </summary>
    [Fact]
    public void Wechselt_eine_Zeile_die_Ressource_gilt_sie_als_neu()
    {
        var report = FeedbackTestData.Report();
        var old = FeedbackTestData.Imported(
            report,
            FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m) with { AssignmentId = OrderTaskAssignmentId.New() },
            breakHours: 1m);

        var created = report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Beat, hours: 8m, id: old.Id)], FeedbackOrigins.Screen);

        var row = created.Should().ContainSingle().Subject;
        row.Id.Should().NotBe(old.Id);
        row.ResourceId.Should().Be(FeedbackTestData.Beat);
        row.AssignmentId.Should().BeNull();
        row.BreakHours.Should().Be(0m);
        report.Resources.Should().ContainSingle().Which.Should().BeSameAs(row);
    }

    [Fact]
    public void Eine_fremde_oder_doppelt_genannte_Id_wird_abgelehnt()
    {
        var report = FeedbackTestData.Report();
        var saved = report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m)], FeedbackOrigins.Screen).Single();

        Rejects(report, [FeedbackTestData.Row(Employee, FeedbackTestData.Beat, hours: 1m, id: OrderTaskReportResourceId.New())], TaskReportRules.RowNotFoundRule);
        Rejects(
            report,
            [
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m, id: saved.Id),
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m, date: FeedbackTestData.Day.AddDays(1), id: saved.Id),
            ],
            TaskReportRules.RowTwiceRule);
        FluentActions.Invoking(() => report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m, id: saved.Id)], 9))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TaskReportRules.OriginInvalidRule);
    }

    /// <summary>
    /// F-Rm-06 (kein Fehlerpfad im Original): Hier gilt alles oder nichts. Scheitert eine Zeile, bleibt
    /// die Rückmeldung unberührt, auch wenn frühere Zeilen der Liste gültig waren.
    /// </summary>
    [Fact]
    public void Scheitert_eine_Zeile_bleibt_die_Rueckmeldung_unberuehrt()
    {
        var report = FeedbackTestData.Report(isAutomatic: true);
        var saved = report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m)], FeedbackOrigins.Screen).Single();
        var revision = report.Revision;

        Rejects(
            report,
            [
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 3m, id: saved.Id),
                FeedbackTestData.Row(Vehicle, FeedbackTestData.Truck, kilometres: 10m),
                FeedbackTestData.Row(Employee, Guid.Empty, hours: 5m),
            ],
            TaskReportRules.ResourceRequiredRule);

        report.Resources.Should().ContainSingle().Which.HoursWorked.Should().Be(8m);
        report.Revision.Should().Be(revision);
    }

    // ---- RF-45 (F-Rm-05) -------------------------------------------------------------------------

    /// <summary>
    /// Berichtigt F-Rm-05: Das Original schreibt eine verrechnete Rückmeldung beim Speichern mit
    /// Status 30 neu. Hier ist sie ab Status 35 als Ganzes gesperrt.
    /// </summary>
    [Fact]
    public void Eine_verrechnete_Rueckmeldung_ist_als_Ganzes_gesperrt()
    {
        var report = FeedbackTestData.Report();
        report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m)], FeedbackOrigins.Screen);
        report.RaiseStatus(OrderStatusRules.InvoiceCaptured);

        report.IsLocked.Should().BeTrue();
        Rejects(report, [], TaskReportRules.ReportLockedRule);
        report.Invoking(r => r.SetDescription("neu")).Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TaskReportRules.ReportLockedRule);
        report.Invoking(r => r.SetDescription(r.Description)).Should().NotThrow("eine unveränderte Beschreibung ist keine Änderung");

        report.Status.Should().Be(35);
        report.Resources.Should().ContainSingle().Which.HoursWorked.Should().Be(8m);
    }

    /// <summary>
    /// Berichtigt F-Rm-05: Im Original leert ein erneutes Speichern das Übertragungsdatum an den
    /// Lohn, während das Kennzeichen «übertragen» bleibt, und der Rechnungsbezug geht verloren. Hier
    /// sind solche Zeilen weder änderbar noch löschbar; unverändert dürfen sie mitkommen.
    /// </summary>
    [Fact]
    public void Verrechnete_und_an_den_Lohn_uebertragene_Zeilen_bleiben_wie_sie_sind()
    {
        var report = FeedbackTestData.Report();
        var transferredAt = new DateTime(2024, 5, 31, 17, 15, 0, DateTimeKind.Local);
        var invoiced = FeedbackTestData.Imported(report, FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m), invoiceId: Invoice);
        var paid = FeedbackTestData.Imported(
            report,
            FeedbackTestData.Row(Employee, FeedbackTestData.Beat, hours: 6m),
            breakHours: 0.5m,
            isPayrollTransferred: true,
            payrollTransferredAt: transferredAt);
        var open = FeedbackTestData.Imported(report, FeedbackTestData.Row(Vehicle, FeedbackTestData.Truck, kilometres: 20m));

        invoiced.IsLocked.Should().BeTrue();
        paid.IsLocked.Should().BeTrue();
        open.IsLocked.Should().BeFalse();

        // Ändern einer gesperrten Zeile, Weglassen (= Löschen) und Leeren (0 Stunden) werden abgelehnt.
        Rejects(report, [invoiced.ToData() with { HoursWorked = 9m }, paid.ToData(), open.ToData()], TaskReportRules.RowLockedRule);
        Rejects(report, [invoiced.ToData(), open.ToData()], TaskReportRules.RowLockedRule);
        Rejects(report, [invoiced.ToData(), paid.ToData() with { HoursWorked = 0m }, open.ToData()], TaskReportRules.RowLockedRule);
        Rejects(report, [invoiced.ToData() with { ResourceId = FeedbackTestData.Twelve }, paid.ToData(), open.ToData()], TaskReportRules.RowLockedRule);

        // Unverändert mitgeschickt: Die offene Zeile lässt sich ändern, die gesperrten bleiben.
        report.ApplyResources([invoiced.ToData(), paid.ToData(), open.ToData() with { Kilometres = 25m }], FeedbackOrigins.Screen)
            .Should().BeEmpty();

        open.Kilometres.Should().Be(25m);
        invoiced.InvoiceId.Should().Be(Invoice);
        invoiced.HoursWorked.Should().Be(8m);
        paid.IsPayrollTransferred.Should().BeTrue();
        paid.PayrollTransferredAt.Should().Be(new DateTime(2024, 5, 31, 17, 15, 0), "das Übertragungsdatum bleibt");
        paid.PayrollTransferredAt!.Value.Kind.Should().Be(DateTimeKind.Unspecified, "Ortszeit des Altsystems ohne Zeitzone");
        paid.BreakHours.Should().Be(0.5m);
        report.Resources.Should().HaveCount(3);
    }

    [Fact]
    public void Eine_gesperrte_Zeile_ohne_Stunden_bleibt_wenn_sie_unveraendert_mitkommt()
    {
        var report = FeedbackTestData.Report();
        var invoiced = FeedbackTestData.Imported(report, FeedbackTestData.Row(Employee, FeedbackTestData.Anna), invoiceId: Invoice);

        report.ApplyResources([invoiced.ToData()], FeedbackOrigins.Screen);

        report.Resources.Should().ContainSingle().Which.Should().BeSameAs(invoiced);

        invoiced.SetInvoice(null);
        invoiced.IsLocked.Should().BeFalse("ohne Rechnung ist die Zeile wieder frei (Rechnung gelöscht)");
        report.ApplyResources([invoiced.ToData()], FeedbackOrigins.Screen);
        report.Resources.Should().BeEmpty("eine freie Zeile ohne Stunden und Kilometer fällt weg (RF-33)");
    }

    // ---- RF-38 (F-Rm-02) -------------------------------------------------------------------------

    /// <summary>
    /// Berichtigt F-Rm-02: Im Original erhält nach dem Anlegen einer fehlenden Zuteilung jede
    /// Ist-Zeile dieser Ressource, in allen Aufträgen, den Schlüssel der neuen Zuteilung. Hier trägt
    /// nur die eine Zeile den Verweis.
    /// </summary>
    [Fact]
    public void Die_nachgefuehrte_Zuteilung_steht_nur_an_der_einen_Zeile()
    {
        var report = FeedbackTestData.Report();
        var other = FeedbackTestData.Report();
        var created = report.ApplyResources(
            [
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m),
                FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 4m, date: FeedbackTestData.Day.AddDays(1)),
            ],
            FeedbackOrigins.Screen);
        var elsewhere = other.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m)], FeedbackOrigins.Screen).Single();
        var assignment = OrderTaskAssignmentId.New();

        created[0].LinkAssignment(assignment);

        created[0].AssignmentId.Should().Be(assignment);
        created[1].AssignmentId.Should().BeNull("dieselbe Ressource, andere Zeile");
        elsewhere.AssignmentId.Should().BeNull("dieselbe Ressource, anderer Auftrag");
        created[0].Invoking(row => row.LinkAssignment(OrderTaskAssignmentId.Empty)).Should().Throw<ArgumentException>();
    }

    // ---- Status, Rechnung ------------------------------------------------------------------------

    [Fact]
    public void Der_Status_steigt_und_sinkt_nie_ausser_beim_Loeschen_der_Rechnung()
    {
        var report = FeedbackTestData.Report();

        report.RaiseStatus(OrderStatusRules.InvoiceClosed);
        report.RaiseStatus(OrderStatusRules.Reported);
        report.Status.Should().Be(40);

        report.Invoking(r => r.RaiseStatus(25)).Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TaskReportRules.StatusInvalidRule);
        report.Invoking(r => r.RaiseStatus(99)).Should().Throw<BusinessRuleViolationException>();

        report.ResetToReported();
        report.Status.Should().Be(30);
        report.IsLocked.Should().BeFalse();

        report.ResetToReported();
        report.Status.Should().Be(30, "ohne Rechnung ohne Wirkung");
    }

    [Fact]
    public void Die_Rechnung_setzt_ihr_Leistungsdatum_und_den_Bezug_der_Zeilen()
    {
        var report = FeedbackTestData.Report();
        var row = report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m)], FeedbackOrigins.Screen).Single();

        report.SetServiceDate(new DateOnly(2026, 12, 15));
        row.SetInvoice(Invoice);

        report.DateFrom.Should().Be(new DateOnly(2026, 12, 15));
        row.InvoiceId.Should().Be(Invoice);
        row.IsLocked.Should().BeTrue();
        report.Invoking(r => r.SetServiceDate(default)).Should().Throw<BusinessRuleViolationException>();

        row.SetInvoice(Guid.Empty);
        row.InvoiceId.Should().BeNull("eine leere Id ist kein Verweis");
    }

    // ---- Übernahme -------------------------------------------------------------------------------

    [Fact]
    public void Uebernommene_Zeile_traegt_alle_Felder_und_Datum_bis_nie_vor_Datum_von()
    {
        var report = FeedbackTestData.Report();
        var assignment = OrderTaskAssignmentId.New();

        var row = OrderTaskReportResource.CreateImported(
            OrderTaskReportResourceId.New(),
            report.Id,
            report.TaskId,
            FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 7.25m, kilometres: 3m) with
            {
                AssignmentId = assignment,
                DateTo = FeedbackTestData.Day.AddDays(-1),
            },
            breakHours: 0.5m,
            invoiceId: Invoice,
            isPayrollTransferred: true,
            payrollTransferredAt: new DateTime(2023, 1, 31, 0, 0, 0, DateTimeKind.Utc),
            legacyId: 987_654);

        row.ReportId.Should().Be(report.Id);
        row.TaskId.Should().Be(report.TaskId);
        row.AssignmentId.Should().Be(assignment);
        row.DateTo.Should().Be(FeedbackTestData.Day);
        row.HoursWorked.Should().Be(7.25m);
        row.Kilometres.Should().Be(3m, "Altdaten: Kilometer auch bei einem Mitarbeiter");
        row.BreakHours.Should().Be(0.5m);
        row.InvoiceId.Should().Be(Invoice);
        row.IsPayrollTransferred.Should().BeTrue();
        row.PayrollTransferredAt!.Value.Kind.Should().Be(DateTimeKind.Unspecified);
        row.Origin.Should().Be(FeedbackOrigins.Import);
        row.LegacyId.Should().Be(987_654);
        row.CountsAsReported.Should().BeTrue();
    }

    [Fact]
    public void Anhaengen_prueft_Zugehoerigkeit_und_Doppel_und_zaehlt_nicht_als_Speicherung()
    {
        var report = FeedbackTestData.Report(isAutomatic: true);
        var other = FeedbackTestData.Report();
        var row = FeedbackTestData.Imported(report, FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m));

        report.Revision.Should().Be(0);
        report.IsAutomatic.Should().BeTrue();
        report.HasReportedRows.Should().BeTrue();

        report.AttachImported(row);
        report.Resources.Should().ContainSingle("dieselbe Zeile zweimal anhängen ist ohne Wirkung");

        other.Invoking(o => o.AttachImported(row)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => FeedbackTestData.Imported(report, FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 1m)))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(TaskReportRules.DuplicateResourceRule);
    }

    [Fact]
    public void Eine_geloeschte_Zeile_zaehlt_nicht_mehr()
    {
        var report = FeedbackTestData.Report();
        var row = report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 8m)], FeedbackOrigins.Screen).Single();

        row.MarkDeleted(Now, "test");

        report.HasReportedRows.Should().BeFalse();
        report.ApplyResources([FeedbackTestData.Row(Employee, FeedbackTestData.Anna, hours: 2m)], FeedbackOrigins.Screen)
            .Should().ContainSingle("die gelöschte Zeile wird weder getroffen noch als Doppel gewertet");
    }

    private static void Rejects(OrderTaskReport report, IReadOnlyList<TaskReportResourceData> rows, string rule) =>
        report.Invoking(r => r.ApplyResources(rows, FeedbackOrigins.Screen))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(rule);
}
