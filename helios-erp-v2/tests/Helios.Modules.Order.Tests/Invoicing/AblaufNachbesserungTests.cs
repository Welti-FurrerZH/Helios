using FluentAssertions;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Invoicing;
using Helios.Modules.Order.Tests.Feedback.Domain;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Tests.Invoicing;

/// <summary>
/// Angebote an die Rechnung für die Nachbesserung des Pakets A-ablauf: letzte Änderung der Positionen
/// und Schonfrist der verrechneten Funktionen (offen 2), Funktionen an anderen Rechnungen (offen 5).
/// </summary>
public sealed class AblaufNachbesserungTests
{
    private const int Employee = OrderResourceKinds.Employee;
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");
    private static readonly DateTimeOffset Cutoff = new(2026, 11, 26, 8, 50, 0, TimeSpan.Zero);

    private readonly InvoicingWorld _world = new();

    [Fact]
    public async Task Offen5_Funktionen_an_anderen_Rechnungen_ohne_freie_und_ohne_die_eigene()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddReport(
            task,
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Driver, 8m),
            (Employee, FeedbackTestData.Twelve, null, 4m));
        await _world.MarkHoursHandler().Handle(
            new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.OtherInvoice, 35) { Functions = [new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Packer)] },
            CancellationToken.None);
        await _world.MarkHoursHandler().Handle(
            new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.Invoice, 35) { Functions = [new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Driver)] },
            CancellationToken.None);

        var forInvoice = await new ListTakenReportedFunctionsHandler(_world.Store, _world.User).Handle(
            new ListTakenReportedFunctions([task.Id.Value], InvoicingWorld.Invoice), CancellationToken.None);
        var forOther = await new ListTakenReportedFunctionsHandler(_world.Store, _world.User).Handle(
            new ListTakenReportedFunctions([task.Id.Value], InvoicingWorld.OtherInvoice), CancellationToken.None);

        forInvoice.Value.Should().Equal(new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Packer));
        forOther.Value.Should().Equal(new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Driver));
    }

    [Fact]
    public async Task Offen5_Ohne_Anmeldung_und_ohne_Etappen_abgelehnt()
    {
        var anonymous = await new ListTakenReportedFunctionsHandler(_world.Store, new AnonymousInvoicingUser()).Handle(
            new ListTakenReportedFunctions([Guid.NewGuid()], null), CancellationToken.None);
        var validation = await new ListTakenReportedFunctionsValidator().ValidateAsync(new ListTakenReportedFunctions([], null));

        anonymous.IsFailed.Should().BeTrue();
        validation.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Offen2_Funktionen_mit_eben_geaenderter_Ist_Zeile_fehlen_mit_Schonfrist()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var report = _world.AddReport(
            task,
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Driver, 8m));
        await _world.MarkHoursHandler().Handle(new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.Invoice, 35), CancellationToken.None);
        var driver = report.Resources.Single(row => row.FunctionId == InvoicingWorld.Driver);
        _world.Store.RowModifiedAt[driver.Id.Value] = Cutoff.AddMinutes(5);

        var all = await _world.InvoicedFunctionsHandler().Handle(new ListInvoicedReportedFunctions(InvoicingWorld.Invoice), CancellationToken.None);
        var settled = await _world.InvoicedFunctionsHandler().Handle(
            new ListInvoicedReportedFunctions(InvoicingWorld.Invoice) { ModifiedBefore = Cutoff }, CancellationToken.None);

        all.Value.Should().HaveCount(2);
        settled.Value.Should().Equal(new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Packer));
    }

    [Fact]
    public void Offen2_Positionen_der_Rechnung_tragen_die_letzte_Aenderung()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderInvoicingStore(context).PositionLinks(InvoicingWorld.Invoice).ToQueryString();

        sql.Should().Contain("modified_at");
        sql.Should().Contain("invoice_id = @");
    }

    [Fact]
    public void Offen2_Schonfrist_der_verrechneten_Funktionen_filtert_in_der_Datenbank_ueber_die_Rechnung()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderInvoicingStore(context).InvoicedFunctions(InvoicingWorld.Invoice, Cutoff).ToQueryString();

        sql.Should().Contain("modified_at >= @");
        sql.Should().Contain("NOT EXISTS (", "ein Paar mit einer eben geänderten Ist-Zeile fällt ganz weg");
        sql.Should().Contain("invoice_id = @");
        sql.Should().Contain("DISTINCT");
        sql.Should().Contain("tenant_id = @");
    }

    [Fact]
    public void Offen5_Funktionen_an_anderen_Rechnungen_filtern_ueber_die_Etappe()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderInvoicingStore(context).TakenFunctions([Guid.NewGuid()], InvoicingWorld.Invoice).ToQueryString();

        sql.Should().Contain("task_id");
        sql.Should().Contain("invoice_id IS NOT NULL");
        sql.Should().Contain("invoice_id <> @");
        sql.Should().Contain("DISTINCT");
        sql.Should().Contain("tenant_id = @");
    }
}
