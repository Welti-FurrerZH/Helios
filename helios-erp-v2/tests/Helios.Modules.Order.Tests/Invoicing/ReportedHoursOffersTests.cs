using FluentAssertions;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Feedback.Domain;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Invoicing;

/// <summary>
/// Angebote der Rückmeldung an die Rechnung (Auftrag «Welle 7»; Entwurf Rückmeldung 6.6): Stunden je
/// Etappe und Funktion gebündelt lesen, Kennzeichen «verrechnet» an den Ist-Zeilen setzen und
/// zurücknehmen. Der Vorschlag der Rechnung schreibt nichts (berichtigt F-08).
/// </summary>
public sealed class ReportedHoursOffersTests
{
    private const int Employee = OrderResourceKinds.Employee;
    private const int Vehicle = OrderResourceKinds.Vehicle;

    private readonly InvoicingWorld _world = new();

    [Fact]
    public async Task Stunden_je_Etappe_Funktion_und_Art_gebuendelt_ohne_etwas_zu_aendern()
    {
        var order = _world.AddOrder();
        var first = _world.AddTask(order, 1);
        var second = _world.AddTask(order, 2);
        var unreported = _world.AddTask(order, 3);
        var report = _world.AddReport(
            first,
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Twelve, InvoicingWorld.Driver, 7.5m),
            (Vehicle, FeedbackTestData.Truck, null, 6m));
        _world.AddReport(second, (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 4m));

        var result = await _world.HoursHandler().Handle(
            new ListReportedHours([first.Id.Value, second.Id.Value, unreported.Id.Value], null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(4, "Etappen ohne Rückmeldung fehlen (R-12)");
        var packers = result.Value.Single(row => row.TaskId == first.Id.Value && row.FunctionId == InvoicingWorld.Packer);
        packers.ResourceKind.Should().Be(Employee);
        packers.RowCount.Should().Be(2);
        packers.Hours.Should().Be(16m);
        packers.Quantity.Should().Be(2m);
        packers.HoursPerUnit.Should().Be(8m);
        result.Value.Single(row => row.FunctionId == InvoicingWorld.Driver).Hours.Should().Be(7.5m);
        result.Value.Single(row => row.FunctionId is null).ResourceKind.Should().Be(Vehicle);
        result.Value.Single(row => row.TaskId == second.Id.Value).Hours.Should().Be(4m);
        report.Status.Should().Be(30, "Lesen ändert nichts");
        report.Resources.Should().OnlyContain(row => row.InvoiceId == null);
    }

    [Fact]
    public async Task Verrechnete_Ist_Zeilen_zaehlen_nur_fuer_ihre_eigene_Rechnung()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var report = _world.AddReport(
            task,
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Packer, 5m));
        report.Resources.Single(row => row.ResourceId == FeedbackTestData.Anna).SetInvoice(InvoicingWorld.OtherInvoice);

        var open = await _world.HoursHandler().Handle(new ListReportedHours([task.Id.Value], null), CancellationToken.None);
        var forOther = await _world.HoursHandler().Handle(new ListReportedHours([task.Id.Value], InvoicingWorld.OtherInvoice), CancellationToken.None);

        open.Value.Should().ContainSingle().Which.Hours.Should().Be(5m);
        forOther.Value.Should().ContainSingle().Which.Hours.Should().Be(13m, "die Rechnung sieht ihre eigenen und die offenen Zeilen");
    }

    [Fact]
    public async Task Verrechnet_setzen_traegt_den_Bezug_ein_und_sperrt_die_Rueckmeldung()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var report = _world.AddReport(
            task,
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Packer, 5m));
        var partial = report.Resources.Single(row => row.ResourceId == FeedbackTestData.Anna);
        partial.SetInvoice(InvoicingWorld.OtherInvoice);
        var open = report.Resources.Single(row => row.ResourceId == FeedbackTestData.Beat);

        var draft = await _world.MarkHoursHandler().Handle(new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.Invoice, 35), CancellationToken.None);

        draft.IsSuccess.Should().BeTrue();
        open.InvoiceId.Should().Be(InvoicingWorld.Invoice);
        partial.InvoiceId.Should().Be(InvoicingWorld.OtherInvoice, "die Zeile einer anderen Rechnung bleibt (Teilrechnung)");
        report.Status.Should().Be(35);
        report.IsLocked.Should().BeTrue();

        var final = await _world.MarkHoursHandler().Handle(new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.Invoice, 45), CancellationToken.None);
        var again = await _world.MarkHoursHandler().Handle(new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.Invoice, 35), CancellationToken.None);

        final.IsSuccess.Should().BeTrue();
        again.IsSuccess.Should().BeTrue("wiederholbar");
        report.Status.Should().Be(45, "der Status steigt nur");
    }

    [Fact]
    public async Task Verrechnet_zuruecknehmen_loest_nur_die_Zeilen_dieser_Rechnung()
    {
        var order = _world.AddOrder();
        var mixedTask = _world.AddTask(order, 1);
        var ownTask = _world.AddTask(order, 2);
        var mixed = _world.AddReport(
            mixedTask,
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Packer, 5m));
        var own = _world.AddReport(ownTask, (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 3m));
        mixed.Resources.Single(row => row.ResourceId == FeedbackTestData.Anna).SetInvoice(InvoicingWorld.OtherInvoice);
        await _world.MarkHoursHandler().Handle(new MarkReportedHoursInvoiced([mixedTask.Id.Value, ownTask.Id.Value], InvoicingWorld.Invoice, 35), CancellationToken.None);

        var result = await _world.ResetHoursHandler().Handle(new ResetReportedHoursInvoiced(InvoicingWorld.Invoice), CancellationToken.None);
        var again = await _world.ResetHoursHandler().Handle(new ResetReportedHoursInvoiced(InvoicingWorld.Invoice), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        again.IsSuccess.Should().BeTrue("wiederholbar");
        own.Resources.Should().OnlyContain(row => row.InvoiceId == null);
        own.Status.Should().Be(30, "keine Ist-Zeile ist mehr verrechnet");
        mixed.Resources.Single(row => row.ResourceId == FeedbackTestData.Beat).InvoiceId.Should().BeNull();
        mixed.Resources.Single(row => row.ResourceId == FeedbackTestData.Anna).InvoiceId.Should().Be(InvoicingWorld.OtherInvoice);
        mixed.Status.Should().Be(35, "eine Zeile hängt noch an der anderen Rechnung (F-11: das Original setzte alle Rückmeldungen des Auftrags zurück)");
    }

    [Fact]
    public async Task Zuruecknehmen_laesst_sich_auf_Etappen_begrenzen()
    {
        var order = _world.AddOrder();
        var first = _world.AddTask(order, 1);
        var second = _world.AddTask(order, 2);
        var firstReport = _world.AddReport(first, (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m));
        var secondReport = _world.AddReport(second, (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m));
        await _world.MarkHoursHandler().Handle(new MarkReportedHoursInvoiced([first.Id.Value, second.Id.Value], InvoicingWorld.Invoice, 35), CancellationToken.None);

        await _world.ResetHoursHandler().Handle(new ResetReportedHoursInvoiced(InvoicingWorld.Invoice, [first.Id.Value]), CancellationToken.None);

        firstReport.Status.Should().Be(30);
        secondReport.Status.Should().Be(35);
        secondReport.Resources.Should().OnlyContain(row => row.InvoiceId == InvoicingWorld.Invoice);
    }

    [Fact]
    public async Task Anmeldung_und_Grenzen()
    {
        var anonymous = new AnonymousInvoicingUser();
        var id = Guid.NewGuid();
        var many = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();

        var list = await new ListReportedHoursHandler(_world.Store, anonymous).Handle(new ListReportedHours([id], null), CancellationToken.None);
        var mark = await new MarkReportedHoursInvoicedHandler(_world.Store, anonymous).Handle(new MarkReportedHoursInvoiced([id], InvoicingWorld.Invoice, 35), CancellationToken.None);
        var reset = await new ResetReportedHoursInvoicedHandler(_world.Store, anonymous).Handle(new ResetReportedHoursInvoiced(InvoicingWorld.Invoice), CancellationToken.None);

        list.HasError<UnauthorizedError>().Should().BeTrue();
        mark.HasError<UnauthorizedError>().Should().BeTrue();
        reset.HasError<UnauthorizedError>().Should().BeTrue();
        new ListReportedHoursValidator().Validate(new ListReportedHours(many, null)).IsValid.Should().BeFalse("höchstens 200 Etappen je Aufruf");
        new ListReportedHoursValidator().Validate(new ListReportedHours([], null)).IsValid.Should().BeFalse();
        new MarkReportedHoursInvoicedValidator().Validate(new MarkReportedHoursInvoiced([id], InvoicingWorld.Invoice, 30)).IsValid.Should().BeFalse();
        new MarkReportedHoursInvoicedValidator().Validate(new MarkReportedHoursInvoiced([id], Guid.Empty, 35)).IsValid.Should().BeFalse();
        new ResetReportedHoursInvoicedValidator().Validate(new ResetReportedHoursInvoiced(InvoicingWorld.Invoice)).IsValid.Should().BeTrue();
        new ResetReportedHoursInvoicedValidator().Validate(new ResetReportedHoursInvoiced(InvoicingWorld.Invoice, many)).IsValid.Should().BeFalse();
    }
}
