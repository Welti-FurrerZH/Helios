using FluentAssertions;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Orders;

/// <summary>Suche, Einzelabruf, Auswahl und Fähigkeiten (Entwurf 8.3; Vertrag 2.4).</summary>
public sealed class OrderQueryHandlerTests : OrderHandlerTestBase
{
    private SearchOrdersHandler SearchHandler(OrderTestUser user) => new(Orders, Tasks, Totals, Dossiers, user);

    private GetOrderHandler GetHandler(OrderTestUser user) => new(Orders, Tasks, Dossiers, Customers, user);

    [Fact]
    public async Task Die_Suche_verlangt_das_Leserecht()
    {
        var result = await SearchHandler(OrderTestUser.SignedInOnly()).Handle(new SearchOrders(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Die_Suche_liefert_Zeilen_mit_Etappen_Summen_und_Dossiernummer_in_je_einem_Zugriff()
    {
        var customer = Customers.Add();
        var dossier = Dossiers.Add(customer.Id, Zurich, number: 26_0815);
        var first = await SeedOrderAsync(customer.Id, dossier.Id);
        await SeedTaskAsync(first, dateFrom: new DateOnly(2026, 12, 10));
        await SeedTaskAsync(first, number: 2, dateFrom: new DateOnly(2026, 12, 2));
        var totals = OrderTotals.Create(first.Id);
        totals.Apply(new PriceTotals(new PriceAmounts(500m, 0m, 0m, 0m, 0m, 500m), new PriceAmounts(500m, 0m, 0m, 0m, 0m, 500m), 500m), Clock.UtcNow);
        await Totals.AddAsync(totals);
        var flat = await SeedOrderAsync(customer.Id, number: 300_002);
        flat.Update(flat.ToData() with { IsFlatRate = true, FlatTotal = 1200m, FlatTotalForeign = 1200m });
        var empty = await SeedOrderAsync(customer.Id, number: 300_003);

        var result = await SearchHandler(OrderTestUser.Reader()).Handle(
            new SearchOrders { Text = "  Umzug  ", StatusNumbers = [15], DossierId = Guid.Empty, Page = 1, PageSize = 500 },
            default);

        result.IsSuccess.Should().BeTrue();
        result.Value.PageSize.Should().Be(200, "höchstens 200 Zeilen je Seite");
        result.Value.TotalCount.Should().Be(3);
        Orders.LastSearch!.Text.Should().Be("Umzug");
        Orders.LastSearch.DossierId.Should().BeNull("eine leere Id schränkt nicht ein");
        Dossiers.ManyCalls.Should().Be(1);

        var rows = result.Value.Items;
        rows.Select(row => row.Number).Should().Equal(300_001, 300_002, 300_003);
        rows[0].TaskCount.Should().Be(2);
        rows[0].FirstTaskDate.Should().Be(new DateOnly(2026, 12, 2));
        rows[0].TotalAmount.Should().Be(500m);
        rows[0].DossierNumber.Should().Be(26_0815);
        rows[1].TotalAmount.Should().Be(1200m, "im Pauschal-Modus gilt der Pauschalbetrag");
        rows[2].TotalAmount.Should().BeNull("ohne Summen");
        rows[2].TaskCount.Should().Be(0);
        rows[2].FirstTaskDate.Should().BeNull();
        rows[2].Id.Should().Be(empty.Id.Value);
    }

    [Fact]
    public async Task Der_Einzelabruf_meldet_Sperrgruende_Bearbeitbarkeit_und_verwiesene_Nummern()
    {
        var customer = Customers.Add(isBlocked: true);
        var dossier = Dossiers.Add(customer.Id, Zurich, isOpen: false, closingDate: new DateOnly(2026, 11, 20));
        var parent = await SeedOrderAsync(customer.Id, dossier.Id, number: 300_010);
        var order = await SeedOrderAsync(customer.Id, dossier.Id, number: 300_011, parentId: parent.Id);
        await SeedTaskAsync(order);

        var result = await GetHandler(OrderTestUser.Editor()).Handle(new GetOrder(order.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.Number.Should().Be(300_011);
        dto.DossierNumber.Should().Be(26_0001);
        dto.DossierClosingDate.Should().Be(new DateOnly(2026, 11, 20));
        dto.ParentOrderNumber.Should().Be(300_010);
        dto.SourceOrderNumber.Should().BeNull();
        dto.TaskCount.Should().Be(1);
        dto.Locks.Select(entry => entry.Code).Should().Equal("dossier_locked", "customer_blocked");
        dto.CanEdit.Should().BeFalse();
        dto.CanDelete.Should().BeFalse();
        dto.Data.Title.Should().Be("Umzug Muster");
        dto.Version.Should().Be(order.Version);
    }

    [Fact]
    public async Task Ohne_Sperre_darf_der_Bearbeiter_aendern_und_loeschen_solange_keine_Etappe_bereitgestellt_ist()
    {
        var order = await SeedOrderAsync();
        await SeedTaskAsync(order);

        var editable = await GetHandler(OrderTestUser.Editor()).Handle(new GetOrder(order.Id.Value), default);
        var reader = await GetHandler(OrderTestUser.Reader()).Handle(new GetOrder(order.Id.Value), default);
        await SeedTaskAsync(order, number: 2, status: 25);
        var dispatched = await GetHandler(OrderTestUser.Editor()).Handle(new GetOrder(order.Id.Value), default);

        editable.Value.Locks.Should().BeEmpty();
        editable.Value.CanEdit.Should().BeTrue();
        editable.Value.CanDelete.Should().BeTrue();
        reader.Value.CanEdit.Should().BeFalse();
        reader.Value.CanDelete.Should().BeFalse();
        dispatched.Value.CanEdit.Should().BeTrue();
        dispatched.Value.CanDelete.Should().BeFalse("R-38");
    }

    [Fact]
    public async Task Ein_geloeschter_Auftrag_ist_im_Einzelabruf_nicht_gefunden_als_Auswahlzeile_aber_lesbar()
    {
        var order = await SeedOrderAsync();
        Orders.Remove(order);

        var get = await GetHandler(OrderTestUser.Editor()).Handle(new GetOrder(order.Id.Value), default);
        var option = await new GetOrderOptionHandler(Orders, OrderTestUser.SignedInOnly()).Handle(new GetOrderOption(order.Id.Value), default);

        get.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        option.IsSuccess.Should().BeTrue();
        option.Value.IsDeleted.Should().BeTrue();
        option.Value.Number.Should().Be(order.Number);
    }

    [Fact]
    public async Task Die_Auswahl_verlangt_nur_eine_Anmeldung()
    {
        await SeedOrderAsync(title: "Umzug Bern");
        await SeedOrderAsync(number: 300_002, title: "Lagerung");

        var result = await new ListOrderOptionsHandler(Orders, OrderTestUser.SignedInOnly()).Handle(new ListOrderOptions("Bern"), default);
        var anonymous = await new ListOrderOptionsHandler(Orders, OrderTestUser.Anonymous()).Handle(new ListOrderOptions(), default);

        result.Value.Items.Should().ContainSingle().Which.Title.Should().Be("Umzug Bern");
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Die_Faehigkeiten_melden_die_angeschlossenen_Ports()
    {
        Dossiers.IsAvailable = false;

        var result = await new GetOrderCapabilitiesHandler(Dossiers, new UnavailableQuotationHandoverSource(), OrderTestUser.SignedInOnly())
            .Handle(new GetOrderCapabilities(), default);
        var connected = await new GetOrderCapabilitiesHandler(new TestDossierDirectory(), Quotations, OrderTestUser.SignedInOnly())
            .Handle(new GetOrderCapabilities(), default);

        result.Value.Should().Be(new OrderCapabilitiesDto(Dossiers: false, Quotations: false));
        connected.Value.Should().Be(new OrderCapabilitiesDto(Dossiers: true, Quotations: true));
    }
}
