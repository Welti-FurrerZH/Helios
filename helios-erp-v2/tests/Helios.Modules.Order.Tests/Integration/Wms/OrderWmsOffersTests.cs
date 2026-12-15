using FluentAssertions;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Integration.Rental;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Integration.Wms;

/// <summary>
/// Angebote des Auftrags an das WMS (WMS-Kern 6.4; WR-56 bis WR-61, Paket WA): Lagerauftrag anlegen,
/// ändern und löschen, Etappen und Köpfe lesen, Lieferschein-Positionen, Status und Abschluss.
/// </summary>
public sealed class OrderWmsOffersTests : OrderHandlerTestBase
{
    private static readonly Guid Anna = Guid.Parse("0a0a0000-0000-4000-8000-00000000a011");
    private static readonly Guid Beat = Guid.Parse("0a0a0000-0000-4000-8000-00000000a012");
    private static readonly Guid Vera = Guid.Parse("0a0a0000-0000-4000-8000-00000000a013");
    private static readonly Guid Branch = Guid.Parse("0b0b0000-0000-4000-8000-000000000004");

    private readonly IReferenceOrderSync _sync = Substitute.For<IReferenceOrderSync>();

    private MemoryOrderWmsStore? _store;

    private MemoryOrderWmsStore Store => _store ??= new(Orders, Tasks, Positions, Addresses);

    private RentalItemCatalog Catalog { get; } = new();

    private RentalPriceSource Prices { get; } = new();

    private OrderRecalculator NewRecalculator() => new(Orders, Tasks, Positions, Totals, Rates, Pricing, Clock);

    private CreateWarehouseOrderHandler CreateHandler(OrderTestUser? user = null) =>
        new(Orders, Tasks, Positions, Addresses, Store, Numbers, Dossiers, Customers, Departments, Rates, Catalog, Prices, NewRecalculator(), user ?? OrderTestUser.SignedInOnly());

    private UpdateWarehouseOrderHandler UpdateHandler() =>
        new(Orders, Tasks, Positions, Addresses, Dossiers, Customers, Catalog, Prices, NewRecalculator(), _sync, OrderTestUser.SignedInOnly());

    private DeleteWarehouseOrderHandler DeleteHandler() =>
        new(Orders, Tasks, Positions, Addresses, Requirements, Assignments, Carriers, Claims, Totals, Dossiers, Customers, OrderTestUser.SignedInOnly());

    private (CustomerReference Customer, DossierReference Dossier) SeedDossier(bool isActive = true, DateOnly? closingDate = null, bool blocked = false)
    {
        var priceList = Guid.NewGuid();
        var customer = Customers.Add(addressId: Guid.NewGuid(), priceListId: priceList, paymentTermNumber: 30, isBlocked: blocked);
        var dossier = Dossiers.Add(
            customer.Id,
            Zurich,
            Branch,
            isActive: isActive,
            closingDate: closingDate,
            responsibles: new BusinessResponsibles(Anna, Vera, Beat));
        return (customer, dossier);
    }

    private async Task<WarehouseOrderCreatedDto> CreateAsync(DossierReference dossier, WarehouseOrderInput input, Guid? requestId = null)
    {
        var result = await CreateHandler().Handle(new CreateWarehouseOrder(requestId ?? Guid.NewGuid(), dossier.Id, input), default);
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        return result.Value;
    }

    // ---- Anlegen (WR-56) -------------------------------------------------------------------------

    [Fact]
    public async Task Anlegen_uebernimmt_Bereich_Sparte_Debitor_und_Zustaendige_aus_dem_Dossier()
    {
        var (customer, dossier) = SeedDossier();

        var created = await CreateAsync(dossier, WmsOrderSample.Order());

        created.WasCreated.Should().BeTrue();
        created.TaskNumber.Should().Be(1);
        var order = Orders.All.Should().ContainSingle().Subject;
        order.Id.Value.Should().Be(created.OrderId);
        order.Number.Should().Be(created.OrderNumber);
        order.DossierId.Should().Be(dossier.Id);
        order.DepartmentId.Should().Be(Zurich);
        order.BranchId.Should().Be(Branch);
        order.CustomerId.Should().Be(customer.Id);
        order.CustomerAddressId.Should().Be(customer.AddressId, "ohne Angabe gilt die Adresse des Kunden");
        order.PriceListId.Should().Be(customer.PriceListId);
        order.PaymentTermNumber.Should().Be(30);
        order.ResponsibleUserId.Should().Be(Anna);
        order.ExternalUserId.Should().Be(Vera);
        order.AccountManagerUserId.Should().Be(Beat);
        order.Title.Should().Be("Lagerauftrag Muster");
        order.OrderDate.Should().Be(new DateOnly(2026, 11, 24));
        order.CustomerReference.Should().Be("PO-4711");
        order.InternalNotes.Should().Be("Bitte vorher anrufen");
        Totals.All.Should().ContainSingle(totals => totals.Id == order.Id, "die Summen entstehen mit dem Auftrag");
    }

    [Fact]
    public async Task Anlegen_legt_Etappe_1_und_die_Adressen_in_ihrer_Reihenfolge_an()
    {
        var (_, dossier) = SeedDossier();

        var created = await CreateAsync(dossier, WmsOrderSample.Order(task: WmsOrderSample.Task(showInScheduling: false)));

        var task = Tasks.All.Should().ContainSingle().Subject;
        task.Id.Value.Should().Be(created.TaskId);
        task.Number.Should().Be(1);
        task.Name.Should().Be("Auslagerung");
        task.DateFrom.Should().Be(new DateOnly(2026, 12, 2));
        task.CustomerTimeFrom.Should().Be(new TimeOnly(8, 0));
        task.CustomerTimeTo.Should().Be(new TimeOnly(10, 0));
        task.DateTimeText.Should().Be("Vormittag");
        task.Volume.Should().Be("12 m3");
        task.Instructions.Should().Be("Rampe 3 benutzen");
        task.AuxiliaryMaterial.Should().Be("Decken");
        task.Packing.Should().Be("Karton");
        task.ShowInScheduling.Should().BeFalse();
        task.Status.Should().Be(OrderStatusRules.Captured);
        Addresses.All.OrderBy(address => address.SortOrder).Select(address => (address.SortOrder, address.Kind, address.Name))
            .Should().Equal((1, OrderTaskAddressKinds.Loading, "Lager Dietlikon"), (2, OrderTaskAddressKinds.Unloading, "Empfang Muster"));
    }

    [Fact]
    public async Task Anlegen_preist_die_Leistungspositionen_mit_der_Preisliste_des_Kunden_am_Bestelldatum()
    {
        var (customer, dossier) = SeedDossier();
        var service = Catalog.Add("D-100", groupType: 2);
        var sale = Catalog.Add("V-200", groupType: 1);
        Prices.ByList[customer.PriceListId!.Value] = 85.555m;

        await CreateAsync(dossier, WmsOrderSample.Order(positions:
        [
            new WarehouseServicePositionInput(service.Id, 2m, 3.5m, 4, "Keller"),
            new WarehouseServicePositionInput(sale.Id, 10m, null, 1, string.Empty),
        ]));

        var positions = Positions.All.OrderBy(position => position.Sequence).ToList();
        positions.Should().HaveCount(2);
        positions[0].Sequence.Should().Be(1);
        positions[0].ItemNumber.Should().Be("D-100");
        positions[0].Quantity.Should().Be(2m);
        positions[0].Factor.Should().Be(3.5m, "die Dauer der Anfrage gilt");
        positions[0].UnitPrice.Should().Be(85.56m);
        positions[0].OrderTypeNumber.Should().Be(4);
        positions[0].Room.Should().Be("Keller");
        positions[1].Sequence.Should().Be(2);
        positions[1].Factor.Should().Be(0m, "Verkauf hat ohne Dauer keinen Faktor (R-09)");
        Prices.Requests.Should().OnlyContain(request => request.Date == new DateOnly(2026, 11, 24) && request.PriceListId == customer.PriceListId && request.DepartmentId == Zurich);
        Catalog.Languages.Should().OnlyContain(language => language == OrderLanguages.Default);
    }

    [Fact]
    public async Task F_WK_21_Anlegen_ist_ueber_die_Anfrage_wiederholbar()
    {
        var (_, dossier) = SeedDossier();
        var requestId = Guid.NewGuid();

        var first = await CreateAsync(dossier, WmsOrderSample.Order(), requestId);
        var second = await CreateAsync(dossier, WmsOrderSample.Order(title: "anders"), requestId);

        second.Should().Be(first with { WasCreated = false });
        Orders.All.Should().ContainSingle();
        Tasks.All.Should().ContainSingle();
        Store.Requests.Should().ContainSingle().Which.RequestId.Should().Be(requestId);
        Numbers.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Wiederholte_Anfrage_eines_inzwischen_geloeschten_Auftrags_ist_ein_Fehler()
    {
        var (_, dossier) = SeedDossier();
        var requestId = Guid.NewGuid();
        await CreateAsync(dossier, WmsOrderSample.Order(), requestId);
        Orders.Remove(Orders.All.Single());

        var result = await CreateHandler().Handle(new CreateWarehouseOrder(requestId, dossier.Id, WmsOrderSample.Order()), default);

        RuleOf(result).Should().Be(OrderWmsRules.RequestOrderDeleted);
        Orders.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Anlegen_verlangt_ein_offenes_Dossier_und_einen_freien_Kunden()
    {
        var (_, inactive) = SeedDossier(isActive: false);
        var (_, blocked) = SeedDossier(blocked: true);
        var (_, closing) = SeedDossier(closingDate: new DateOnly(2026, 12, 1));

        RuleOf(await CreateHandler().Handle(new CreateWarehouseOrder(Guid.NewGuid(), inactive.Id, WmsOrderSample.Order()), default))
            .Should().Be(OrderRules.DossierLocked);
        RuleOf(await CreateHandler().Handle(new CreateWarehouseOrder(Guid.NewGuid(), blocked.Id, WmsOrderSample.Order()), default))
            .Should().Be(OrderRules.CustomerBlocked);
        RuleOf(await CreateHandler().Handle(new CreateWarehouseOrder(Guid.NewGuid(), closing.Id, WmsOrderSample.Order()), default))
            .Should().Be(OrderWmsRules.DateAfterClosing, "die Etappe am 2.12. liegt nach dem Abschluss am 1.12.");
        (await CreateHandler().Handle(new CreateWarehouseOrder(Guid.NewGuid(), Guid.NewGuid(), WmsOrderSample.Order()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        Orders.All.Should().BeEmpty();
        Numbers.Calls.Should().BeEmpty("die Nummer wird erst nach allen Prüfungen gezogen");
    }

    [Fact]
    public async Task Anlegen_lehnt_inaktive_Artikel_ab_und_braucht_den_Katalog_nur_mit_Positionen()
    {
        var (_, dossier) = SeedDossier();
        var inactive = Catalog.Add("V-900", isActive: false);

        RuleOf(await CreateHandler().Handle(
                new CreateWarehouseOrder(Guid.NewGuid(), dossier.Id, WmsOrderSample.Order(positions: [new WarehouseServicePositionInput(inactive.Id, 1m, null, 0, string.Empty)])),
                default))
            .Should().Be(OrderTaskRules.ItemInactive);

        Catalog.IsAvailable = false;
        RuleOf(await CreateHandler().Handle(
                new CreateWarehouseOrder(Guid.NewGuid(), dossier.Id, WmsOrderSample.Order(positions: [new WarehouseServicePositionInput(inactive.Id, 1m, null, 0, string.Empty)])),
                default))
            .Should().Be("integration.item_catalog.unavailable");
        (await CreateHandler().Handle(new CreateWarehouseOrder(Guid.NewGuid(), dossier.Id, WmsOrderSample.Order()), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Anmeldung_wird_abgelehnt()
    {
        var (_, dossier) = SeedDossier();

        var result = await CreateHandler(OrderTestUser.Anonymous()).Handle(new CreateWarehouseOrder(Guid.NewGuid(), dossier.Id, WmsOrderSample.Order()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public void Pruefung_der_Eingabe()
    {
        var validator = new CreateWarehouseOrderValidator();
        var valid = new CreateWarehouseOrder(Guid.NewGuid(), Guid.NewGuid(), WmsOrderSample.Order());

        validator.Validate(valid).IsValid.Should().BeTrue();
        validator.Validate(valid with { RequestId = Guid.Empty }).IsValid.Should().BeFalse();
        validator.Validate(valid with { Order = WmsOrderSample.Order(task: WmsOrderSample.Task(new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 1))) })
            .IsValid.Should().BeFalse();
        validator.Validate(valid with { Order = WmsOrderSample.Order(positions: [new WarehouseServicePositionInput(Guid.NewGuid(), 1.234m, null, 0, string.Empty)]) })
            .IsValid.Should().BeFalse();
        validator.Validate(valid with { Order = WmsOrderSample.Order(positions: Enumerable.Range(0, OrderWmsRules.MaxServicePositions + 1).Select(_ => new WarehouseServicePositionInput(Guid.NewGuid(), 1m, null, 0, string.Empty)).ToList()) })
            .IsValid.Should().BeFalse();
    }

    // ---- Ändern (WR-57) --------------------------------------------------------------------------

    [Fact]
    public async Task Aendern_ersetzt_Kopf_Etappe_und_Adressen()
    {
        var (_, dossier) = SeedDossier();
        var created = await CreateAsync(dossier, WmsOrderSample.Order());
        var changed = WmsOrderSample.Order(
            title: "Geändert",
            task: WmsOrderSample.Task(new DateOnly(2026, 12, 4)),
            addresses: [WmsOrderSample.Address(OrderTaskAddressKinds.Unloading, "Neuer Empfang")]);

        var result = await UpdateHandler().Handle(new UpdateWarehouseOrder(created.OrderId, changed), default);

        result.IsSuccess.Should().BeTrue();
        var order = Orders.All.Single();
        order.Title.Should().Be("Geändert");
        order.DossierId.Should().Be(dossier.Id);
        Tasks.All.Single().DateFrom.Should().Be(new DateOnly(2026, 12, 4));
        Addresses.Visible.Should().ContainSingle().Which.Name.Should().Be("Neuer Empfang");
        await _sync.Received(1).SyncTaskAsync(Tasks.All.Single().Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Aendern_gleicht_Leistungspositionen_nach_Artikel_ab_und_loescht_keine()
    {
        var (customer, dossier) = SeedDossier();
        var keep = Catalog.Add("D-100", groupType: 2);
        var drop = Catalog.Add("D-200", groupType: 2);
        var reported = Catalog.Add("D-300", groupType: 2);
        var added = Catalog.Add("D-400", groupType: 2);
        Prices.ByList[customer.PriceListId!.Value] = 50m;
        var created = await CreateAsync(dossier, WmsOrderSample.Order(positions:
        [
            new WarehouseServicePositionInput(keep.Id, 1m, 2m, 0, string.Empty),
            new WarehouseServicePositionInput(drop.Id, 1m, 2m, 0, string.Empty),
            new WarehouseServicePositionInput(reported.Id, 1m, 2m, 0, string.Empty),
        ]));
        var done = Positions.All.Single(position => position.ItemId == reported.Id);
        done.RaiseStatus(OrderStatusRules.Reported);
        Prices.ByList[customer.PriceListId!.Value] = 99m;

        var result = await UpdateHandler().Handle(
            new UpdateWarehouseOrder(created.OrderId, WmsOrderSample.Order(positions:
            [
                new WarehouseServicePositionInput(keep.Id, 5m, 3m, 2, "Estrich"),
                new WarehouseServicePositionInput(added.Id, 1m, 1m, 0, string.Empty),
            ])),
            default);

        result.IsSuccess.Should().BeTrue();
        var visible = Positions.Visible.ToList();
        visible.Select(position => position.ItemNumber).Should().BeEquivalentTo(
            new[] { "D-100", "D-200", "D-300", "D-400" },
            "Positionen ohne Zeile bleiben stehen (usp_WMS_ORDE_SaveOrder.sql:767-769)");
        var kept = visible.Single(position => position.ItemId == keep.Id);
        (kept.Quantity, kept.Factor, kept.OrderTypeNumber, kept.Room, kept.UnitPrice).Should().Be((5m, 3m, 2, "Estrich", 50m), "der Preis bleibt");
        visible.Single(position => position.ItemId == drop.Id).Quantity.Should().Be(1m);
        visible.Single(position => position.ItemId == added.Id).Should().Match<OrderPosition>(position => position.UnitPrice == 99m && position.Sequence == 4);
        visible.Single(position => position.ItemId == reported.Id).Quantity.Should().Be(1m);
    }

    [Fact]
    public async Task Aendern_laesst_Handpositionen_Lieferungen_und_Lagermiete_unberuehrt()
    {
        var (_, dossier) = SeedDossier();
        var service = Catalog.Add("D-100", groupType: 2);
        var created = await CreateAsync(dossier, WmsOrderSample.Order(positions: [new WarehouseServicePositionInput(service.Id, 1m, 2m, 0, string.Empty)]));
        var order = Orders.All.Single();
        var task = Tasks.All.Single();
        var byHand = await AddPositionAsync(order, task, 2, groupType: 2, warehouseRent: false);
        var delivered = await AddPositionAsync(order, task, 3, groupType: 1, warehouseRent: false);
        delivered.SetDeliveredQuantity(1m);
        var warehouseRent = await AddPositionAsync(order, task, 4, groupType: 3, warehouseRent: true);

        // Portal: ohne Leistungspositionen.
        var empty = await UpdateHandler().Handle(new UpdateWarehouseOrder(created.OrderId, WmsOrderSample.Order(title: "Portal")), default);

        empty.IsSuccess.Should().BeTrue();
        Positions.Visible.Should().HaveCount(4, "eine leere Liste ändert keine Position");

        // Desktop: eine Zeile zum Artikel der Handposition.
        var result = await UpdateHandler().Handle(
            new UpdateWarehouseOrder(created.OrderId, WmsOrderSample.Order(positions:
            [
                new WarehouseServicePositionInput(byHand.ItemId, 7m, 1m, 0, string.Empty),
            ])),
            default);

        result.IsSuccess.Should().BeTrue();
        byHand.Quantity.Should().Be(7m, "eine Zeile der Anfrage ändert die offene Position desselben Artikels");
        (delivered.Quantity, delivered.DeliveredQuantity, delivered.IsDeleted).Should().Be((1m, 1m, false));
        (warehouseRent.Quantity, warehouseRent.IsDeleted).Should().Be((1m, false));
        Positions.Visible.Single(position => position.ItemId == service.Id).Quantity.Should().Be(1m, "ohne Zeile bleibt sie stehen");
        OrderWmsRules.IsReplaceable(delivered).Should().BeFalse();
        OrderWmsRules.IsReplaceable(warehouseRent).Should().BeFalse();
        OrderWmsRules.IsReplaceable(byHand).Should().BeTrue();
    }

    [Fact]
    public async Task Aendern_verlangt_eine_bearbeitbare_Etappe()
    {
        var (_, dossier) = SeedDossier();
        var created = await CreateAsync(dossier, WmsOrderSample.Order());
        Tasks.All.Single().RaiseStatus(OrderStatusRules.Dispatched);

        var result = await UpdateHandler().Handle(new UpdateWarehouseOrder(created.OrderId, WmsOrderSample.Order(title: "zu spät")), default);

        RuleOf(result).Should().Be(OrderTaskRules.TaskNotEditable);
        Orders.All.Single().Title.Should().Be("Lagerauftrag Muster");
    }

    [Fact]
    public async Task Aendern_eines_unbekannten_Auftrags_ist_nicht_gefunden()
    {
        var result = await UpdateHandler().Handle(new UpdateWarehouseOrder(Guid.NewGuid(), WmsOrderSample.Order()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Löschen (WR-58) -------------------------------------------------------------------------

    [Fact]
    public async Task Loeschen_entfernt_Auftrag_Etappen_Positionen_und_Adressen_und_ist_wiederholbar()
    {
        var (_, dossier) = SeedDossier();
        var item = Catalog.Add("D-100", groupType: 2);
        var created = await CreateAsync(dossier, WmsOrderSample.Order(positions: [new WarehouseServicePositionInput(item.Id, 1m, 1m, 0, string.Empty)]));

        (await DeleteHandler().Handle(new DeleteWarehouseOrder(created.OrderId), default)).IsSuccess.Should().BeTrue();
        (await DeleteHandler().Handle(new DeleteWarehouseOrder(created.OrderId), default)).IsSuccess.Should().BeTrue();

        Orders.All.Single().IsDeleted.Should().BeTrue();
        Tasks.All.Should().OnlyContain(task => task.IsDeleted);
        Positions.All.Should().OnlyContain(position => position.IsDeleted);
        Addresses.All.Should().OnlyContain(address => address.IsDeleted);
        Totals.All.Should().OnlyContain(totals => totals.IsDeleted);
    }

    [Fact]
    public async Task Loeschen_nur_vor_der_Planung_R_38()
    {
        var (_, dossier) = SeedDossier();
        var created = await CreateAsync(dossier, WmsOrderSample.Order());
        Tasks.All.Single().RaiseStatus(OrderStatusRules.Ready);

        var result = await DeleteHandler().Handle(new DeleteWarehouseOrder(created.OrderId), default);

        RuleOf(result).Should().Be(OrderRules.NotDeletable);
        Orders.All.Single().IsDeleted.Should().BeFalse();
        (await DeleteHandler().Handle(new DeleteWarehouseOrder(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Lesen -----------------------------------------------------------------------------------

    [Fact]
    public async Task Etappen_liefern_Auftrag_Dossiernummer_und_erste_Lieferadresse_auch_geloeschte()
    {
        var (customer, dossier) = SeedDossier();
        var created = await CreateAsync(dossier, WmsOrderSample.Order(addresses:
        [
            WmsOrderSample.Address(OrderTaskAddressKinds.Loading, "Lager"),
            WmsOrderSample.Address(OrderTaskAddressKinds.Unloading, "Erster Empfang"),
            WmsOrderSample.Address(OrderTaskAddressKinds.Unloading, "Zweiter Empfang"),
        ]));
        var order = await SeedOrderAsync(number: 300_009);
        var deleted = await SeedTaskAsync(order);
        Tasks.Remove(deleted);

        var result = await new GetWarehouseTasksHandler(Store, Dossiers, OrderTestUser.SignedInOnly())
            .Handle(new GetWarehouseTasks([created.TaskId, deleted.Id.Value, Guid.NewGuid()]), default);

        result.Value.Should().HaveCount(2);
        var info = result.Value.Single(row => row.TaskId == created.TaskId);
        info.Should().Be(new WarehouseTaskInfoDto(
            created.TaskId,
            created.OrderId,
            created.OrderNumber,
            1,
            "Auslagerung",
            new DateOnly(2026, 12, 2),
            true,
            OrderStatusRules.Captured,
            "Lagerauftrag Muster",
            "12 m3",
            "Rampe 3 benutzen",
            customer.Id,
            dossier.Id,
            dossier.Number,
            "Erster Empfang",
            false));
        result.Value.Single(row => row.TaskId == deleted.Id.Value).IsDeleted.Should().BeTrue();
        Dossiers.ManyCalls.Should().Be(1);
    }

    [Fact]
    public async Task Koepfe_liefern_die_Dossiernummer()
    {
        var (customer, dossier) = SeedDossier();
        var created = await CreateAsync(dossier, WmsOrderSample.Order());

        var result = await new GetWarehouseOrderHeadsHandler(Store, Dossiers, OrderTestUser.SignedInOnly())
            .Handle(new GetWarehouseOrderHeads([created.OrderId]), default);

        var head = result.Value.Should().ContainSingle().Subject;
        head.DossierNumber.Should().Be(dossier.Number);
        head.CustomerId.Should().Be(customer.Id);
        head.ResponsibleUserId.Should().Be(Anna);
        head.AccountManagerUserId.Should().Be(Beat);
        head.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Etappen_der_Auftraege_im_Zeitraum_mit_Grenze()
    {
        var order = await SeedOrderAsync();
        var inside = await SeedTaskAsync(order, 1, dateFrom: new DateOnly(2026, 12, 1));
        var hidden = await SeedTaskAsync(order, 2, dateFrom: new DateOnly(2026, 12, 2));
        hidden.Update(hidden.ToData() with { ShowInScheduling = false });
        await SeedTaskAsync(order, 3, dateFrom: new DateOnly(2027, 1, 1));
        var handler = new ListWarehouseTaskIdsHandler(Store, OrderTestUser.SignedInOnly());

        var all = await handler.Handle(new ListWarehouseTaskIds([order.Id.Value], new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), false), default);
        var shown = await handler.Handle(new ListWarehouseTaskIds([order.Id.Value], new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), true), default);

        all.Value.Should().Equal(inside.Id.Value, hidden.Id.Value);
        shown.Value.Should().Equal(inside.Id.Value);
        Store.LastLimit.Should().Be(OrderWmsRules.MaxTaskIds);
        new ListWarehouseTaskIdsValidator().Validate(new ListWarehouseTaskIds([order.Id.Value], new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 1), false))
            .IsValid.Should().BeFalse();
        new ListWarehouseTaskIdsValidator().Validate(new ListWarehouseTaskIds(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList(), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1), false))
            .IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Lieferschein_Positionen_nur_Verkauf_und_Miete_Lagermiete_mit_Kennzeichen()
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order);
        var sale = await SeedPositionAsync(order, task, sequence: 1);
        await AddPositionAsync(order, task, 2, groupType: 2, warehouseRent: false);
        var rent = await AddPositionAsync(order, task, 3, groupType: 3, warehouseRent: false);
        var warehouseRent = await AddPositionAsync(order, task, 4, groupType: 3, warehouseRent: true);
        var handler = new ListWarehouseDeliveryPositionsHandler(Store, OrderTestUser.SignedInOnly());

        var result = await handler.Handle(new ListWarehouseDeliveryPositions(task.Id.Value), default);

        result.Value.Select(row => row.PositionId).Should().Equal(sale.Id.Value, rent.Id.Value, warehouseRent.Id.Value);
        result.Value.Select(row => row.IsWarehouseRent).Should().Equal(false, false, true);
        result.Value[0].Room.Should().Be("Küche");
        result.Value[0].OrderTypeNumber.Should().Be(3);
        (await handler.Handle(new ListWarehouseDeliveryPositions(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        Tasks.Remove(task);
        (await handler.Handle(new ListWarehouseDeliveryPositions(task.Id.Value), default)).Value.Should().BeEmpty();
    }

    // ---- Status und Abschluss (WR-59, WR-61) -----------------------------------------------------

    [Fact]
    public async Task Status_steigt_nur_und_eine_geloeschte_Etappe_meldet_Erfolg()
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order, status: OrderStatusRules.Ready);
        var handler = new RaiseWarehouseTaskStatusHandler(Tasks, Store, OrderTestUser.SignedInOnly());

        (await handler.Handle(new RaiseWarehouseTaskStatus(task.Id.Value, OrderStatusRules.WarehouseIssued), default)).IsSuccess.Should().BeTrue();
        task.Status.Should().Be(OrderStatusRules.WarehouseIssued);
        (await handler.Handle(new RaiseWarehouseTaskStatus(task.Id.Value, OrderStatusRules.Ready), default)).IsSuccess.Should().BeTrue();
        task.Status.Should().Be(OrderStatusRules.WarehouseIssued, "der Status sinkt nie");

        Tasks.Remove(task);
        (await handler.Handle(new RaiseWarehouseTaskStatus(task.Id.Value, OrderStatusRules.Dispatched), default)).IsSuccess.Should().BeTrue();
        (await handler.Handle(new RaiseWarehouseTaskStatus(Guid.NewGuid(), OrderStatusRules.Dispatched), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Abschluss_setzt_Verkauf_und_Miete_auch_Lagermiete_auf_30_und_ist_wiederholbar()
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order, status: OrderStatusRules.WarehouseIssued);
        var sale = await SeedPositionAsync(order, task, sequence: 1);
        var service = await AddPositionAsync(order, task, 2, groupType: 2, warehouseRent: false);
        var warehouseRent = await AddPositionAsync(order, task, 3, groupType: 3, warehouseRent: true);
        var handler = new CloseWarehouseTaskPositionsHandler(Tasks, Positions, OrderTestUser.SignedInOnly());

        var first = await handler.Handle(new CloseWarehouseTaskPositions(task.Id.Value), default);
        var second = await handler.Handle(new CloseWarehouseTaskPositions(task.Id.Value), default);

        first.Value.Should().Be(2);
        second.Value.Should().Be(0);
        sale.Status.Should().Be(OrderStatusRules.Reported);
        warehouseRent.Status.Should().Be(OrderStatusRules.Reported, "das Original prüft nur die Gruppenart (usp_WARE_CloseOrderTask.sql)");
        service.Status.Should().Be(OrderStatusRules.Captured);
    }

    private async Task<OrderPosition> AddPositionAsync(OrderEntry order, OrderTask task, int sequence, int groupType, bool warehouseRent)
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(Guid.NewGuid(), "A-" + sequence, "Artikel " + sequence, 1, groupType, warehouseRent, true, false, null),
            new OrderPositionData { Quantity = 1m, UnitPrice = 10m, UnitPriceForeign = 10m });
        await Positions.AddAsync(position);
        return position;
    }
}
