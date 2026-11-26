using FluentAssertions;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Invoicing;
using Helios.Modules.Order.Tests.Feedback.Domain;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Tests.Invoicing;

/// <summary>
/// uebernahme/B1, Teil 2: Eine Rückmeldung, die im Altsystem verrechnet wurde (Status ab 35), deren
/// Ist-Zeilen aber keinen Rechnungsbezug tragen (Rechnung vor dem Stichjahr, ohne <c>intInvoiceID</c>),
/// bietet ihre Stunden nicht nochmals an und erhält beim Verrechnen keinen Bezug; wie
/// <c>POT.intStatus &lt; 35</c> im Original. Eine Teilrechnung des Nachbaus (Status 35 mit Ist-Zeilen an
/// der Rechnung) lässt die übrigen Ist-Zeilen offen. Ohne Datenbank; alle Werte sind frei erfunden.
/// </summary>
public sealed class UebernahmeVerrechnetOhneBezugTests
{
    private const int Employee = OrderResourceKinds.Employee;

    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");

    private readonly InvoicingWorld _world = new();

    [Fact]
    public void B1_Ohne_Bezug_verrechnet_ist_nur_eine_Rueckmeldung_ab_35_ohne_Ist_Zeile_an_einer_Rechnung()
    {
        var order = _world.AddOrder();
        var legacy = _world.AddReport(_world.AddTask(order, 1), (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m));
        legacy.RaiseStatus(OrderStatusRules.InvoiceTransferred);
        var open = _world.AddReport(_world.AddTask(order, 2), (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m));
        var partial = _world.AddReport(
            _world.AddTask(order, 3),
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Driver, 6m));
        partial.Resources.Single(row => row.FunctionId == InvoicingWorld.Packer).SetInvoice(InvoicingWorld.OtherInvoice);
        partial.RaiseStatus(OrderStatusRules.InvoiceCaptured);

        ReportedHoursRules.IsSettledWithoutInvoice(legacy).Should().BeTrue("im Altsystem verrechnet, ohne Bezug");
        ReportedHoursRules.IsSettledWithoutInvoice(open).Should().BeFalse("Status 30");
        ReportedHoursRules.IsSettledWithoutInvoice(partial).Should().BeFalse("eine Ist-Zeile hängt an einer Rechnung: Teilrechnung, die übrigen bleiben offen");
    }

    [Fact]
    public async Task B1_Verrechnen_uebergeht_eine_im_Altsystem_verrechnete_Rueckmeldung()
    {
        var order = _world.AddOrder();
        var oldTask = _world.AddTask(order, 1);
        var newTask = _world.AddTask(order, 2);
        var legacy = _world.AddReport(oldTask, (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m), (Employee, FeedbackTestData.Beat, InvoicingWorld.Packer, 8m));
        legacy.RaiseStatus(OrderStatusRules.InvoiceTransferred);
        var fresh = _world.AddReport(newTask, (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 4m));

        var result = await _world.MarkHoursHandler().Handle(
            new MarkReportedHoursInvoiced([oldTask.Id.Value, newTask.Id.Value], InvoicingWorld.Invoice, OrderStatusRules.InvoiceCaptured)
            {
                Functions = [new ReportedFunctionRef(oldTask.Id.Value, InvoicingWorld.Packer), new ReportedFunctionRef(newTask.Id.Value, InvoicingWorld.Packer)],
            },
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        legacy.Resources.Should().OnlyContain(row => row.InvoiceId == null, "die 16 Stunden sind im Altsystem schon verrechnet");
        legacy.Status.Should().Be(OrderStatusRules.InvoiceTransferred);
        fresh.Resources.Should().OnlyContain(row => row.InvoiceId == InvoicingWorld.Invoice);
        fresh.Status.Should().Be(OrderStatusRules.InvoiceCaptured);
    }

    [Fact]
    public async Task B1_Eine_Teilrechnung_des_Nachbaus_laesst_die_uebrigen_Funktionen_verrechenbar()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var report = _world.AddReport(
            task,
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Driver, 6m));
        await _world.MarkHoursHandler().Handle(
            new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.OtherInvoice, OrderStatusRules.InvoiceTransferred)
            {
                Functions = [new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Packer)],
            },
            CancellationToken.None);

        var second = await _world.MarkHoursHandler().Handle(
            new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.Invoice, OrderStatusRules.InvoiceCaptured)
            {
                Functions = [new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Driver)],
            },
            CancellationToken.None);

        second.IsSuccess.Should().BeTrue();
        report.Status.Should().Be(OrderStatusRules.InvoiceTransferred);
        ReportedHoursRules.IsSettledWithoutInvoice(report).Should().BeFalse();
        report.Resources.Single(row => row.FunctionId == InvoicingWorld.Driver).InvoiceId.Should().Be(InvoicingWorld.Invoice);
        report.Resources.Single(row => row.FunctionId == InvoicingWorld.Packer).InvoiceId.Should().Be(InvoicingWorld.OtherInvoice);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void B1_Die_Stunden_uebergehen_ohne_Bezug_verrechnete_Rueckmeldungen_in_der_Datenbank(bool forInvoice)
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderInvoicingStore(context)
            .ReportedHours([Guid.NewGuid()], forInvoice ? InvoicingWorld.Invoice : null)
            .ToQueryString();

        sql.Should().Contain("order_task_reports", "der Status der Rückmeldung zählt");
        sql.Should().Contain("status >= 35", "feste Grenze wie POT.intStatus < 35 im Original");
        sql.Should().Contain("invoice_id IS NOT NULL");
        sql.Should().Contain("report_id");
        sql.Should().Contain("GROUP BY", "summiert wird weiter in der Datenbank");
    }
}
