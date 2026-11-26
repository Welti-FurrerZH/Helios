using FluentAssertions;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Order.Tests.Orders;

/// <summary>Anlegen eines Auftrags (Entwurf 5.1, 5.2; Vertrag 2.4, 2.7).</summary>
public sealed class CreateOrderHandlerTests : OrderHandlerTestBase
{
    private static readonly Guid PriceList = Guid.Parse("0f0f0000-0000-4000-8000-000000000001");
    private static readonly Guid Address = Guid.Parse("0f0f0000-0000-4000-8000-000000000002");
    private static readonly Guid Branch = Guid.Parse("0f0f0000-0000-4000-8000-000000000003");

    private CreateOrderHandler Handler(OrderTestUser user, IQuotationHandoverSource? quotations = null) =>
        new(
            Orders,
            Tasks,
            Positions,
            Addresses,
            Carriers,
            Totals,
            Numbers,
            Dossiers,
            quotations ?? Quotations,
            Customers,
            Departments,
            Rates,
            Pricing,
            user,
            Clock,
            NullLogger<CreateOrderHandler>.Instance);

    [Fact]
    public async Task Ohne_Aenderungsrecht_wird_abgelehnt_und_keine_Nummer_gezogen()
    {
        Dossiers.IsAvailable = false;
        var customer = Customers.Add();

        var result = await Handler(OrderTestUser.Reader()).Handle(new CreateOrder(CustomerId: customer.Id, DepartmentId: Zurich), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        Orders.All.Should().BeEmpty();
        Numbers.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Dossier_entsteht_der_Auftrag_mit_Kunde_Bereich_Vorgaben_des_Kunden_und_Etappe_1()
    {
        Dossiers.IsAvailable = false;
        var customer = Customers.Add(addressId: Address, currencyId: TestCurrencyRates.Eur, priceListId: PriceList, paymentTermNumber: 30);

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(CustomerId: customer.Id, DepartmentId: Zurich, BranchId: Branch), default);

        result.IsSuccess.Should().BeTrue();
        var order = Orders.All.Should().ContainSingle().Subject;
        order.Id.Value.Should().Be(result.Value);
        order.Number.Should().Be(300_001, "Bereich 3, erste Nummer des Blocks (Entwurf 3.10)");
        Numbers.Calls.Should().Equal(3);
        order.Status.Should().Be(OrderEntry.CapturedStatus);
        order.DepartmentId.Should().Be(Zurich);
        order.BranchId.Should().Be(Branch);
        order.DossierId.Should().BeNull();
        order.QuotationId.Should().BeNull();
        order.QuotationVersion.Should().Be(1);
        order.OrderDate.Should().Be(Today);
        order.CustomerId.Should().Be(customer.Id);
        order.CustomerAddressId.Should().Be(Address);
        order.PriceListId.Should().Be(PriceList);
        order.PaymentTermNumber.Should().Be(30);
        order.CurrencyId.Should().Be(TestCurrencyRates.Eur);
        order.ExchangeRate.Should().Be(0.95m, "Kurs am Auftragsdatum (R-15)");
        Rates.Calls.Should().Equal((TestCurrencyRates.Eur, Today));
        order.ResponsibleUserId.Should().Be(OrderTestUser.AnnaId, "ohne Dossier wird der Benutzer Sachbearbeiter (Annahme)");
        order.ExternalUserId.Should().BeNull();
        order.AccountManagerUserId.Should().BeNull("F-12: keine feste Ersatznummer");

        var task = Tasks.All.Should().ContainSingle().Subject;
        task.OrderId.Should().Be(order.Id);
        task.Number.Should().Be(1);
        task.Status.Should().Be(15);
        task.DateFrom.Should().Be(Today);
        task.ShowInScheduling.Should().BeTrue();
        Totals.All.Should().ContainSingle().Which.OrderId.Should().Be(order.Id);
    }

    [Fact]
    public async Task Die_Hauswaehrung_des_Kunden_ist_keine_Fremdwaehrung()
    {
        Dossiers.IsAvailable = false;
        var customer = Customers.Add(currencyId: TestCurrencyRates.Chf);

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(CustomerId: customer.Id, DepartmentId: Zurich), default);

        result.IsSuccess.Should().BeTrue();
        var order = Orders.All.Single();
        order.CurrencyId.Should().BeNull();
        order.ExchangeRate.Should().Be(1m);
        Rates.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ist_das_Dossier_angeschlossen_ist_das_Dossier_Pflicht()
    {
        var customer = Customers.Add();

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(CustomerId: customer.Id, DepartmentId: Zurich), default);

        RuleOf(result).Should().Be("order.order.dossier_required");
        Orders.All.Should().BeEmpty();
        Numbers.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Mit_Dossier_kommen_Bereich_Sparte_Debitor_Zustaendige_und_Datum_der_Etappe_aus_dem_Dossier()
    {
        var customer = Customers.Add(addressId: Address);
        var consultant = Guid.NewGuid();
        var sales = Guid.NewGuid();
        var responsible = Guid.NewGuid();
        var dossier = Dossiers.Add(
            customer.Id,
            Zurich,
            Branch,
            orderDate: new DateOnly(2026, 12, 15),
            responsibles: new BusinessResponsibles(responsible, consultant, sales));

        var result = await Handler(OrderTestUser.Editor()).Handle(
            new CreateOrder(dossier.Id, CustomerId: Guid.NewGuid(), DepartmentId: Guid.NewGuid()),
            default);

        result.IsSuccess.Should().BeTrue();
        var order = Orders.All.Single();
        order.DossierId.Should().Be(dossier.Id);
        order.DepartmentId.Should().Be(Zurich, "Bereich und Kunde der Anfrage gelten mit Dossier nicht (Vertrag 2.4)");
        order.BranchId.Should().Be(Branch);
        order.CustomerId.Should().Be(customer.Id);
        order.CustomerAddressId.Should().Be(Address);
        order.ResponsibleUserId.Should().Be(responsible);
        order.ExternalUserId.Should().Be(consultant);
        order.AccountManagerUserId.Should().Be(sales);
        Tasks.All.Single().DateFrom.Should().Be(new DateOnly(2026, 12, 15), "Etappe 1 erhält das Bestelldatum des Dossiers");
    }

    [Theory]
    [InlineData(false, true, false, "order.order.dossier_locked")]
    [InlineData(true, false, false, "order.order.dossier_locked")]
    public async Task Ein_gesperrtes_Dossier_lehnt_ab(bool isActive, bool isOpen, bool isDeleted, string rule)
    {
        var customer = Customers.Add();
        var dossier = Dossiers.Add(customer.Id, Zurich, isActive: isActive, isOpen: isOpen, closingDate: new DateOnly(2026, 11, 1), isDeleted: isDeleted);

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(dossier.Id), default);

        RuleOf(result).Should().Be(rule);
        Orders.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_geloeschtes_oder_unbekanntes_Dossier_ist_nicht_gefunden()
    {
        var customer = Customers.Add();
        var deleted = Dossiers.Add(customer.Id, Zurich, isDeleted: true);

        var resultDeleted = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(deleted.Id), default);
        var resultUnknown = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(Guid.NewGuid()), default);

        resultDeleted.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        resultUnknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Ein_Dossier_ohne_angeschlossenes_Dossier_wird_abgelehnt()
    {
        Dossiers.IsAvailable = false;

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(Guid.NewGuid()), default);

        RuleOf(result).Should().Be("integration.dossier_directory.unavailable");
    }

    [Fact]
    public async Task Ein_gesperrter_Kunde_lehnt_ab_R34()
    {
        Dossiers.IsAvailable = false;
        var customer = Customers.Add(isBlocked: true);

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(CustomerId: customer.Id, DepartmentId: Zurich), default);

        RuleOf(result).Should().Be("order.order.customer_blocked");
        Numbers.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_selbst_gewaehlter_inaktiver_Kunde_lehnt_ab()
    {
        Dossiers.IsAvailable = false;
        var customer = Customers.Add(isActive: false);

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(CustomerId: customer.Id, DepartmentId: Zurich), default);

        RuleOf(result).Should().Be("order.order.customer_inactive");
    }

    [Fact]
    public async Task Ohne_angeschlossenen_Kunden_entsteht_der_Auftrag_ohne_Vorgaben_des_Kunden()
    {
        Dossiers.IsAvailable = false;
        Customers.IsAvailable = false;
        var customerId = Guid.NewGuid();

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(CustomerId: customerId, DepartmentId: Zurich), default);

        result.IsSuccess.Should().BeTrue();
        var order = Orders.All.Single();
        order.CustomerId.Should().Be(customerId);
        order.CustomerAddressId.Should().BeNull();
        order.CurrencyId.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Bereichsverzeichnis_laesst_sich_kein_Auftrag_anlegen()
    {
        Dossiers.IsAvailable = false;
        Departments.IsAvailable = false;
        var customer = Customers.Add();

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(CustomerId: customer.Id, DepartmentId: Zurich), default);

        RuleOf(result).Should().Be("integration.department_directory.unavailable");
    }

    [Fact]
    public async Task Ein_unbekannter_Bereich_ist_nicht_gefunden()
    {
        Dossiers.IsAvailable = false;
        var customer = Customers.Add();

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(CustomerId: customer.Id, DepartmentId: Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Ohne_angeschlossene_Offerte_wird_eine_Offerte_abgelehnt()
    {
        var customer = Customers.Add();
        var dossier = Dossiers.Add(customer.Id, Zurich);

        var result = await Handler(OrderTestUser.Editor(), new UnavailableQuotationHandoverSource())
            .Handle(new CreateOrder(dossier.Id, Guid.NewGuid()), default);

        RuleOf(result).Should().Be("integration.quotation_handover.unavailable");
        Orders.All.Should().BeEmpty();
        Numbers.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Aus_der_Offerte_entsteht_eine_Abschrift_mit_unveraenderten_Betraegen_und_der_Nachmeldung_als_letztem_Schritt()
    {
        var customer = Customers.Add();
        var dossier = Dossiers.Add(customer.Id, Guid.NewGuid(), responsibles: new BusinessResponsibles(Guid.NewGuid(), null, null));
        var handover = QuotationSamples.Handover(Zurich, Branch);
        Quotations.Handovers[handover.QuotationId] = handover;

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(dossier.Id, handover.QuotationId), default);

        result.IsSuccess.Should().BeTrue();
        var order = Orders.All.Single();
        order.QuotationId.Should().Be(handover.QuotationId);
        order.QuotationVersion.Should().Be(3);
        order.DossierId.Should().Be(dossier.Id);
        order.DepartmentId.Should().Be(Zurich, "Bereich und Sparte aus der Offerte (P/usp_ORDE_CopyQuotationToOrder.sql:383-384)");
        order.BranchId.Should().Be(Branch);
        order.CustomerId.Should().Be(customer.Id, "Debitor ist der Kunde des Dossiers (Vertrag 2.7)");
        order.CustomerAddressId.Should().Be(handover.CustomerAddressId);
        order.ResponsibleUserId.Should().Be(handover.ResponsibleUserId, "die Zuständigen der Offerte (K-5)");
        order.OrderDate.Should().Be(Today, "Tag der Umwandlung");
        order.Title.Should().Be("Umzug nach Basel");
        order.Language.Should().Be("fr");
        order.CurrencyId.Should().Be(TestCurrencyRates.Eur);
        order.ExchangeRate.Should().Be(0.9345m, "der Kurs der Offerte wird übernommen, nicht neu gelesen");
        Rates.Calls.Should().BeEmpty();
        order.DiscountPercent.Should().Be(5m);
        order.TextIntroduction.Should().Contain("Einleitung");

        var tasks = Tasks.All.OrderBy(task => task.Number).ToList();
        tasks.Select(task => task.Number).Should().Equal(1, 2);
        tasks[0].DateFrom.Should().Be(new DateOnly(2026, 12, 3));
        tasks[0].DepotTimeFrom.Should().BeNull("Depot-Zeiten leer (Vertrag 2.7)");
        tasks[0].CustomerTimeFrom.Should().Be(new TimeOnly(8, 0));
        tasks[0].ShowInScheduling.Should().BeTrue();
        tasks[1].IsOption.Should().BeTrue();
        tasks[1].DateFrom.Should().Be(Today, "ohne Datum gilt das Auftragsdatum (Vertrag 2.7, Annahme)");

        var addresses = Addresses.All.Where(address => address.TaskId == tasks[0].Id).OrderBy(address => address.SortOrder).ToList();
        addresses.Select(address => address.City).Should().Equal("Zürich", "Basel");
        addresses.Should().OnlyContain(address => !address.PrintOnMaterialSlip);

        var positions = Positions.All.OrderBy(position => position.TaskId == tasks[0].Id ? 0 : 1).ThenBy(position => position.Sequence).ToList();
        positions.Should().HaveCount(3);
        positions[0].ItemName.Should().Be("Umzugsmitarbeiter", "Momentaufnahme der Offerte (Vertrag 2.7)");
        positions[0].NetAmount.Should().Be(665.00m);
        positions[0].Discount1Amount.Should().Be(66.53m, "Beträge unverändert, auch wenn der Rechenkern anders runden würde");
        positions[0].TotalAmount.Should().Be(598.47m);
        positions[0].TotalAmountForeign.Should().Be(640.42m);
        positions[0].Status.Should().Be(15);

        var totals = Totals.All.Single();
        totals.TotalAmount.Should().Be(740.05m, "Summe der übernommenen Zeilen 598.47 + 121.56 + 20.00 = 740.03, auf 5 Rappen");
        totals.NetAmount.Should().Be(813.00m);

        var carrier = Carriers.All.Single();
        carrier.CalculationLines.Should().ContainSingle().Which.Description.Should().Be("Seefracht");

        Quotations.Marked.Should().Equal((handover.QuotationId, order.Id.Value));
    }

    [Fact]
    public async Task Ohne_Dossier_gilt_der_gewaehlte_Kunde_sonst_der_Kunde_der_Offerte()
    {
        Dossiers.IsAvailable = false;
        var handover = QuotationSamples.Handover(Zurich, null) with { CustomerId = Guid.NewGuid() };
        Quotations.Handovers[handover.QuotationId] = handover;
        Customers.IsAvailable = false;

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(QuotationId: handover.QuotationId), default);

        result.IsSuccess.Should().BeTrue();
        Orders.All.Single().CustomerId.Should().Be(handover.CustomerId);
    }

    [Fact]
    public async Task Scheitert_die_Nachmeldung_gilt_der_Auftrag_trotzdem_S2()
    {
        var customer = Customers.Add();
        var dossier = Dossiers.Add(customer.Id, Zurich);
        var handover = QuotationSamples.Handover(Zurich, null);
        Quotations.Handovers[handover.QuotationId] = handover;
        Quotations.FailMessages = true;

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(dossier.Id, handover.QuotationId), default);

        result.IsSuccess.Should().BeTrue();
        Orders.All.Should().ContainSingle();
        Quotations.Marked.Should().ContainSingle();
    }

    [Fact]
    public async Task Eine_unbekannte_Offerte_lehnt_mit_dem_Fehler_der_Offerte_ab()
    {
        var customer = Customers.Add();
        var dossier = Dossiers.Add(customer.Id, Zurich);

        var result = await Handler(OrderTestUser.Editor()).Handle(new CreateOrder(dossier.Id, Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        Orders.All.Should().BeEmpty();
        Quotations.Marked.Should().BeEmpty();
    }

    [Fact]
    public void Ohne_Dossier_und_Offerte_verlangt_der_Validator_Kunde_und_Bereich()
    {
        var validator = new CreateOrderValidator();

        var empty = validator.Validate(new CreateOrder());
        var withDossier = validator.Validate(new CreateOrder(Guid.NewGuid()));

        empty.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(nameof(CreateOrder.CustomerId), nameof(CreateOrder.DepartmentId));
        withDossier.IsValid.Should().BeTrue();
    }
}
