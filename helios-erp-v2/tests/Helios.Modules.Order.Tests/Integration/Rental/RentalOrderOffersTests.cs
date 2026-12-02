using FluentAssertions;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Integration.Rental;

/// <summary>
/// Angebote des Auftrags an das Mietkonto (Entwurf Mietkonto 6.4 VM-1 bis VM-3): Lesen auch
/// gelöschter Zeilen, Saldoverkauf nach R-16 und Transfer nach R-64 bis R-66 mit den Berichtigungen
/// F-06 und F-13.
/// </summary>
public sealed class RentalOrderOffersTests : OrderHandlerTestBase
{
    private static readonly DateOnly SaleDate = new(2026, 11, 20);

    private readonly IReferenceOrderSync _sync = Substitute.For<IReferenceOrderSync>();

    private MemoryRentalStore Store => new(Orders, Tasks, Positions);

    private RentalItemCatalog Catalog { get; } = new();

    private RentalPriceSource Prices { get; } = new();

    private OrderRecalculator NewRecalculator() => new(Orders, Tasks, Positions, Totals, Rates, Pricing, Clock);

    private AddRentalSalePositionHandler SaleHandler(OrderTestUser? user = null) =>
        new(Orders, Tasks, Positions, Store, Catalog, Prices, Customers, NewRecalculator(), _sync, user ?? OrderTestUser.SignedInOnly());

    private TransferRentalOrderHandler TransferHandler(OrderTestUser? user = null) =>
        new(Orders, Tasks, Positions, Store, Numbers, Dossiers, Departments, NewRecalculator(), _sync, user ?? OrderTestUser.SignedInOnly(), Clock);

    // ---- VM-1 ------------------------------------------------------------------------------------

    [Fact]
    public async Task Etappen_liefern_die_Angaben_des_Auftrags_auch_geloeschte()
    {
        var dossier = Dossiers.Add(null, Zurich);
        var order = await SeedOrderAsync(dossierId: dossier.Id);
        var task = await SeedTaskAsync(order, number: 2, dateFrom: new DateOnly(2026, 12, 3));
        Tasks.Remove(task);

        var result = await new ListRentalTaskReferencesHandler(Store, OrderTestUser.SignedInOnly())
            .Handle(new ListRentalTaskReferences([task.Id.Value, Guid.NewGuid()]), default);

        var reference = result.Value.Should().ContainSingle().Subject;
        reference.TaskId.Should().Be(task.Id.Value);
        reference.OrderId.Should().Be(order.Id.Value);
        reference.OrderNumber.Should().Be(300_001);
        reference.OrderTitle.Should().Be("Umzug Muster");
        reference.DossierId.Should().Be(dossier.Id);
        reference.DepartmentId.Should().Be(Zurich);
        reference.TaskNumber.Should().Be(2);
        reference.TaskDateFrom.Should().Be(new DateOnly(2026, 12, 3));
        reference.IsTaskDeleted.Should().BeTrue();
        reference.IsOrderDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Positionen_liefern_auch_geloeschte_und_lassen_unbekannte_weg()
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order);
        var kept = await SeedPositionAsync(order, task, unitPrice: 40m);
        var deleted = await SeedPositionAsync(order, task, sequence: 2);
        Positions.Remove(deleted);

        var result = await new ListRentalPositionsHandler(Store, OrderTestUser.SignedInOnly())
            .Handle(new ListRentalPositions([kept.Id.Value, deleted.Id.Value, Guid.NewGuid()]), default);

        result.Value.Should().HaveCount(2);
        result.Value.Single(row => row.PositionId == kept.Id.Value).Should().Be(
            new RentalPositionDto(kept.Id.Value, order.Id.Value, task.Id.Value, kept.ItemId, 40m, kept.Status, false));
        result.Value.Single(row => row.PositionId == deleted.Id.Value).IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Anmeldung_wird_abgelehnt()
    {
        var result = await new ListRentalPositionsHandler(Store, OrderTestUser.Anonymous())
            .Handle(new ListRentalPositions([Guid.NewGuid()]), default);

        result.IsFailed.Should().BeTrue();
    }

    [Fact]
    public void Listen_umfassen_1_bis_200_Ids()
    {
        var tooMany = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();

        new ListRentalTaskReferencesValidator().Validate(new ListRentalTaskReferences([])).IsValid.Should().BeFalse();
        new ListRentalPositionsValidator().Validate(new ListRentalPositions(tooMany)).IsValid.Should().BeFalse();
        new ListRentalPositionsValidator().Validate(new ListRentalPositions([Guid.Empty])).IsValid.Should().BeFalse();
        new ListRentalPositionsValidator().Validate(new ListRentalPositions(tooMany.Take(200).ToList())).IsValid.Should().BeTrue();
    }

    // ---- VM-2: Saldoverkauf (R-16) --------------------------------------------------------------

    [Fact]
    public async Task Verkauf_legt_die_Position_mit_vorgegebener_Id_nach_R16_an()
    {
        var priceList = Guid.NewGuid();
        var order = await SeedOrderAsync();
        order.Update(order.ToData() with { PriceListId = priceList });
        var task = await SeedTaskAsync(order, status: 30);
        var item = Catalog.Add();
        Prices.ByList[priceList] = 12.35m;
        var id = Guid.NewGuid();

        var result = await SaleHandler().Handle(Sale(id, order, task, item.Id, 3m), default);

        result.IsSuccess.Should().BeTrue();
        var position = Positions.All.Single(row => row.Id.Value == id);
        position.TaskId.Should().Be(task.Id);
        position.ItemId.Should().Be(item.Id);
        position.Quantity.Should().Be(3m);
        position.DeliveredQuantity.Should().Be(3m, "Menge = Liefermenge = Saldo");
        position.Factor.Should().Be(0m);
        position.DiscountPercent.Should().Be(0m);
        position.Status.Should().Be(OrderStatusRules.Reported);
        position.UnitPrice.Should().Be(12.35m);
        position.TotalAmount.Should().Be(37.05m, "der Auftrag rechnet neu");
        result.Value.Should().Be(new RentalSalePositionDto(id, 12.35m, 37.05m));
        Prices.Requests.Should().ContainSingle().Which.Should().Be(new OrderPriceRequest(item.Id, SaleDate, priceList, Zurich));
        Catalog.Languages.Should().Equal(order.Language);
        await _sync.Received(1).SyncTaskAsync(task.Id, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Verkauf_eines_Artikels_dessen_Faktor_zaehlt_rechnet_Menge_mal_Preis(int groupType)
    {
        // Nachprüfung W1/MV 4: Bei Dienstleistung und Miete zählt der Faktor; mit Faktor 0 wäre der Betrag 0.
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order);
        var item = Catalog.Add(groupType: groupType);
        Prices.Standard = 12.35m;
        var id = Guid.NewGuid();

        var result = await SaleHandler().Handle(Sale(id, order, task, item.Id, 3m), default);

        var position = Positions.All.Single(row => row.Id.Value == id);
        position.Factor.Should().Be(1m);
        position.TotalAmount.Should().Be(37.05m, "R-16: Netto = Gesamt = Menge × Preis (Original: decQty * decPrice)");
        result.Value.TotalAmount.Should().Be(37.05m);
    }

    [Fact]
    public void Faktor_des_Verkaufs_nach_der_Art_des_Artikels()
    {
        static OrderPositionItem Item(int groupType, bool isWarehouseRent = false) =>
            new(Guid.NewGuid(), "V-1", "Kauf", 1, groupType, isWarehouseRent, true, false, null);

        AddRentalSalePositionHandler.SaleFactor(Item(1)).Should().Be(0m, "Verkauf wie im Original");
        AddRentalSalePositionHandler.SaleFactor(Item(4)).Should().Be(0m);
        AddRentalSalePositionHandler.SaleFactor(Item(2)).Should().Be(1m);
        AddRentalSalePositionHandler.SaleFactor(Item(3)).Should().Be(1m);
        AddRentalSalePositionHandler.SaleFactor(Item(3, isWarehouseRent: true)).Should().Be(1m);
    }

    [Fact]
    public async Task Ohne_Preisliste_von_Auftrag_und_Kunde_gilt_der_Preis_der_Rueckfallpreisliste()
    {
        var customer = Customers.Add();
        var order = await SeedOrderAsync(customer.Id);
        var task = await SeedTaskAsync(order);
        var item = Catalog.Add();
        Prices.Standard = 50m;

        var result = await SaleHandler().Handle(Sale(Guid.NewGuid(), order, task, item.Id, 1m, fallbackPrice: 9.5m), default);

        result.Value.UnitPrice.Should().Be(9.5m);
        Prices.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Preis_in_der_Rueckfallpreisliste_gilt_die_Standardpreisliste()
    {
        var customer = Customers.Add();
        var order = await SeedOrderAsync(customer.Id);
        var task = await SeedTaskAsync(order);
        var item = Catalog.Add();
        Prices.Standard = 50m;

        var result = await SaleHandler().Handle(Sale(Guid.NewGuid(), order, task, item.Id, 1m), default);

        result.Value.UnitPrice.Should().Be(50m);
        Prices.Requests.Should().ContainSingle().Which.PriceListId.Should().BeNull();
    }

    [Fact]
    public async Task Die_Preisliste_des_Kunden_geht_der_Rueckfallpreisliste_vor()
    {
        var customerList = Guid.NewGuid();
        var customer = Customers.Add(priceListId: customerList);
        var order = await SeedOrderAsync(customer.Id);
        var task = await SeedTaskAsync(order);
        var item = Catalog.Add();
        Prices.ByList[customerList] = 7m;

        var result = await SaleHandler().Handle(Sale(Guid.NewGuid(), order, task, item.Id, 1m, fallbackPrice: 9.5m), default);

        result.Value.UnitPrice.Should().Be(7m);
        Prices.Requests.Should().ContainSingle().Which.PriceListId.Should().Be(customerList);
    }

    [Fact]
    public async Task Fremdwaehrungspreis_zum_Kurs_des_Auftrags_F06()
    {
        var order = await SeedOrderAsync(currencyId: TestCurrencyRates.Eur, exchangeRate: 0.95m);
        var task = await SeedTaskAsync(order);
        var item = Catalog.Add();
        Prices.Standard = 19m;
        var id = Guid.NewGuid();

        await SaleHandler().Handle(Sale(id, order, task, item.Id, 1m), default);

        Positions.All.Single(row => row.Id.Value == id).UnitPriceForeign.Should().Be(20m, "19 / 0.95 zum Kurs des Auftrags");
    }

    [Fact]
    public async Task Ein_vorhandener_Artikel_der_Etappe_wird_nicht_uebergangen()
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order);
        var item = Catalog.Add();
        await SeedPositionAsync(order, task, itemId: item.Id);
        Prices.Standard = 5m;

        var result = await SaleHandler().Handle(Sale(Guid.NewGuid(), order, task, item.Id, 2m), default);

        result.IsSuccess.Should().BeTrue();
        Positions.Visible.Count(row => row.ItemId == item.Id).Should().Be(2);
        Positions.Visible.Max(row => row.Sequence).Should().Be(2);
    }

    [Fact]
    public async Task Wiederholung_mit_derselben_Id_hat_keine_Wirkung_auch_nach_dem_Loeschen()
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order);
        var item = Catalog.Add();
        Prices.Standard = 5m;
        var id = Guid.NewGuid();
        var first = await SaleHandler().Handle(Sale(id, order, task, item.Id, 2m), default);

        var again = await SaleHandler().Handle(Sale(id, order, task, item.Id, 2m), default);
        Positions.Remove(Positions.All.Single(row => row.Id.Value == id));
        var afterDelete = await SaleHandler().Handle(Sale(id, order, task, item.Id, 2m), default);

        again.Value.Should().Be(first.Value);
        afterDelete.IsSuccess.Should().BeTrue();
        Positions.All.Count(row => row.Id.Value == id).Should().Be(1);
        Prices.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task Ein_nicht_mehr_bearbeitbarer_Auftrag_hindert_den_Verkauf_nicht()
    {
        var dossier = Dossiers.Add(null, Zurich, isOpen: false, closingDate: new DateOnly(2026, 10, 31));
        var order = await SeedOrderAsync(dossierId: dossier.Id);
        var task = await SeedTaskAsync(order, status: OrderStatusRules.InvoiceClosed);
        var item = Catalog.Add();

        var result = await SaleHandler().Handle(Sale(Guid.NewGuid(), order, task, item.Id, 1m), default);

        result.IsSuccess.Should().BeTrue("das Mietkonto hat den Verkauf geprüft");
    }

    [Fact]
    public async Task Ohne_Artikelkatalog_und_mit_fremder_Etappe_lehnt_der_Verkauf_ab()
    {
        var order = await SeedOrderAsync();
        var other = await SeedOrderAsync(number: 300_002);
        var task = await SeedTaskAsync(order);
        var foreignTask = await SeedTaskAsync(other);
        var item = Catalog.Add();

        var wrongTask = await SaleHandler().Handle(Sale(Guid.NewGuid(), order, foreignTask, item.Id, 1m), default);
        Catalog.IsAvailable = false;
        var noCatalog = await SaleHandler().Handle(Sale(Guid.NewGuid(), order, task, item.Id, 1m), default);

        wrongTask.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        RuleOf(noCatalog).Should().Be("integration.item_catalog.unavailable");
        Positions.All.Should().BeEmpty();
    }

    [Fact]
    public void Der_Verkauf_verlangt_eine_Menge_ueber_0()
    {
        var validator = new AddRentalSalePositionValidator();

        validator.Validate(new AddRentalSalePosition(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 0m, SaleDate, 83)).IsValid.Should().BeFalse();
        validator.Validate(new AddRentalSalePosition(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1.5m, SaleDate, 83)).IsValid.Should().BeTrue();
        validator.Validate(new AddRentalSalePosition(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1m, SaleDate, 0)).IsValid.Should().BeFalse();
    }

    // ---- VM-3: Transfer (R-64 bis R-66) ----------------------------------------------------------

    [Fact]
    public async Task Transfer_legt_den_Auftrag_im_Ziel_an_und_zieht_die_Positionen_um()
    {
        var world = await TransferWorldAsync();
        var newOrderId = Guid.NewGuid();

        var result = await TransferHandler().Handle(
            new TransferRentalOrder(newOrderId, world.Source.Id.Value, world.Target.Id, [world.Rent1.Id.Value, world.Rent2.Id.Value, world.Invoiced.Id.Value]),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = Orders.All.Single(order => order.Id.Value == newOrderId);
        result.Value.NewOrderNumber.Should().Be(created.Number);
        Numbers.Calls.Should().Equal(3);

        // R-64: Vorgaben des Zieldossiers, Angaben der Quelle (Kontakt und Objekt berichtigt, F-13).
        created.DossierId.Should().Be(world.Target.Id);
        created.DepartmentId.Should().Be(Zurich);
        created.OrderDate.Should().Be(Clock.Today);
        created.Status.Should().Be(OrderStatusRules.Captured);
        created.QuotationId.Should().BeNull();
        created.SourceOrderId.Should().BeNull();
        created.ResponsibleUserId.Should().Be(world.Target.Responsibles.ResponsibleUserId);
        created.CustomerId.Should().Be(world.Source.CustomerId);
        created.CustomerAddressId.Should().Be(world.Source.CustomerAddressId);
        created.CustomerContactId.Should().Be(world.Source.CustomerContactId);
        created.Title.Should().Be("Einlagerung Muster");
        created.CustomerReference.Should().Be("PO-1");
        created.Contact1.Should().Be("Frau Muster");
        created.ContactTypeNumber.Should().Be(2);
        created.Volume.Should().Be("40 m3");
        created.ObjectDescription.Should().Be("Villa");
        created.PaymentTermNumber.Should().Be(4);
        created.Discount2Percent.Should().Be(2m);

        // R-65: je Quelletappe eine Etappe, nicht in der Disposition.
        var newTasks = Tasks.All.Where(task => task.OrderId == created.Id).OrderBy(task => task.Number).ToList();
        newTasks.Select(task => task.Number).Should().Equal(1, 2);
        newTasks.Should().OnlyContain(task => !task.ShowInScheduling);
        newTasks[0].Status.Should().Be(30);
        newTasks[0].TransferStatus.Should().Be(2);
        newTasks[0].SourceTaskId.Should().Be(world.Task1.Id);
        newTasks[1].SourceTaskId.Should().Be(world.Task2.Id);

        // R-66: Kopie mit allen Werten, ohne Rechnung, Herkunft = alte Position; Quelle gelöscht.
        var copies = Positions.All.Where(position => position.OrderId == created.Id).ToList();
        copies.Should().HaveCount(3).And.OnlyContain(position => position.InvoiceId == null);
        var copy1 = copies.Single(position => position.SourcePositionId == world.Rent1.Id);
        copy1.TaskId.Should().Be(newTasks[0].Id);
        copy1.Quantity.Should().Be(world.Rent1.Quantity);
        copy1.UnitPrice.Should().Be(world.Rent1.UnitPrice);
        copy1.DeliveredQuantity.Should().Be(4m);
        copy1.Status.Should().Be(world.Rent1.Status);
        copies.Single(position => position.SourcePositionId == world.Invoiced.Id).Status.Should().Be(
            OrderStatusRules.InvoiceClosed, "wie im Original der Status der Quelle: die Kopie ist nicht fakturierbar");
        world.Rent1.IsDeleted.Should().BeTrue();
        world.Rent2.IsDeleted.Should().BeTrue();
        world.Invoiced.IsDeleted.Should().BeFalse("die Rechnung behält ihre Position");
        world.Other.IsDeleted.Should().BeFalse();

        result.Value.Moves.Should().HaveCount(3);
        result.Value.Moves.Should().ContainEquivalentOf(new RentalPositionMoveDto(world.Rent1.Id.Value, copy1.Id.Value, newTasks[0].Id.Value, 1));
        Totals.All.Should().Contain(totals => totals.Id == created.Id, "der neue Auftrag wird gerechnet");

        // Referenzauftrag: geänderte Quelletappen und neue Etappen (wie AddOrderPositions und Löschen).
        await _sync.Received(1).SyncTaskAsync(world.Task1.Id, Arg.Any<CancellationToken>());
        await _sync.Received(1).SyncTaskAsync(world.Task2.Id, Arg.Any<CancellationToken>());
        await _sync.Received(1).SyncTaskAsync(newTasks[0].Id, Arg.Any<CancellationToken>());
        await _sync.Received(1).SyncTaskAsync(newTasks[1].Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Die_Kopie_einer_fakturierten_Mietposition_traegt_Status_und_Betraege_der_Quelle_und_ist_nicht_fakturierbar()
    {
        // Nachprüfung W1/MV 1: 10 Stück × Faktor 1 × 50, einmal per Einzelrechnung fakturiert (Status 40).
        var world = await TransferWorldAsync();
        var rent = RentPosition(world.Source, world.Task1, quantity: 10m, factor: 1m, unitPrice: 50m, total: 500m);
        rent.SetInvoice(Guid.NewGuid(), OrderStatusRules.InvoiceClosed);
        var marked = RentPosition(world.Source, world.Task1, quantity: 2m, factor: 1m, unitPrice: 30m, total: 60m, sequence: 4);
        marked.SetInvoice(null, OrderStatusRules.MarkedInvoiced);
        var legacy = RentPosition(world.Source, world.Task1, quantity: 1m, factor: 1m, unitPrice: 20m, total: 20m, sequence: 5);
        legacy.SetInvoice(Guid.NewGuid(), OrderStatusRules.Reported);
        await Positions.AddAsync(rent);
        await Positions.AddAsync(marked);
        await Positions.AddAsync(legacy);

        var result = await TransferHandler().Handle(
            new TransferRentalOrder(Guid.NewGuid(), world.Source.Id.Value, world.Target.Id, [rent.Id.Value, marked.Id.Value, legacy.Id.Value]),
            default);

        result.IsSuccess.Should().BeTrue();
        var copies = Positions.All.Where(position => position.OrderId.Value == result.Value.NewOrderId).ToDictionary(position => position.SourcePositionId!.Value);
        copies[rent.Id].Status.Should().Be(OrderStatusRules.InvoiceClosed, "Original: intStatus unverändert, nur intInvoiceID = 0");
        copies[rent.Id].InvoiceId.Should().BeNull();
        copies[rent.Id].TotalAmount.Should().Be(500m, "die Beträge der Quelle bleiben; die Neuberechnung fasst die Kopie nicht an");
        copies[rent.Id].NetAmount.Should().Be(500m);
        copies[marked.Id].Status.Should().Be(OrderStatusRules.MarkedInvoiced, "bewusst nicht verrechnet bleibt nicht verrechnet");
        copies[legacy.Id].Status.Should().Be(OrderStatusRules.MarkedInvoiced, "Rechnungsbezug unter Status 35 (Altdaten)");
        copies.Values.Should().OnlyContain(copy => copy.Status > 34 && OrderRecalculation.IsInvoiced(copy),
            "fakturierbar sind nur Status bis 34 (Rechnung R-11): die Miete fakturiert allein das Mietkonto");
        new[] { rent, marked, legacy }.Should().OnlyContain(source => !source.IsDeleted, "die Rechnung behält ihre Position");
        await _sync.DidNotReceive().SyncTaskAsync(world.Task1.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Der_Status_der_Kopie_folgt_der_Quelle()
    {
        var order = OrderEntry.Create(OrderEntryId.New(), 300_060, new OrderOrigin { DepartmentId = Zurich }, new OrderHeaderData { OrderDate = new DateOnly(2026, 3, 1) });
        var task = OrderTask.Create(OrderTaskId.New(), order.Id, 1, new OrderTaskData { Name = "Lieferung", DateFrom = new DateOnly(2026, 3, 5) }, new OrderTaskState(30));
        OrderPosition At(int status, Guid? invoiceId = null)
        {
            var position = RentPosition(order, task, 1m, 1m, 10m, 10m);
            position.SetInvoice(invoiceId, status);
            return position;
        }

        TransferRentalOrderHandler.CopiedStatus(At(OrderStatusRules.WarehouseIssued)).Should().Be(OrderStatusRules.WarehouseIssued);
        TransferRentalOrderHandler.CopiedStatus(At(OrderStatusRules.Reported)).Should().Be(OrderStatusRules.Reported);
        TransferRentalOrderHandler.CopiedStatus(At(OrderStatusRules.InvoiceCaptured, Guid.NewGuid())).Should().Be(OrderStatusRules.InvoiceCaptured);
        TransferRentalOrderHandler.CopiedStatus(At(OrderStatusRules.InvoiceTransferred, Guid.NewGuid())).Should().Be(OrderStatusRules.InvoiceTransferred);
        TransferRentalOrderHandler.CopiedStatus(At(OrderStatusRules.MarkedInvoiced)).Should().Be(OrderStatusRules.MarkedInvoiced);
        TransferRentalOrderHandler.CopiedStatus(At(OrderStatusRules.Reported, Guid.NewGuid())).Should().Be(OrderStatusRules.MarkedInvoiced);
    }

    [Fact]
    public async Task Wiederholung_mit_derselben_NewOrderId_liefert_die_Zuordnung_ohne_Wirkung()
    {
        var world = await TransferWorldAsync();
        var command = new TransferRentalOrder(Guid.NewGuid(), world.Source.Id.Value, world.Target.Id, [world.Rent1.Id.Value, world.Rent2.Id.Value]);
        var first = await TransferHandler().Handle(command, default);
        var orderCount = Orders.All.Count;

        var again = await TransferHandler().Handle(command, default);

        again.IsSuccess.Should().BeTrue();
        again.Value.NewOrderNumber.Should().Be(first.Value.NewOrderNumber);
        again.Value.Moves.Should().BeEquivalentTo(first.Value.Moves);
        Orders.All.Should().HaveCount(orderCount);
        Numbers.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Die_Sperre_des_Ziels_gilt_die_der_Quelle_nicht()
    {
        var world = await TransferWorldAsync();
        var locked = Dossiers.Add(world.Source.CustomerId, Zurich, isActive: false);

        var intoLocked = await TransferHandler().Handle(
            new TransferRentalOrder(Guid.NewGuid(), world.Source.Id.Value, locked.Id, [world.Rent1.Id.Value]), default);
        var fromLocked = await TransferHandler().Handle(
            new TransferRentalOrder(Guid.NewGuid(), world.Source.Id.Value, world.Target.Id, [world.Rent1.Id.Value]), default);

        RuleOf(intoLocked).Should().Be("order.order.target_dossier_locked");
        fromLocked.IsSuccess.Should().BeTrue("das Quelldossier ist abgeschlossen und darf es sein");
    }

    [Fact]
    public async Task Geloeschte_Positionen_ziehen_nicht_um_F13()
    {
        var world = await TransferWorldAsync();
        Positions.Remove(world.Rent2);

        var result = await TransferHandler().Handle(
            new TransferRentalOrder(Guid.NewGuid(), world.Source.Id.Value, world.Target.Id, [world.Rent1.Id.Value, world.Rent2.Id.Value]), default);

        result.Value.Moves.Should().ContainSingle().Which.SourcePositionId.Should().Be(world.Rent1.Id.Value);
        Tasks.All.Count(task => task.OrderId.Value == result.Value.NewOrderId).Should().Be(1, "Etappe 2 hat keine umziehende Position mehr");
    }

    [Fact]
    public async Task Nur_geloeschte_Positionen_legen_keinen_Auftrag_an()
    {
        var world = await TransferWorldAsync();
        Positions.Remove(world.Rent1);
        var orderCount = Orders.All.Count;

        var result = await TransferHandler().Handle(
            new TransferRentalOrder(Guid.NewGuid(), world.Source.Id.Value, world.Target.Id, [world.Rent1.Id.Value]), default);

        RuleOf(result).Should().Be(RentalOrderRules.NothingToTransfer);
        Orders.All.Should().HaveCount(orderCount);
        Numbers.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Fremde_oder_unbekannte_Positionen_sind_nicht_gefunden()
    {
        var world = await TransferWorldAsync();
        var other = await SeedOrderAsync(number: 300_009);
        var otherTask = await SeedTaskAsync(other);
        var foreign = await SeedPositionAsync(other, otherTask);

        var unknown = await TransferHandler().Handle(
            new TransferRentalOrder(Guid.NewGuid(), world.Source.Id.Value, world.Target.Id, [world.Rent1.Id.Value, Guid.NewGuid()]), default);
        var fromOther = await TransferHandler().Handle(
            new TransferRentalOrder(Guid.NewGuid(), world.Source.Id.Value, world.Target.Id, [foreign.Id.Value]), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        fromOther.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        world.Rent1.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_Dossier_meldet_der_Transfer_den_fehlenden_Port()
    {
        var world = await TransferWorldAsync();
        Dossiers.IsAvailable = false;

        var result = await TransferHandler().Handle(
            new TransferRentalOrder(Guid.NewGuid(), world.Source.Id.Value, world.Target.Id, [world.Rent1.Id.Value]), default);

        RuleOf(result).Should().Be("integration.dossier_directory.unavailable");
    }

    [Fact]
    public void Der_Transfer_verlangt_eine_neue_Id_und_1_bis_200_Positionen()
    {
        var validator = new TransferRentalOrderValidator();
        var source = Guid.NewGuid();

        validator.Validate(new TransferRentalOrder(source, source, Guid.NewGuid(), [Guid.NewGuid()])).IsValid.Should().BeFalse();
        validator.Validate(new TransferRentalOrder(Guid.NewGuid(), source, Guid.NewGuid(), [])).IsValid.Should().BeFalse();
        validator.Validate(new TransferRentalOrder(Guid.NewGuid(), source, Guid.NewGuid(), [Guid.NewGuid()])).IsValid.Should().BeTrue();
    }

    // ---- Hilfen ----------------------------------------------------------------------------------

    private static AddRentalSalePosition Sale(Guid id, OrderEntry order, OrderTask task, Guid itemId, decimal quantity, decimal? fallbackPrice = null) =>
        new(id, order.Id.Value, task.Id.Value, itemId, quantity, SaleDate, 83, fallbackPrice);

    /// <summary>Eine Mietposition (Gruppe der Art 3) mit gespeicherten Beträgen, noch nicht im Speicher.</summary>
    private static OrderPosition RentPosition(OrderEntry order, OrderTask task, decimal quantity, decimal factor, decimal unitPrice, decimal total, int sequence = 3)
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(Guid.NewGuid(), "M-100", "Mietbox", 1, 3, false, true, false, null),
            new OrderPositionData { Quantity = quantity, Factor = factor, UnitPrice = unitPrice, UnitPriceForeign = unitPrice });
        position.SetDeliveredQuantity(quantity);
        var amounts = new PriceAmounts(total, 0m, 0m, 0m, 0m, total);
        position.ApplyCalculation(new PriceLineResult(position.Id.Value, 0m, amounts, amounts));
        return position;
    }

    private sealed record TransferSetup(
        OrderEntry Source,
        DossierReference Target,
        OrderTask Task1,
        OrderTask Task2,
        OrderPosition Rent1,
        OrderPosition Rent2,
        OrderPosition Invoiced,
        OrderPosition Other);

    /// <summary>
    /// Quelle im abgeschlossenen Dossier mit zwei Etappen: Etappe 1 mit Miete 1 und einer anderen
    /// Position, Etappe 2 mit Miete 2 und einer fakturierten Position; Ziel offen im selben Bereich.
    /// </summary>
    private async Task<TransferSetup> TransferWorldAsync()
    {
        var customer = Customers.Add();
        var sourceDossier = Dossiers.Add(customer.Id, Zurich, isOpen: false, closingDate: new DateOnly(2026, 10, 31));
        var responsibles = new BusinessResponsibles(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var target = Dossiers.Add(customer.Id, Zurich, responsibles: responsibles, number: 26_0002);

        var source = OrderEntry.Create(
            OrderEntryId.New(),
            300_050,
            new OrderOrigin { DepartmentId = Zurich, DossierId = sourceDossier.Id },
            new OrderHeaderData
            {
                OrderDate = new DateOnly(2026, 3, 1),
                CustomerId = customer.Id,
                CustomerAddressId = Guid.NewGuid(),
                CustomerContactId = Guid.NewGuid(),
                Title = "Einlagerung Muster",
                CustomerReference = "PO-1",
                Contact1 = "Frau Muster",
                ContactTypeNumber = 2,
                Volume = "40 m3",
                ObjectDescription = "Villa",
                PaymentTermNumber = 4,
                Discount2Percent = 2m,
            });
        await Orders.AddAsync(source);

        var task1 = OrderTask.Create(OrderTaskId.New(), source.Id, 1, new OrderTaskData { Name = "Lieferung", DateFrom = new DateOnly(2026, 3, 5) }, new OrderTaskState(30, TransferStatus: 2));
        var task2 = OrderTask.Create(OrderTaskId.New(), source.Id, 2, new OrderTaskData { Name = "Nachlieferung", DateFrom = new DateOnly(2026, 4, 5) }, new OrderTaskState(25));
        await Tasks.AddAsync(task1);
        await Tasks.AddAsync(task2);

        var rent1 = await SeedPositionAsync(source, task1, unitPrice: 8m, quantity: 4m);
        rent1.SetDeliveredQuantity(4m);
        rent1.RaiseStatus(30);
        var other = await SeedPositionAsync(source, task1, sequence: 2);
        var rent2 = await SeedPositionAsync(source, task2, unitPrice: 6m);
        var invoiced = await SeedPositionAsync(source, task2, sequence: 2);
        invoiced.SetInvoice(Guid.NewGuid(), OrderStatusRules.InvoiceClosed);

        return new TransferSetup(source, target, task1, task2, rent1, rent2, invoiced, other);
    }
}
