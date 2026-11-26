using FluentAssertions;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Invoicing;
using Helios.Modules.Order.Tests.Feedback.Domain;
using Helios.Modules.Order.Tests.Persistence;
using Helios.Shared.Application.Errors;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Tests.Invoicing;

/// <summary>
/// Berichtigungen der Angebote an die Rechnung aus der Prüfung ihres Ablaufs (Paket A-ablauf): Ist-Zeilen
/// je Etappe und Funktion (betraege B1), Freigabe nur aus Status 35 (ablauf B4), Nachmeldung überspringt
/// gelöschte Positionen (B6), Schonfrist der Bezüge auf Entwürfe (B7), Stand der Positionen einer
/// Rechnung (B2) und Dossier der Etappen und Positionen.
/// </summary>
public sealed class AblaufBefundeTests
{
    private const int Employee = OrderResourceKinds.Employee;
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly InvoicingWorld _world = new();

    // ---- betraege B1: Ist-Zeilen je Etappe und Funktion ---------------------------------------

    [Fact]
    public async Task Betraege_B1_Verrechnet_werden_nur_die_Ist_Zeilen_der_genannten_Funktion()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var report = _world.AddReport(
            task,
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Driver, 8m));
        var packer = report.Resources.Single(row => row.FunctionId == InvoicingWorld.Packer);
        var driver = report.Resources.Single(row => row.FunctionId == InvoicingWorld.Driver);

        var marked = await _world.MarkHoursHandler().Handle(
            new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.Invoice, 35) { Functions = [new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Packer)] },
            None);

        marked.IsSuccess.Should().BeTrue();
        packer.InvoiceId.Should().Be(InvoicingWorld.Invoice);
        driver.InvoiceId.Should().BeNull("die Funktion steht nicht auf der Rechnung (usp_INVO_SaveInvoice.sql:869-879)");
        report.Status.Should().Be(35);

        var forOther = await _world.HoursHandler().Handle(new ListReportedHours([task.Id.Value], InvoicingWorld.OtherInvoice), None);
        var forOwn = await _world.HoursHandler().Handle(new ListReportedHours([task.Id.Value], InvoicingWorld.Invoice), None);
        forOther.Value.Select(row => row.FunctionId).Should().Equal(InvoicingWorld.Driver);
        forOwn.Value.Select(row => row.FunctionId).Should().BeEquivalentTo([InvoicingWorld.Packer, InvoicingWorld.Driver]);

        var invoiced = await _world.InvoicedFunctionsHandler().Handle(new ListInvoicedReportedFunctions(InvoicingWorld.Invoice), None);
        invoiced.Value.Should().Equal(new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Packer));
    }

    [Fact]
    public async Task Betraege_B1_Freigabe_einer_Funktion_laesst_die_uebrigen_verrechnet()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var report = _world.AddReport(
            task,
            (Employee, FeedbackTestData.Anna, InvoicingWorld.Packer, 8m),
            (Employee, FeedbackTestData.Beat, InvoicingWorld.Driver, 8m));
        await _world.MarkHoursHandler().Handle(new MarkReportedHoursInvoiced([task.Id.Value], InvoicingWorld.Invoice, 45), None);

        var released = await _world.ResetHoursHandler().Handle(
            new ResetReportedHoursInvoiced(InvoicingWorld.Invoice) { Functions = [new ReportedFunctionRef(task.Id.Value, InvoicingWorld.Packer)] },
            None);

        released.IsSuccess.Should().BeTrue();
        report.Resources.Single(row => row.FunctionId == InvoicingWorld.Packer).InvoiceId.Should().BeNull();
        report.Resources.Single(row => row.FunctionId == InvoicingWorld.Driver).InvoiceId.Should().Be(InvoicingWorld.Invoice);
        report.Status.Should().Be(45, "eine Ist-Zeile ist noch verrechnet");
    }

    [Fact]
    public void Betraege_B1_Funktionen_muessen_zu_den_Etappen_gehoeren_und_sind_begrenzt()
    {
        var task = Guid.NewGuid();
        var many = Enumerable.Range(0, 201).Select(_ => new ReportedFunctionRef(task, Guid.NewGuid())).ToList();

        new MarkReportedHoursInvoicedValidator()
            .Validate(new MarkReportedHoursInvoiced([task], InvoicingWorld.Invoice, 35) { Functions = [new ReportedFunctionRef(Guid.NewGuid(), InvoicingWorld.Packer)] })
            .IsValid.Should().BeFalse();
        new MarkReportedHoursInvoicedValidator().Validate(new MarkReportedHoursInvoiced([task], InvoicingWorld.Invoice, 35) { Functions = many }).IsValid.Should().BeFalse();
        new ResetReportedHoursInvoicedValidator().Validate(new ResetReportedHoursInvoiced(InvoicingWorld.Invoice) { Functions = many }).IsValid.Should().BeFalse();
        new ListInvoicedReportedFunctionsValidator().Validate(new ListInvoicedReportedFunctions(Guid.Empty)).IsValid.Should().BeFalse();
    }

    // ---- ablauf B4: Freigabe nur aus Status 35 -----------------------------------------------

    [Fact]
    public async Task Ablauf_B4_Speichern_gibt_eine_inzwischen_abgeschlossene_Position_nicht_frei()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var final = _world.AddPosition(order, task, status: 45, invoiceId: InvoicingWorld.Invoice);
        var draft = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        order.RaiseStatus(45);

        var result = await _world.SyncHandler().Handle(new SyncInvoicePositions(InvoicingWorld.Invoice, [], [final.Id.Value, draft.Id.Value], 35), None);

        result.IsSuccess.Should().BeTrue();
        final.InvoiceId.Should().Be(InvoicingWorld.Invoice, "ein veralteter Speicherbefehl darf die definitive Rechnung nicht aushöhlen");
        final.Status.Should().Be(45);
        draft.InvoiceId.Should().BeNull();
        draft.Status.Should().Be(30);
        order.Status.Should().Be(45);
    }

    [Fact]
    public async Task Ablauf_B4_Die_Storno_Freigabe_gibt_auch_abgeschlossene_Positionen_frei()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var final = _world.AddPosition(order, task, status: 45, invoiceId: InvoicingWorld.Invoice);
        order.RaiseStatus(45);

        var result = await _world.SyncHandler().Handle(new SyncInvoicePositions(InvoicingWorld.Invoice, [], [final.Id.Value], 35) { ReleaseInvoiced = true }, None);

        result.IsSuccess.Should().BeTrue();
        final.InvoiceId.Should().BeNull();
        final.Status.Should().Be(30);
        order.Status.Should().Be(30, "R-73: ohne Position der Rechnung fällt der Kopf zurück");
    }

    [Fact]
    public async Task Ablauf_B4_Loeschen_gibt_nur_Positionen_im_Status_35_frei()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var draft = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        var final = _world.AddPosition(order, task, status: 45, invoiceId: InvoicingWorld.Invoice);
        var closed = _world.AddPosition(order, task, status: OrderStatusRules.MarkedInvoiced, invoiceId: InvoicingWorld.Invoice);
        order.RaiseStatus(45);

        var result = await _world.ReleaseHandler().Handle(new ReleaseInvoicePositions(InvoicingWorld.Invoice), None);

        result.IsSuccess.Should().BeTrue();
        draft.InvoiceId.Should().BeNull();
        draft.Status.Should().Be(30);
        final.InvoiceId.Should().Be(InvoicingWorld.Invoice, "läuft das Abschliessen gleichzeitig, bleibt die Position verrechnet");
        final.Status.Should().Be(45);
        closed.InvoiceId.Should().BeNull("«Aufträge schliessen» verliert wie bisher nur den Bezug");
        closed.Status.Should().Be(OrderStatusRules.MarkedInvoiced);
        order.Status.Should().Be(45, "R-73: die verrechnete Position zählt weiter für den Kopf");
    }

    // ---- ablauf B6: Nachmeldung überspringt gelöschte Positionen ------------------------------

    [Fact]
    public async Task Ablauf_B6_Nachmeldung_ueberspringt_eine_geloeschte_Position_und_meldet_die_uebrigen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var kept = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        var deleted = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        deleted.MarkDeleted(DateTimeOffset.UtcNow, "test");

        var result = await _world.MarkInvoicedHandler().Handle(
            new MarkInvoiced([kept.Id.Value, deleted.Id.Value, Guid.NewGuid()], InvoicingWorld.Invoice, 45) { SkipMissing = true },
            None);

        result.IsSuccess.Should().BeTrue();
        kept.Status.Should().Be(45);
        order.Status.Should().Be(45);
    }

    // ---- ablauf B7: Schonfrist der Bezüge auf Entwürfe ----------------------------------------

    [Fact]
    public async Task Ablauf_B7_Bezuege_frisch_geaenderter_Positionen_zaehlen_erst_nach_der_Schonfrist()
    {
        var now = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice).SetModified(now.AddMinutes(-1), "test");
        _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.OtherInvoice).SetModified(now.AddHours(-1), "test");

        var all = await _world.DraftsHandler().Handle(new ListDraftInvoiceReferences(), None);
        var old = await _world.DraftsHandler().Handle(new ListDraftInvoiceReferences { ModifiedBefore = now.AddMinutes(-10) }, None);

        all.Value.Should().BeEquivalentTo([InvoicingWorld.Invoice, InvoicingWorld.OtherInvoice]);
        old.Value.Should().Equal(InvoicingWorld.OtherInvoice);
    }

    [Fact]
    public void Ablauf_B7_Die_Schonfrist_filtert_in_der_Datenbank()
    {
        using var context = OrderModelTests.CreateContext(Guid.NewGuid());

        var sql = new OrderInvoicingStore(context).DraftInvoiceIds(DateTimeOffset.UtcNow).ToQueryString();

        sql.Should().Contain("modified_at");
        sql.Should().Contain("status = 35");
    }

    // ---- ablauf B2: Stand der Positionen einer Rechnung ---------------------------------------

    [Fact]
    public async Task Ablauf_B2_Positionen_einer_Rechnung_mit_ihrem_Status()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var draft = _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        var closed = _world.AddPosition(order, task, status: OrderStatusRules.MarkedInvoiced, invoiceId: InvoicingWorld.Invoice);
        _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.OtherInvoice);

        var links = await _world.InvoicePositionsHandler().Handle(new ListInvoicePositions(InvoicingWorld.Invoice), None);

        links.Value.Should().BeEquivalentTo(
        [
            new InvoicePositionLinkDto(draft.Id.Value, task.Id.Value, 35),
            new InvoicePositionLinkDto(closed.Id.Value, task.Id.Value, OrderStatusRules.MarkedInvoiced),
        ]);
    }

    // ---- Dossier der Etappen und Positionen ---------------------------------------------------

    [Fact]
    public async Task Etappen_und_Positionen_eines_anderen_Dossiers_sind_fremd()
    {
        var own = _world.AddOrder();
        var foreign = _world.AddOrder(Guid.NewGuid());
        var ownTask = _world.AddTask(own);
        var foreignTask = _world.AddTask(foreign);
        var ownPosition = _world.AddPosition(own, ownTask);
        var foreignPosition = _world.AddPosition(foreign, foreignTask);
        var unknown = Guid.NewGuid();

        var scope = await _world.ScopeHandler().Handle(
            new CheckInvoicingScope(InvoicingWorld.Dossier, [ownTask.Id.Value, foreignTask.Id.Value], [ownPosition.Id.Value, foreignPosition.Id.Value, unknown]),
            None);

        scope.Value.ForeignTaskIds.Should().Equal(foreignTask.Id.Value);
        scope.Value.ForeignPositionIds.Should().Equal(foreignPosition.Id.Value, unknown);
    }

    [Fact]
    public void Dossier_der_Etappen_und_Positionen_ueber_ihre_Schluessel()
    {
        using var context = OrderModelTests.CreateContext(Guid.NewGuid());
        var store = new OrderInvoicingStore(context);

        var tasks = store.TaskDossiers([Guid.NewGuid()]).ToQueryString();
        var positions = store.PositionDossiers([Guid.NewGuid()]).ToQueryString();

        var links = store.PositionLinks(Guid.NewGuid()).ToQueryString();
        var functions = store.InvoicedFunctions(Guid.NewGuid()).ToQueryString();

        links.Should().Contain("invoice_id = @", "über den Index der Rechnung");
        functions.Should().Contain("invoice_id = @");
        functions.Should().Contain("DISTINCT");
        tasks.Should().Contain("dossier_id");
        tasks.Should().MatchRegex(@"\.id = ANY \(@|\.id IN \(");
        positions.Should().Contain("dossier_id");
        positions.Should().MatchRegex(@"\.id = ANY \(@|\.id IN \(");
    }

    [Fact]
    public async Task Neue_Angebote_verlangen_eine_Anmeldung()
    {
        var anonymous = new AnonymousInvoicingUser();

        (await new ListInvoicedReportedFunctionsHandler(_world.Store, anonymous).Handle(new ListInvoicedReportedFunctions(InvoicingWorld.Invoice), None))
            .HasError<UnauthorizedError>().Should().BeTrue();
        (await new ListInvoicePositionsHandler(_world.Store, anonymous).Handle(new ListInvoicePositions(InvoicingWorld.Invoice), None))
            .HasError<UnauthorizedError>().Should().BeTrue();
        (await new CheckInvoicingScopeHandler(_world.Store, anonymous).Handle(new CheckInvoicingScope(InvoicingWorld.Dossier, [], []), None))
            .HasError<UnauthorizedError>().Should().BeTrue();
    }
}
