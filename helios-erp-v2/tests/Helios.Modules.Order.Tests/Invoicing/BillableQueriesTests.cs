using FluentAssertions;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Invoicing;

/// <summary>
/// Vorschlag der Rechnung aus dem Auftrag (Entwurf Rechnung 6.4): fakturierbare Etappen (R-10) und
/// Positionen (R-11), Kopfangaben und die Bezüge auf Entwürfe.
/// </summary>
public sealed class BillableQueriesTests
{
    private readonly InvoicingWorld _world = new();

    [Fact]
    public async Task Etappen_erscheinen_mit_einer_fakturierbaren_Position_oder_einer_Position_dieser_Rechnung()
    {
        var order = _world.AddOrder();
        var open = _world.AddTask(order, 1);
        var invoicedElsewhere = _world.AddTask(order, 2);
        var onThisInvoice = _world.AddTask(order, 3);
        var closed = _world.AddTask(order, 4);
        _world.AddPosition(order, open, groupType: 2);
        _world.AddPosition(order, open, groupType: 1, status: 21);
        _world.AddPosition(order, invoicedElsewhere, status: 35, invoiceId: InvoicingWorld.OtherInvoice);
        _world.AddPosition(order, onThisInvoice, status: 35, invoiceId: InvoicingWorld.Invoice);
        _world.AddPosition(order, closed, status: 99, invoiceId: InvoicingWorld.Invoice);

        var result = await _world.TasksHandler().Handle(
            new ListBillableTasks(InvoicingWorld.Dossier, null, InvoicingWorld.Invoice, BillingThresholds.Original),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(task => task.TaskId).Should().Equal(open.Id.Value, onThisInvoice.Id.Value);
        result.Value[0].Kinds.Should().Equal(PriceLineKind.Service, PriceLineKind.Sales);
        result.Value[0].IsOnThisInvoice.Should().BeFalse();
        result.Value[0].OrderNumber.Should().Be(order.Number);
        result.Value[0].DateFrom.Should().Be(open.DateFrom);
        result.Value[1].IsOnThisInvoice.Should().BeTrue("R-10: die Etappe hat bereits Positionen auf dieser Rechnung");
    }

    [Fact]
    public async Task Verkauf_im_Status_15_ist_erst_mit_der_tieferen_Untergrenze_fakturierbar()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddPosition(order, task, groupType: 1, status: 15);

        var original = await _world.TasksHandler().Handle(new ListBillableTasks(InvoicingWorld.Dossier, null, null, BillingThresholds.Original), CancellationToken.None);
        var withoutWarehouse = await _world.TasksHandler().Handle(new ListBillableTasks(InvoicingWorld.Dossier, null, null, InvoicingWorld.FromCaptured), CancellationToken.None);

        original.Value.Should().BeEmpty();
        withoutWarehouse.Value.Should().ContainSingle().Which.Kinds.Should().Equal(PriceLineKind.Sales);
    }

    [Fact]
    public async Task Liste_und_Positionen_folgen_derselben_Regel_F_15()
    {
        var order = _world.AddOrder();
        var withSales = _world.AddTask(order, 1);
        var onlyEarlySales = _world.AddTask(order, 2);
        var service = _world.AddPosition(order, withSales, groupType: 2, status: 15);
        var sales = _world.AddPosition(order, withSales, groupType: 1, status: 21);
        _world.AddPosition(order, withSales, groupType: 3, status: 20);
        var warehouseRent = _world.AddPosition(order, withSales, groupType: 3, status: 15, isWarehouseRent: true);
        _world.AddPosition(order, onlyEarlySales, groupType: 1, status: 20);

        var tasks = await _world.TasksHandler().Handle(new ListBillableTasks(InvoicingWorld.Dossier, null, null, BillingThresholds.Original), CancellationToken.None);
        var positions = await _world.PositionsHandler().Handle(
            new ListBillablePositions([withSales.Id.Value, onlyEarlySales.Id.Value], null, BillingThresholds.Original),
            CancellationToken.None);

        tasks.Value.Select(task => task.TaskId).Should().Equal(withSales.Id.Value);
        positions.Value.Select(position => position.PositionId).Should().Equal(service.Id.Value, sales.Id.Value, warehouseRent.Id.Value);
        positions.Value.Select(position => position.TaskId).Distinct().Should().Equal(
            tasks.Value.Select(task => task.TaskId),
            "das Original prüfte die Liste und den Vorschlag mit verschiedenen Untergrenzen");
    }

    [Fact]
    public async Task Mit_Auftrag_nur_dieser_und_seine_direkten_Unterauftraege_sonst_das_ganze_Dossier()
    {
        var main = _world.AddOrder();
        var sub = _world.AddOrder(parent: main);
        var subOfSub = _world.AddOrder(parent: sub);
        var other = _world.AddOrder();
        var elsewhere = _world.AddOrder(dossierId: Guid.NewGuid());
        foreach (var order in new[] { main, sub, subOfSub, other, elsewhere })
        {
            _world.AddPosition(order, _world.AddTask(order));
        }

        var one = await _world.TasksHandler().Handle(new ListBillableTasks(InvoicingWorld.Dossier, main.Id.Value, null, InvoicingWorld.FromCaptured), CancellationToken.None);
        var all = await _world.TasksHandler().Handle(new ListBillableTasks(InvoicingWorld.Dossier, null, null, InvoicingWorld.FromCaptured), CancellationToken.None);

        one.Value.Select(task => task.OrderId).Should().Equal(main.Id.Value, sub.Id.Value);
        all.Value.Select(task => task.OrderId).Should().Equal(main.Id.Value, sub.Id.Value, subOfSub.Id.Value, other.Id.Value);
    }

    [Fact]
    public async Task Positionen_tragen_Artikel_Mengen_Preise_und_Stand_der_Verrechnung()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var billable = _world.AddPosition(order, task, groupType: 2, status: 30);
        var mine = _world.AddPosition(order, task, groupType: 4, status: 35, invoiceId: InvoicingWorld.Invoice);
        _world.AddPosition(order, task, status: 45, invoiceId: InvoicingWorld.OtherInvoice);
        var deleted = _world.AddPosition(order, task);
        _world.Base.Positions.Remove(deleted);

        var result = await _world.PositionsHandler().Handle(
            new ListBillablePositions([task.Id.Value, task.Id.Value], InvoicingWorld.Invoice, BillingThresholds.Original),
            CancellationToken.None);

        result.Value.Select(position => position.PositionId).Should().Equal(billable.Id.Value, mine.Id.Value);
        var first = result.Value[0];
        first.Kind.Should().Be(PriceLineKind.Service);
        first.ItemId.Should().Be(billable.ItemId);
        first.ItemNumber.Should().Be(billable.ItemNumber);
        first.Quantity.Should().Be(2m);
        first.Factor.Should().Be(4m);
        first.UnitPrice.Should().Be(95m);
        first.Status.Should().Be(30);
        first.InvoiceId.Should().BeNull();
        first.TaskNumber.Should().Be(task.Number);
        first.TaskDateFrom.Should().Be(task.DateFrom);
        result.Value[1].InvoiceId.Should().Be(InvoicingWorld.Invoice);
    }

    [Fact]
    public async Task Kopfangaben_auch_geloeschter_Auftraege_unbekannte_fehlen()
    {
        var order = _world.AddOrder();
        var gone = _world.AddOrder();
        _world.Base.Orders.Remove(gone);

        var result = await _world.HeadersHandler().Handle(new GetOrderInvoicingHeaders([gone.Id.Value, Guid.NewGuid(), order.Id.Value]), CancellationToken.None);

        result.Value.Select(header => header.OrderId).Should().Equal(order.Id.Value, gone.Id.Value);
        result.Value[0].IsDeleted.Should().BeFalse();
        result.Value[0].DossierId.Should().Be(InvoicingWorld.Dossier);
        result.Value[0].CustomerId.Should().Be(TaskWorld.Customer);
        result.Value[0].ExchangeRate.Should().Be(1m);
        result.Value[1].IsDeleted.Should().BeTrue("K-4: gelöschte werden geliefert, nicht verschwiegen");
    }

    [Fact]
    public async Task Entwuerfe_sind_die_verschiedenen_Rechnungen_der_Positionen_im_Status_35()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        _world.AddPosition(order, task, status: 35, invoiceId: InvoicingWorld.Invoice);
        _world.AddPosition(order, task, status: 45, invoiceId: InvoicingWorld.OtherInvoice);
        _world.AddPosition(order, task, status: 30);

        var result = await _world.DraftsHandler().Handle(new ListDraftInvoiceReferences(), CancellationToken.None);

        result.Value.Should().Equal(InvoicingWorld.Invoice);
    }

    [Fact]
    public async Task Die_Abfragen_verlangen_eine_Anmeldung_und_gueltige_Angaben()
    {
        var anonymous = new AnonymousInvoicingUser();

        var tasks = await new ListBillableTasksHandler(_world.Store, anonymous).Handle(
            new ListBillableTasks(InvoicingWorld.Dossier, null, null, BillingThresholds.Original), CancellationToken.None);
        var positions = await new ListBillablePositionsHandler(_world.Store, anonymous).Handle(
            new ListBillablePositions([Guid.NewGuid()], null, BillingThresholds.Original), CancellationToken.None);

        tasks.HasError<UnauthorizedError>().Should().BeTrue();
        positions.HasError<UnauthorizedError>().Should().BeTrue();

        new ListBillableTasksValidator().Validate(new ListBillableTasks(Guid.Empty, null, null, BillingThresholds.Original)).IsValid.Should().BeFalse();
        new ListBillableTasksValidator().Validate(new ListBillableTasks(InvoicingWorld.Dossier, null, null, new BillingThresholds(40, 21))).IsValid.Should().BeFalse();
        new ListBillablePositionsValidator().Validate(new ListBillablePositions([], null, BillingThresholds.Original)).IsValid.Should().BeFalse();
        new ListBillablePositionsValidator()
            .Validate(new ListBillablePositions(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList(), null, BillingThresholds.Original))
            .IsValid.Should().BeFalse("höchstens 200 Ids je Aufruf");
        new GetOrderInvoicingHeadersValidator().Validate(new GetOrderInvoicingHeaders([Guid.Empty])).IsValid.Should().BeFalse();
    }
}
