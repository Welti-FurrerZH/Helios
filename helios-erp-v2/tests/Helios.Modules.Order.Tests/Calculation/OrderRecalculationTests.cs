using FluentAssertions;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Calculation;

/// <summary>
/// Neuberechnung des Auftrags über den gemeinsamen Rechenkern (Entwurf Auftrag 4.1 bis 4.4; Vertrag
/// 4.4). Die Zahlen folgen den Pflichtfällen des Vertrags (T-05 bis T-21).
/// </summary>
public sealed class OrderRecalculationTests
{
    private static readonly DateTimeOffset Now = TaskTestClock.Now;

    private readonly TaskWorld _world = new();

    private static OrderPricingTerms Terms(
        decimal discount = 0m,
        decimal discount2 = 0m,
        decimal discount3 = 0m,
        decimal discount4 = 0m,
        Guid? currency = null,
        decimal rate = 1m,
        bool isFlatRate = false,
        decimal flatTotal = 0m) =>
        new(discount, discount2, discount3, discount4, currency, rate, isFlatRate, flatTotal, flatTotal);

    private (OrderEntry Order, OrderTask Task) Order()
    {
        var order = _world.AddOrder();
        return (order, _world.AddTask(order));
    }

    private OrderPosition Position(OrderEntry order, OrderTask task, int groupType, decimal quantity, decimal factor, decimal price, decimal discount = 0m, decimal? priceForeign = null, bool isDiscountAllowed = true) =>
        _world.AddPosition(
            order,
            task,
            TaskWorld.Item(groupType, isDiscountAllowed: isDiscountAllowed),
            new OrderPositionData { Quantity = quantity, Factor = factor, UnitPrice = price, UnitPriceForeign = priceForeign ?? price, DiscountPercent = discount });

    private static PriceCalculation Recalculate(OrderPricingTerms terms, IReadOnlyList<OrderPosition> positions, OrderTotals totals, Func<OrderTaskId, bool>? isOption = null, PricingOptions? options = null, bool chf = true) =>
        OrderRecalculation.Recalculate(terms, chf, positions, isOption ?? (_ => false), totals, options ?? new PricingOptions(), Now);

    [Fact]
    public void T18_Zeilen_und_Summen_mit_5_Rappen_bei_CHF()
    {
        var (order, task) = Order();
        var service = Position(order, task, 2, 2m, 3.5m, 95m, discount: 10m);
        var sales = Position(order, task, 1, 3m, 7m, 12.35m);
        var rent = Position(order, task, 3, 1.5m, 2.25m, 33.33m, discount: 10m);
        var totals = OrderTotals.Create(order.Id);

        Recalculate(Terms(), [service, sales, rent], totals);

        service.TotalAmount.Should().Be(598.50m);
        sales.NetAmount.Should().Be(37.05m);
        rent.NetAmount.Should().Be(112.49m);
        rent.TotalAmount.Should().Be(101.24m);
        totals.NetAmount.Should().Be(814.54m);
        totals.Discount1Amount.Should().Be(77.75m);
        totals.DiscountAmount.Should().Be(77.75m);
        totals.TotalAmount.Should().Be(736.80m);
        totals.CalculatedAt.Should().Be(Now);
    }

    [Fact]
    public void Ohne_CHF_bleibt_die_Summe_ungerundet()
    {
        var (order, task) = Order();
        var sales = Position(order, task, 1, 1m, 0m, 1_234.57m);
        var totals = OrderTotals.Create(order.Id);

        Recalculate(Terms(), [sales], totals, chf: false);

        totals.TotalAmount.Should().Be(1_234.57m);
    }

    [Fact]
    public void T15_Rabattstufen_2_bis_4_kommen_aus_dem_Kopf()
    {
        var (order, task) = Order();
        var allowed = Position(order, task, 1, 1m, 0m, 1_000m);
        var notAllowed = Position(order, task, 1, 1m, 0m, 1_000m, isDiscountAllowed: false);
        var totals = OrderTotals.Create(order.Id);

        Recalculate(Terms(discount: 10m, discount2: 5m, discount3: 2m, discount4: 1m), [allowed, notAllowed], totals);

        allowed.HomeAmounts.Should().Be(new PriceAmounts(1_000m, 100m, 45m, 17.10m, 8.38m, 829.52m));
        notAllowed.HomeAmounts.Should().Be(new PriceAmounts(1_000m, 0m, 50m, 19m, 9.31m, 921.69m));
        totals.Discount2Amount.Should().Be(95m);
        totals.DiscountAmount.Should().Be(100m + 95m + 36.10m + 17.69m);
    }

    [Fact]
    public void R07_Gesamtrabatt_wird_als_Zeilenrabatt_in_jede_berechtigte_Zeile_geschrieben_auch_Gebuehren()
    {
        var (order, task) = Order();
        var sales = Position(order, task, 1, 1m, 0m, 100m, discount: 10m);
        var fee = Position(order, task, 4, 1m, 0m, 200m);
        var totals = OrderTotals.Create(order.Id);

        Recalculate(Terms(discount: 5m), [sales, fee], totals);

        sales.DiscountPercent.Should().Be(5m);
        sales.TotalAmount.Should().Be(95m);
        fee.DiscountPercent.Should().Be(5m);
        fee.TotalAmount.Should().Be(190m);

        Recalculate(Terms(discount: 5m), [sales, fee], totals, options: new PricingOptions(HeaderDiscountAppliesToFees: false));
        fee.TotalAmount.Should().Be(200m);
    }

    [Fact]
    public void T16_Preis_in_Fremdwaehrung_wird_zum_Kurs_gebildet_und_die_Betraege_entstehen_aus_ihm()
    {
        var (order, task) = Order();
        var sales = Position(order, task, 1, 7m, 0m, 100m, discount: 10m);
        var totals = OrderTotals.Create(order.Id);

        Recalculate(Terms(currency: TaskWorld.Currency, rate: 0.9345m), [sales], totals);

        sales.UnitPriceForeign.Should().Be(107.01m);
        sales.ForeignAmounts.Should().Be(new PriceAmounts(749.07m, 74.91m, 0m, 0m, 0m, 674.16m));
        totals.TotalAmountForeign.Should().Be(674.16m);
        totals.TotalAmount.Should().Be(630m);
    }

    [Fact]
    public void R17_Ein_eingegebener_Preis_in_Fremdwaehrung_bleibt_stehen()
    {
        var (order, task) = Order();
        var sales = Position(order, task, 1, 1m, 0m, 46.73m, priceForeign: 50m);
        var totals = OrderTotals.Create(order.Id);

        Recalculate(Terms(currency: TaskWorld.Currency, rate: 0.9345m), [sales], totals);

        sales.UnitPriceForeign.Should().Be(50m);
        sales.TotalAmountForeign.Should().Be(50m);
    }

    [Fact]
    public void R19_Nach_einem_Kurswechsel_werden_alle_Preise_in_Fremdwaehrung_neu_gebildet()
    {
        var (order, task) = Order();
        var sales = Position(order, task, 1, 1m, 0m, 100m, priceForeign: 107.01m);
        var totals = OrderTotals.Create(order.Id);

        Recalculate(Terms(currency: TaskWorld.Currency, rate: 1.0850m), [sales], totals);

        sales.UnitPriceForeign.Should().Be(CurrencyConversion.ToForeign(100m, 1.0850m));
        sales.UnitPriceForeign.Should().Be(92.17m);
    }

    [Fact]
    public void Ohne_Fremdwaehrung_traegt_jede_Position_als_Preis_in_Fremdwaehrung_ihren_Preis()
    {
        var (order, task) = Order();
        var sales = Position(order, task, 1, 1m, 0m, 100m, priceForeign: 107.01m);
        var totals = OrderTotals.Create(order.Id);

        Recalculate(Terms(), [sales], totals);

        sales.UnitPriceForeign.Should().Be(100m);
        sales.TotalAmountForeign.Should().Be(100m);
    }

    [Fact]
    public void Eine_Position_mit_Rechnung_bleibt_wie_sie_ist_und_zaehlt_mit_ihren_Betraegen()
    {
        var (order, task) = Order();
        var invoiced = Position(order, task, 1, 1m, 0m, 100m);
        invoiced.ApplyCalculation(new PriceLineResult(invoiced.Id.Value, 0m, new PriceAmounts(100m, 0m, 0m, 0m, 0m, 100m), new PriceAmounts(100m, 0m, 0m, 0m, 0m, 100m)));
        invoiced.SetInvoice(Guid.NewGuid(), OrderStatusRules.InvoiceCaptured);
        var open = Position(order, task, 1, 1m, 0m, 50m);
        var totals = OrderTotals.Create(order.Id);

        Recalculate(Terms(discount: 10m), [invoiced, open], totals);

        OrderRecalculation.IsInvoiced(invoiced).Should().BeTrue();
        invoiced.DiscountPercent.Should().Be(0m);
        invoiced.TotalAmount.Should().Be(100m);
        open.TotalAmount.Should().Be(45m);
        totals.TotalAmount.Should().Be(145m);
    }

    [Fact]
    public void T20_Optionen_zaehlen_nach_dem_Schalter_und_stehen_immer_getrennt()
    {
        var order = _world.AddOrder();
        var fixedTask = _world.AddTask(order, 1);
        var optionTask = _world.AddTask(order, 2, new OrderTaskData { DateFrom = TaskWorld.TaskDate, IsOption = true });
        var fixedLine = Position(order, fixedTask, 1, 1m, 0m, 1_000m);
        var optionLine = Position(order, optionTask, 1, 1m, 0m, 250m);
        var totals = OrderTotals.Create(order.Id);
        bool IsOption(OrderTaskId id) => id == optionTask.Id;

        var counted = Recalculate(Terms(), [fixedLine, optionLine], totals, IsOption);
        totals.TotalAmount.Should().Be(1_250m);
        counted.OptionTotals.Home.Total.Should().Be(250m);

        var separate = Recalculate(Terms(), [fixedLine, optionLine], totals, IsOption, new PricingOptions(OptionStagesCountInTotal: false));
        totals.TotalAmount.Should().Be(1_000m);
        separate.OptionTotals.Home.Total.Should().Be(250m);
    }

    [Fact]
    public void R14_Ohne_Positionen_sind_alle_Summen_0()
    {
        var order = _world.AddOrder();
        var totals = OrderTotals.Create(order.Id);
        totals.Apply(new PriceTotals(new PriceAmounts(10m, 0m, 0m, 0m, 0m, 10m), new PriceAmounts(10m, 0m, 0m, 0m, 0m, 10m), 10m), Now);

        Recalculate(Terms(), [], totals);

        totals.HomeAmounts.Should().Be(PriceAmounts.Zero);
        totals.ForeignAmounts.Should().Be(PriceAmounts.Zero);
    }

    [Fact]
    public void R21_Im_Pauschal_Modus_speichern_die_Summen_die_Zeilen_und_der_Kern_meldet_den_Pauschalbetrag()
    {
        var (order, task) = Order();
        var sales = Position(order, task, 1, 1m, 0m, 736.79m);
        var totals = OrderTotals.Create(order.Id);

        var prices = Recalculate(Terms(isFlatRate: true, flatTotal: 5_000m), [sales], totals);

        prices.Totals.Home.Total.Should().Be(5_000m);
        prices.Totals.Home.Net.Should().Be(0m);
        totals.TotalAmount.Should().Be(736.80m);
    }

    [Fact]
    public void Summarize_rechnet_keine_Zeile_neu()
    {
        var (order, task) = Order();
        var taken = Position(order, task, 1, 1m, 0m, 100m, discount: 10m);
        taken.ApplyCalculation(new PriceLineResult(taken.Id.Value, 10m, new PriceAmounts(100m, 9.99m, 0m, 0m, 0m, 90.01m), new PriceAmounts(100m, 9.99m, 0m, 0m, 0m, 90.01m)));

        var (_, lines, prices) = OrderRecalculation.Summarize(Terms(), true, [taken], _ => false, new PricingOptions());

        lines.Should().ContainSingle();
        prices.LineTotals.Home.Discount1.Should().Be(9.99m);
        prices.LineTotals.TotalBeforeFiveCentimes.Should().Be(90.01m);
        prices.LineTotals.Home.Total.Should().Be(90.00m);
        taken.TotalAmount.Should().Be(90.01m);
    }
}
