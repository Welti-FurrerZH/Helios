using FluentAssertions;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Orders;

/// <summary>Speichern des Kopfs und «Kurs aktualisieren» (Entwurf 5.3; R-07, R-15, R-19, R-22, R-23).</summary>
public sealed class UpdateOrderHandlerTests : OrderHandlerTestBase
{
    private UpdateOrderHandler Handler(OrderTestUser user) =>
        new(Orders, Positions, Guard(user), Customers, Rates, Recalculator);

    private RefreshExchangeRateHandler RefreshHandler(OrderTestUser user) =>
        new(Orders, Positions, Guard(user), Rates, Recalculator);

    [Fact]
    public async Task Speichern_aendert_den_Kopf_ohne_Neuberechnung_wenn_keine_Rechengroesse_aendert()
    {
        var order = await SeedOrderAsync();
        var data = order.ToData() with { Title = "Umzug Basel", CustomerReference = "PO-77", Contact1 = "Frau Muster" };

        var result = await Handler(OrderTestUser.Editor()).Handle(new UpdateOrder(order.Id.Value, order.Version, data), default);

        result.IsSuccess.Should().BeTrue();
        order.Title.Should().Be("Umzug Basel");
        order.CustomerReference.Should().Be("PO-77");
        Orders.Updates.Should().Be(1);
        Recalculator.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var order = await SeedOrderAsync();

        var result = await Handler(OrderTestUser.Reader()).Handle(new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { Title = "x" }), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        order.Title.Should().Be("Umzug Muster");
    }

    [Fact]
    public async Task Eine_andere_Versionsmarke_meldet_einen_Konflikt()
    {
        var order = await SeedOrderAsync();

        var result = await Handler(OrderTestUser.Editor()).Handle(new UpdateOrder(order.Id.Value, order.Version + 1, order.ToData()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task Ein_unbekannter_Auftrag_ist_nicht_gefunden()
    {
        var result = await Handler(OrderTestUser.Editor()).Handle(new UpdateOrder(Guid.NewGuid(), 0, new OrderHeaderData { OrderDate = Today }), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Ein_abgeschlossenes_Dossier_sperrt_das_Speichern_R33()
    {
        var customer = Customers.Add();
        var dossier = Dossiers.Add(customer.Id, Zurich, isOpen: false, closingDate: new DateOnly(2026, 10, 31));
        var order = await SeedOrderAsync(customer.Id, dossier.Id);

        var result = await Handler(OrderTestUser.Editor()).Handle(new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { Title = "x" }), default);

        RuleOf(result).Should().Be("order.order.dossier_locked");
        result.Errors.Single().Message.Should().Contain("31.10.2026");
        order.Title.Should().Be("Umzug Muster");
    }

    [Fact]
    public async Task Ein_gesperrter_Kunde_sperrt_das_Speichern_R34()
    {
        var customer = Customers.Add(isBlocked: true);
        var order = await SeedOrderAsync(customer.Id);

        var result = await Handler(OrderTestUser.Editor()).Handle(new UpdateOrder(order.Id.Value, order.Version, order.ToData()), default);

        RuleOf(result).Should().Be("order.order.customer_blocked");
    }

    [Fact]
    public async Task Ein_neuer_Debitor_muss_bestehen_und_darf_nicht_gesperrt_sein()
    {
        var order = await SeedOrderAsync();
        var blocked = Customers.Add(isBlocked: true);

        var unknown = await Handler(OrderTestUser.Editor()).Handle(new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { CustomerId = Guid.NewGuid() }), default);
        var isBlocked = await Handler(OrderTestUser.Editor()).Handle(new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { CustomerId = blocked.Id }), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Which.PropertyName.Should().Be("Data.CustomerId");
        RuleOf(isBlocked).Should().Be("order.order.customer_blocked");
    }

    [Fact]
    public async Task Neue_Waehrung_liest_den_Kurs_am_Auftragsdatum_bildet_die_Preise_in_Fremdwaehrung_neu_und_rechnet_neu()
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order);
        var position = await SeedPositionAsync(order, task, unitPrice: 100m);

        var result = await Handler(OrderTestUser.Editor()).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { CurrencyId = TestCurrencyRates.Eur }),
            default);

        result.IsSuccess.Should().BeTrue();
        order.CurrencyId.Should().Be(TestCurrencyRates.Eur);
        order.ExchangeRate.Should().Be(0.95m);
        Rates.Calls.Should().Equal((TestCurrencyRates.Eur, Today));
        position.UnitPriceForeign.Should().Be(105.26m, "pf = R2(100 / 0.95) (R-16, R-19)");
        Recalculator.Calls.Should().Equal(order.Id);
    }

    [Fact]
    public async Task Ohne_Fremdwaehrung_ist_der_Kurs_wieder_1_und_der_Preis_in_Fremdwaehrung_gleich_dem_Preis()
    {
        var order = await SeedOrderAsync(currencyId: TestCurrencyRates.Eur, exchangeRate: 0.95m);
        var task = await SeedTaskAsync(order);
        var position = await SeedPositionAsync(order, task, unitPrice: 100m);
        position.Update(position.ToData() with { UnitPriceForeign = 105.26m });

        var result = await Handler(OrderTestUser.Editor()).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { CurrencyId = null }),
            default);

        result.IsSuccess.Should().BeTrue();
        order.ExchangeRate.Should().Be(1m);
        position.UnitPriceForeign.Should().Be(100m);
        Recalculator.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Gesamtrabatt_auf_0_setzt_den_Rabatt_berechtigter_Positionen_auf_0_RK7()
    {
        var order = await SeedOrderAsync(discountPercent: 10m);
        var task = await SeedTaskAsync(order);
        var allowed = await SeedPositionAsync(order, task, discountPercent: 10m);
        var notAllowed = await SeedPositionAsync(order, task, isDiscountAllowed: false, discountPercent: 0m, sequence: 2);

        var result = await Handler(OrderTestUser.Editor()).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { DiscountPercent = 0m }),
            default);

        result.IsSuccess.Should().BeTrue();
        allowed.DiscountPercent.Should().Be(0m);
        notAllowed.DiscountPercent.Should().Be(0m);
        Recalculator.Calls.Should().Equal(order.Id);
    }

    [Fact]
    public async Task Ein_neuer_Gesamtrabatt_rechnet_neu_ohne_die_Zeilenrabatte_anzufassen()
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order);
        var position = await SeedPositionAsync(order, task, discountPercent: 3m);

        var result = await Handler(OrderTestUser.Editor()).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { DiscountPercent = 8m }),
            default);

        result.IsSuccess.Should().BeTrue();
        position.DiscountPercent.Should().Be(3m, "den wirksamen Rabatt setzt erst die Neuberechnung (RK-4)");
        Recalculator.Calls.Should().Equal(order.Id);
    }

    [Fact]
    public async Task Pauschalbetrag_in_Hauswaehrung_ergibt_den_Betrag_in_Fremdwaehrung_R22()
    {
        var order = await SeedOrderAsync(currencyId: TestCurrencyRates.Eur, exchangeRate: 0.95m);

        var result = await Handler(OrderTestUser.Editor()).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { IsFlatRate = true, FlatTotal = 1000m, FlatTotalForeign = 0m }),
            default);

        result.IsSuccess.Should().BeTrue();
        order.FlatTotal.Should().Be(1000m);
        order.FlatTotalForeign.Should().Be(1052.63m, "R2(1000 / 0.95)");
        Recalculator.Calls.Should().ContainSingle("der Pauschal-Modus ändert");
    }

    [Fact]
    public async Task Pauschalbetrag_in_Fremdwaehrung_ergibt_den_Betrag_in_Hauswaehrung_auf_5_Rappen_R23()
    {
        var order = await SeedOrderAsync(currencyId: TestCurrencyRates.Eur, exchangeRate: 0.95m);

        var result = await Handler(OrderTestUser.Editor()).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { IsFlatRate = true, FlatTotal = 0m, FlatTotalForeign = 1001m }, FlatTotalInForeignCurrency: true),
            default);

        result.IsSuccess.Should().BeTrue();
        order.FlatTotalForeign.Should().Be(1001m);
        order.FlatTotal.Should().Be(950.95m, "R5(R2(1001 × 0.95)) = R5(950.95)");
    }

    [Fact]
    public async Task Ohne_Fremdwaehrung_traegt_der_Pauschalbetrag_in_Fremdwaehrung_denselben_Wert()
    {
        var order = await SeedOrderAsync();

        var result = await Handler(OrderTestUser.Editor()).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { IsFlatRate = true, FlatTotal = 750m, FlatTotalForeign = 3m }),
            default);

        result.IsSuccess.Should().BeTrue();
        order.FlatTotalForeign.Should().Be(750m);
    }

    [Fact]
    public async Task Die_Hauswaehrung_als_Waehrung_gilt_als_keine_Fremdwaehrung()
    {
        var order = await SeedOrderAsync();

        var result = await Handler(OrderTestUser.Editor()).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { CurrencyId = TestCurrencyRates.Chf }),
            default);

        result.IsSuccess.Should().BeTrue();
        order.CurrencyId.Should().BeNull();
        order.ExchangeRate.Should().Be(1m);
        Recalculator.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Der_Validator_verlangt_Kunde_und_Auftragsdatum_und_prueft_Laengen()
    {
        var validator = new UpdateOrderValidator();

        var result = validator.Validate(new UpdateOrder(
            Guid.NewGuid(),
            0,
            new OrderHeaderData { Title = new string('x', OrderEntry.TitleMaxLength + 1) }));

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Data.OrderDate", "Data.CustomerId", "Data.Title");
    }

    [Fact]
    public async Task Kurs_aktualisieren_liest_den_Kurs_am_Auftragsdatum_und_rechnet_neu()
    {
        var order = await SeedOrderAsync(currencyId: TestCurrencyRates.Eur, exchangeRate: 0.9m);
        var task = await SeedTaskAsync(order);
        var position = await SeedPositionAsync(order, task, unitPrice: 100m);

        var result = await RefreshHandler(OrderTestUser.Editor()).Handle(new RefreshExchangeRate(order.Id.Value, order.Version), default);

        result.IsSuccess.Should().BeTrue();
        order.ExchangeRate.Should().Be(0.95m);
        position.UnitPriceForeign.Should().Be(105.26m);
        Recalculator.Calls.Should().Equal(order.Id);
    }

    [Fact]
    public async Task Kurs_aktualisieren_ohne_Fremdwaehrung_tut_nichts()
    {
        var order = await SeedOrderAsync();

        var result = await RefreshHandler(OrderTestUser.Editor()).Handle(new RefreshExchangeRate(order.Id.Value, order.Version), default);

        result.IsSuccess.Should().BeTrue();
        Rates.Calls.Should().BeEmpty();
        Recalculator.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Kurs_aktualisieren_im_Pauschal_Modus_behaelt_den_Betrag_in_Hauswaehrung()
    {
        var order = await SeedOrderAsync(currencyId: TestCurrencyRates.Eur, exchangeRate: 0.9m);
        order.Update(order.ToData() with { IsFlatRate = true, FlatTotal = 900m, FlatTotalForeign = 1000m });

        var result = await RefreshHandler(OrderTestUser.Editor()).Handle(new RefreshExchangeRate(order.Id.Value, order.Version), default);

        result.IsSuccess.Should().BeTrue();
        order.FlatTotal.Should().Be(900m);
        order.FlatTotalForeign.Should().Be(947.37m, "R2(900 / 0.95)");
    }
}
