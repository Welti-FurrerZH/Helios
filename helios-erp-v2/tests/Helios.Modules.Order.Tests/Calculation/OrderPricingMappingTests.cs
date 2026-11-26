using FluentAssertions;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Calculation;

/// <summary>
/// Abbildung des Auftrags auf den gemeinsamen Rechenkern (Entwurf Auftrag 4.13, 8.3; Vertrag 4.4).
/// Der Kern selbst ist in <c>Helios.Shared.Tests</c> belegt (T-01 bis T-29).
/// </summary>
public sealed class OrderPricingMappingTests
{
    [Fact]
    public void Kopf_ohne_Fremdwaehrung_rechnet_mit_Kurs_1_und_traegt_die_Rabattstufen_2_bis_4()
    {
        var world = new TaskWorld();
        var order = world.AddOrder(new OrderHeaderData
        {
            OrderDate = TaskWorld.OrderDate,
            DiscountPercent = 10m,
            Discount2Percent = 5m,
            Discount3Percent = 2m,
            Discount4Percent = 1m,
            IsFlatRate = true,
            FlatTotal = 5_000m,
            FlatTotalForeign = 4_000m,
        });

        var header = OrderPricingMapping.ToPriceHeader(order, homeCurrencyIsChf: true);

        header.Should().Be(new PriceHeader(10m, 5m, 2m, 1m, 1m, RoundTotalsToFiveCentimes: true, IsFlatRate: true, FlatTotal: 5_000m, FlatTotalForeign: 5_000m));
    }

    [Fact]
    public void Kopf_mit_Fremdwaehrung_nimmt_den_gespeicherten_Kurs_und_den_Pauschalbetrag_in_Fremdwaehrung()
    {
        var world = new TaskWorld();
        var order = world.AddOrder(
            new OrderHeaderData { OrderDate = TaskWorld.OrderDate, CurrencyId = TaskWorld.Currency, IsFlatRate = true, FlatTotal = 5_000m, FlatTotalForeign = 5_350.45m },
            exchangeRate: 0.9345m);

        var header = OrderPricingMapping.ToPriceHeader(order, homeCurrencyIsChf: false);

        header.ExchangeRate.Should().Be(0.9345m);
        header.RoundTotalsToFiveCentimes.Should().BeFalse();
        header.FlatTotalForeign.Should().Be(5_350.45m);
    }

    [Fact]
    public void Ein_Kurs_von_0_gilt_als_1()
    {
        var terms = new OrderPricingTerms(0m, 0m, 0m, 0m, TaskWorld.Currency, 0m, false, 0m, 0m);

        terms.EffectiveExchangeRate.Should().Be(1m);
        OrderPricingMapping.ToPriceHeader(terms, true).ExchangeRate.Should().Be(1m);
    }

    [Fact]
    public void Zeile_traegt_Art_Etappe_Faktor_Preise_Rabatt_und_Kennzeichen_der_Position()
    {
        var world = new TaskWorld();
        var order = world.AddOrder();
        var task = world.AddTask(order);
        var vatCode = Guid.NewGuid();
        var position = world.AddPosition(
            order,
            task,
            TaskWorld.Item(3, isDiscountAllowed: false, isFlatPrice: true, isWarehouseRent: true, vatCodeId: vatCode),
            new OrderPositionData { Quantity = 2m, Factor = 3.5m, UnitPrice = 95m, UnitPriceForeign = 101.66m, DiscountPercent = 10m });

        var line = OrderPricingMapping.ToPriceLine(position, isOptionTask: true);

        line.Should().Be(new PriceLine(
            position.Id.Value, PriceLineKind.WarehouseRent, true, 2m, 3.5m, 95m, 101.66m, 10m,
            IsDiscountAllowed: false, IsFlatPrice: true, VatCodeId: vatCode));
    }

    [Theory]
    [InlineData(100, 107.01, true)]    // pf = R2(p / k), R-16
    [InlineData(46.73, 50, true)]      // p = R2(pf × k), R-17
    [InlineData(100, 100, false)]      // Preis aus der Zeit ohne Fremdwährung
    public void Preise_passen_zum_Kurs_wenn_einer_aus_dem_anderen_entsteht(decimal unitPrice, decimal unitPriceForeign, bool fits)
    {
        var terms = new OrderPricingTerms(0m, 0m, 0m, 0m, TaskWorld.Currency, 0.9345m, false, 0m, 0m);

        OrderPricingMapping.FitsExchangeRate(unitPrice, unitPriceForeign, terms).Should().Be(fits);
    }

    [Fact]
    public void Ohne_Fremdwaehrung_passen_nur_gleiche_Preise()
    {
        var terms = new OrderPricingTerms(0m, 0m, 0m, 0m, null, 1m, false, 0m, 0m);

        OrderPricingMapping.FitsExchangeRate(10m, 10m, terms).Should().BeTrue();
        OrderPricingMapping.FitsExchangeRate(10m, 11m, terms).Should().BeFalse();
        OrderPricingMapping.ForeignUnitPrice(12.34m, terms).Should().Be(12.34m);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("chf", true)]
    [InlineData("EUR", false)]
    public void Unbekannte_Hauswaehrung_gilt_wie_in_der_Offerte_als_CHF(string? isoCode, bool isChf)
    {
        var home = isoCode is null ? null : new BaseCurrency(Guid.Empty, isoCode);

        OrderPricingMapping.HomeCurrencyIsChf(home).Should().Be(isChf);
    }

    [Fact]
    public void Gespeicherte_Betraege_gehen_unveraendert_als_Ergebnis_ein()
    {
        var world = new TaskWorld();
        var order = world.AddOrder();
        var task = world.AddTask(order);
        var position = world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { Quantity = 1m, UnitPrice = 100m, UnitPriceForeign = 100m, DiscountPercent = 10m });
        position.ApplyCalculation(new PriceLineResult(position.Id.Value, 10m, new PriceAmounts(100m, 9.99m, 0m, 0m, 0m, 90.01m), new PriceAmounts(100m, 9.99m, 0m, 0m, 0m, 90.01m)));

        var result = OrderPricingMapping.StoredResult(position);

        result.Home.Should().Be(new PriceAmounts(100m, 9.99m, 0m, 0m, 0m, 90.01m));
        result.EffectiveDiscountPercent.Should().Be(10m);
    }
}
