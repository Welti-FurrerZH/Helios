using FluentAssertions;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Order.Tests.Orders;

/// <summary>Kopieren, Verschieben und Löschen (Entwurf 5.8; Vertrag 2.4).</summary>
public sealed class OrderTransferHandlerTests : OrderHandlerTestBase
{
    private CopyOrderHandler CopyHandler(OrderTestUser user) =>
        new(Orders, Tasks, Positions, Addresses, Requirements, Carriers, Totals, Numbers, Guard(user), Customers, Departments, Rates, Items, Pricing, Clock);

    private MoveOrderToDossierHandler MoveHandler(OrderTestUser user) => new(Orders, Dossiers, user);

    private DeleteOrderHandler DeleteHandler(OrderTestUser user) =>
        new(
            Orders,
            Tasks,
            Positions,
            Addresses,
            Requirements,
            Assignments,
            Carriers,
            Claims,
            Totals,
            Dossiers,
            Customers,
            Quotations,
            user,
            NullLogger<DeleteOrderHandler>.Instance);

    private async Task<(OrderEntry Order, OrderTask Task, OrderPosition Position)> SeedFullOrderAsync(Guid? customerId = null, Guid? dossierId = null, Guid? quotationId = null)
    {
        var order = await SeedOrderAsync(customerId, dossierId, quotationId: quotationId);
        var task = await SeedTaskAsync(order, number: 4);
        var position = await SeedPositionAsync(order, task, unitPrice: 80m, quantity: 2m, discountPercent: 15m);
        await Addresses.AddAsync(OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, 1, new OrderTaskAddressData { Kind = 1, City = "Zürich" }));
        await Requirements.AddAsync(OrderTaskRequirement.Create(OrderTaskRequirementId.New(), task.Id, new OrderTaskRequirementData { FunctionId = Guid.NewGuid(), Quantity = 2m }));
        await Assignments.AddAsync(OrderTaskAssignment.Create(
            OrderTaskAssignmentId.New(),
            task.Id,
            new OrderTaskAssignmentData { ResourceKind = 1, ResourceId = Guid.NewGuid(), DateFrom = task.DateFrom, DateTo = task.DateFrom }));
        var carrier = OrderCarrier.Create(OrderCarrierId.New(), order.Id, new OrderCarrierData { SortOrder = 1, CarrierTypeNumber = 2 });
        carrier.AddCalculationLine(OrderCarrierCalculationLineId.New(), new OrderCarrierCalculationLineData { Kind = 1, Description = "Fracht", ExchangeRate = 1m });
        await Carriers.AddAsync(carrier);
        return (order, task, position);
    }

    // -----------------------------------------------------------------------
    // Kopieren
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Kopie_im_selben_Bereich_mit_neuer_Nummer_neuem_Preis_Rabatt_0_und_gerechneten_Betraegen()
    {
        var dossierCustomer = Customers.Add(paymentTermNumber: 10);
        var dossier = Dossiers.Add(dossierCustomer.Id, Zurich);
        var (source, sourceTask, sourcePosition) = await SeedFullOrderAsync(dossierCustomer.Id, dossier.Id, quotationId: Guid.NewGuid());
        Items.Prices[sourcePosition.ItemId] = 90m;

        var result = await CopyHandler(OrderTestUser.Editor()).Handle(new CopyOrder(source.Id.Value, Zurich, null, AsSubOrder: false), default);

        result.IsSuccess.Should().BeTrue();
        var copy = Orders.All.Single(order => order.Id.Value == result.Value);
        copy.Number.Should().Be(300_001, "die erste Nummer des Zählers; die Quelle wurde von Hand angelegt");
        copy.Status.Should().Be(15);
        copy.DossierId.Should().Be(dossier.Id);
        copy.QuotationId.Should().BeNull("die Kopie entstand nicht aus der Offerte");
        copy.ParentOrderId.Should().BeNull();
        copy.Title.Should().Be(source.Title);
        copy.OrderDate.Should().Be(source.OrderDate);
        copy.PaymentTermNumber.Should().Be(10, "Zahlungskondition des Debitors");

        var task = Tasks.All.Single(task => task.OrderId == copy.Id);
        task.Number.Should().Be(sourceTask.Number);
        task.DateFrom.Should().Be(sourceTask.DateFrom);
        task.InsuranceNumber.Should().Be(0);
        task.Status.Should().Be(15);
        Addresses.All.Should().ContainSingle(address => address.TaskId == task.Id).Which.City.Should().Be("Zürich");
        Requirements.All.Should().ContainSingle(requirement => requirement.TaskId == task.Id).Which.Quantity.Should().Be(2m);
        Assignments.All.Should().NotContain(assignment => assignment.TaskId == task.Id, "Zuteilungen werden nicht kopiert");

        var position = Positions.All.Single(position => position.OrderId == copy.Id);
        position.UnitPrice.Should().Be(90m, "Preisfindung am Auftragsdatum (R-27)");
        Items.PriceCalls.Should().Equal((sourcePosition.ItemId, source.OrderDate, (Guid?)null));
        position.DiscountPercent.Should().Be(0m);
        position.Room.Should().BeEmpty();
        position.OrderTypeNumber.Should().Be(0);
        position.NetAmount.Should().Be(180m);
        position.TotalAmount.Should().Be(180m);
        position.ItemName.Should().Be(sourcePosition.ItemName);

        var carrier = Carriers.All.Single(carrier => carrier.OrderId == copy.Id);
        carrier.CarrierTypeNumber.Should().Be(2);
        carrier.CalculationLines.Should().BeEmpty("Kalkulationszeilen bleiben bei der Quelle");

        var totals = Totals.All.Single(row => row.OrderId == copy.Id);
        totals.TotalAmount.Should().Be(180m);
        totals.CalculatedAt.Should().Be(Clock.UtcNow);
    }

    [Fact]
    public async Task Ohne_angeschlossenen_Artikel_bleibt_der_Preis_der_Quelle()
    {
        Items.IsAvailable = false;
        var (source, _, _) = await SeedFullOrderAsync();

        var result = await CopyHandler(OrderTestUser.Editor()).Handle(new CopyOrder(source.Id.Value, Zurich, null, false), default);

        result.IsSuccess.Should().BeTrue();
        Positions.All.Single(position => position.OrderId.Value == result.Value).UnitPrice.Should().Be(80m);
    }

    [Fact]
    public async Task Als_Unterauftrag_ohne_Positionen_mit_der_Quelle_als_Hauptauftrag_und_gewaehlter_Sparte()
    {
        var (source, _, _) = await SeedFullOrderAsync();
        var branch = Guid.NewGuid();

        var result = await CopyHandler(OrderTestUser.Editor()).Handle(new CopyOrder(source.Id.Value, Zurich, branch, AsSubOrder: true), default);

        result.IsSuccess.Should().BeTrue();
        var copy = Orders.All.Single(order => order.Id.Value == result.Value);
        copy.ParentOrderId.Should().Be(source.Id);
        copy.BranchId.Should().Be(branch);
        Positions.All.Should().NotContain(position => position.OrderId == copy.Id);
        Tasks.All.Should().ContainSingle(task => task.OrderId == copy.Id);
    }

    [Fact]
    public async Task Waehrung_und_Preisliste_kommen_vom_Debitor()
    {
        var priceList = Guid.NewGuid();
        var customer = Customers.Add(currencyId: TestCurrencyRates.Eur, priceListId: priceList);
        var (source, _, sourcePosition) = await SeedFullOrderAsync(customer.Id);
        Items.Prices[sourcePosition.ItemId] = 95m;

        var result = await CopyHandler(OrderTestUser.Editor()).Handle(new CopyOrder(source.Id.Value, Zurich, null, false), default);

        result.IsSuccess.Should().BeTrue();
        var copy = Orders.All.Single(order => order.Id.Value == result.Value);
        copy.CurrencyId.Should().Be(TestCurrencyRates.Eur);
        copy.ExchangeRate.Should().Be(0.95m);
        copy.PriceListId.Should().Be(priceList);
        var position = Positions.All.Single(position => position.OrderId == copy.Id);
        position.UnitPriceForeign.Should().Be(100m, "R2(95 / 0.95)");
        position.NetAmountForeign.Should().Be(200m);
        Items.PriceCalls.Single().PriceListId.Should().Be(priceList);
    }

    [Fact]
    public async Task Kopieren_in_einen_anderen_Bereich_wird_vorerst_abgelehnt_C048()
    {
        var (source, _, _) = await SeedFullOrderAsync();

        var result = await CopyHandler(OrderTestUser.Editor()).Handle(new CopyOrder(source.Id.Value, Guid.NewGuid(), null, false), default);

        RuleOf(result).Should().Be("order.copy.other_department_not_supported");
        Numbers.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_gesperrtes_Dossier_verbietet_das_Kopieren()
    {
        var customer = Customers.Add();
        var dossier = Dossiers.Add(customer.Id, Zurich, isActive: false);
        var (source, _, _) = await SeedFullOrderAsync(customer.Id, dossier.Id);

        var result = await CopyHandler(OrderTestUser.Editor()).Handle(new CopyOrder(source.Id.Value, Zurich, null, false), default);

        RuleOf(result).Should().Be("order.order.dossier_locked");
    }

    // -----------------------------------------------------------------------
    // Verschieben
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Verschieben_nimmt_Unterauftraege_aller_Ebenen_mit_und_meldet_ihre_Ids()
    {
        var customer = Customers.Add();
        var from = Dossiers.Add(customer.Id, Zurich);
        var to = Dossiers.Add(customer.Id, Zurich, number: 26_0002);
        var main = await SeedOrderAsync(customer.Id, from.Id);
        var child = await SeedOrderAsync(customer.Id, from.Id, number: 300_002, parentId: main.Id);
        var grandChild = await SeedOrderAsync(customer.Id, from.Id, number: 300_003, parentId: child.Id);
        var other = await SeedOrderAsync(customer.Id, from.Id, number: 300_004);

        var result = await MoveHandler(OrderTestUser.Editor()).Handle(new MoveOrderToDossier(main.Id.Value, to.Id), default);
        var again = await MoveHandler(OrderTestUser.Editor()).Handle(new MoveOrderToDossier(main.Id.Value, to.Id), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo([child.Id.Value, grandChild.Id.Value]);
        main.DossierId.Should().Be(to.Id);
        child.DossierId.Should().Be(to.Id);
        grandChild.DossierId.Should().Be(to.Id);
        other.DossierId.Should().Be(from.Id);
        again.IsSuccess.Should().BeTrue("wiederholbar (S-3)");
        again.Value.Should().BeEquivalentTo(result.Value);
    }

    [Fact]
    public async Task Ein_gesperrtes_oder_unbekanntes_Ziel_lehnt_ab()
    {
        var customer = Customers.Add();
        var closed = Dossiers.Add(customer.Id, Zurich, isOpen: false);
        var order = await SeedOrderAsync(customer.Id);

        var locked = await MoveHandler(OrderTestUser.Editor()).Handle(new MoveOrderToDossier(order.Id.Value, closed.Id), default);
        var unknown = await MoveHandler(OrderTestUser.Editor()).Handle(new MoveOrderToDossier(order.Id.Value, Guid.NewGuid()), default);

        RuleOf(locked).Should().Be("order.order.target_dossier_locked");
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        order.DossierId.Should().BeNull();
    }

    [Fact]
    public async Task Verschieben_ohne_angeschlossenes_Dossier_lehnt_ab()
    {
        Dossiers.IsAvailable = false;
        var order = await SeedOrderAsync();

        var result = await MoveHandler(OrderTestUser.Editor()).Handle(new MoveOrderToDossier(order.Id.Value, Guid.NewGuid()), default);

        RuleOf(result).Should().Be("integration.dossier_directory.unavailable");
    }

    // -----------------------------------------------------------------------
    // Löschen
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Loeschen_entfernt_alle_Unterzeilen_und_meldet_der_Offerte_zuletzt_die_Freigabe()
    {
        var quotation = Guid.NewGuid();
        var (order, task, position) = await SeedFullOrderAsync(quotationId: quotation);
        await Totals.AddAsync(OrderTotals.Create(order.Id));
        await Claims.AddAsync(OrderClaim.Create(OrderClaimId.New(), order.Id, new OrderClaimData { InsuranceReferenceNo = "S-1" }));
        var subOrder = await SeedOrderAsync(number: 300_009, parentId: order.Id);

        var result = await DeleteHandler(OrderTestUser.Editor()).Handle(new DeleteOrder(order.Id.Value, order.Version), default);

        result.IsSuccess.Should().BeTrue();
        order.IsDeleted.Should().BeTrue();
        task.IsDeleted.Should().BeTrue();
        position.IsDeleted.Should().BeTrue();
        Addresses.All.Should().OnlyContain(address => address.IsDeleted);
        Requirements.All.Should().OnlyContain(requirement => requirement.IsDeleted);
        Assignments.All.Should().OnlyContain(assignment => assignment.IsDeleted);
        Carriers.All.Should().OnlyContain(carrier => carrier.IsDeleted);
        Claims.All.Should().OnlyContain(claim => claim.IsDeleted);
        Totals.All.Should().OnlyContain(row => row.IsDeleted);
        subOrder.IsDeleted.Should().BeFalse("Unteraufträge bleiben bestehen (Vertrag 2.4)");
        Quotations.Released.Should().Equal((quotation, order.Id.Value));
    }

    [Fact]
    public async Task Eine_bereitgestellte_Etappe_verhindert_das_Loeschen_R38()
    {
        var order = await SeedOrderAsync();
        await SeedTaskAsync(order, status: 15);
        await SeedTaskAsync(order, number: 2, status: 20);

        var result = await DeleteHandler(OrderTestUser.Editor()).Handle(new DeleteOrder(order.Id.Value, order.Version), default);

        RuleOf(result).Should().Be("order.order.not_deletable");
        order.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Ein_Auftrag_ohne_Etappe_ist_loeschbar_F10()
    {
        var order = await SeedOrderAsync();

        var result = await DeleteHandler(OrderTestUser.Editor()).Handle(new DeleteOrder(order.Id.Value, order.Version), default);

        result.IsSuccess.Should().BeTrue();
        order.IsDeleted.Should().BeTrue();
        Quotations.Released.Should().BeEmpty("der Auftrag trägt keine Offerte");
    }

    [Fact]
    public async Task Ein_schon_geloeschter_Auftrag_meldet_Erfolg_und_wiederholt_die_Freigabe()
    {
        var quotation = Guid.NewGuid();
        var order = await SeedOrderAsync(quotationId: quotation);
        Orders.Remove(order);

        var result = await DeleteHandler(OrderTestUser.Editor()).Handle(new DeleteOrder(order.Id.Value, 99), default);

        result.IsSuccess.Should().BeTrue();
        Quotations.Released.Should().Equal((quotation, order.Id.Value));
    }

    [Fact]
    public async Task Loeschen_verlangt_das_Loeschrecht_und_die_gelesene_Versionsmarke()
    {
        var order = await SeedOrderAsync();

        var forbidden = await DeleteHandler(new OrderTestUser(Helios.Modules.Order.Application.Common.OrderPermissions.Edit))
            .Handle(new DeleteOrder(order.Id.Value, order.Version), default);
        var conflict = await DeleteHandler(OrderTestUser.Editor()).Handle(new DeleteOrder(order.Id.Value, order.Version + 1), default);
        var unknown = await DeleteHandler(OrderTestUser.Editor()).Handle(new DeleteOrder(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        order.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Ein_gesperrter_Kunde_verbietet_das_Loeschen_R34()
    {
        var customer = Customers.Add(isBlocked: true);
        var order = await SeedOrderAsync(customer.Id);

        var result = await DeleteHandler(OrderTestUser.Editor()).Handle(new DeleteOrder(order.Id.Value, order.Version), default);

        RuleOf(result).Should().Be("order.order.customer_blocked");
        order.IsDeleted.Should().BeFalse();
    }
}
