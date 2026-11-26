using FluentAssertions;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Calculation;

/// <summary>
/// Belegt aus Sicht des Auftrags, dass der gemeinsame Rechenkern (Vertrag 4) die vermuteten Fehler
/// der Auftragsmaske berichtigt (Entwurf Auftrag 4.12: F-01, F-02, F-03). Der Kern wird hier nur
/// aufgerufen, nicht nachgebaut; seine eigenen Tests (T-01 bis T-29) stehen in
/// <c>Helios.Shared.Tests/Domain/Pricing</c>.
/// </summary>
public sealed class OrderPricingCorrectionsTests
{
    private const decimal Rate = 0.9345m;

    private static readonly PricingOptions Options = new();

    private static PriceHeader OrderHeader(decimal exchangeRate = 1m) =>
        new(0m, 0m, 0m, 0m, exchangeRate, RoundTotalsToFiveCentimes: true, IsFlatRate: false, FlatTotal: 0m, FlatTotalForeign: 0m);

    private static PriceLine Line(PriceLineKind kind, decimal quantity, decimal factor, decimal unitPrice, decimal unitPriceForeign, bool isFlatPrice = false, decimal discountPercent = 0m) =>
        new(Guid.NewGuid(), kind, false, quantity, factor, unitPrice, unitPriceForeign, discountPercent, true, isFlatPrice, null);

    [Fact]
    public void F02_RoundingIsCommercialNotToTheEvenDigit()
    {
        // Original: decimal.Round(x × 2, 1) / 2 (M:1378, M:1578) rundet die Mitte zur geraden Ziffer.
        static decimal OriginalFiveCentimes(decimal value) => decimal.Round(value * 2, 1) / 2;

        OriginalFiveCentimes(10.025m).Should().Be(10.00m);
        MoneyRounding.RoundToFiveCentimes(10.025m).Should().Be(10.05m);
        MoneyRounding.RoundToFiveCentimes(10.075m).Should().Be(10.10m);

        // Zeile: Verkauf 0.5 × 20.01 = 10.005 (Vertrag T-09); zur geraden Ziffer wären es 10.00.
        decimal.Round(10.005m, 2).Should().Be(10.00m);
        var line = PriceLineCalculator.Calculate(OrderHeader(), Line(PriceLineKind.Sales, 0.5m, 1m, 20.01m, 20.01m), Options);
        line.Home.Net.Should().Be(10.01m);
    }

    [Fact]
    public void F01_LineIsNotRoundedToFiveCentimes()
    {
        // Miete 1.5 × 2.25 × 33.33, Rabatt 10 (Vertrag T-08): das Zeilentotal bleibt 101.24, nicht 101.25.
        var line = PriceLineCalculator.Calculate(OrderHeader(), Line(PriceLineKind.Rent, 1.5m, 2.25m, 33.33m, 33.33m, discountPercent: 10m), Options);

        line.Home.Net.Should().Be(112.49m);
        line.Home.Total.Should().Be(101.24m);
    }

    [Fact]
    public void F03_ForeignAmountsUseTheSameFactorAsHomeAmounts_WithFlatPrice()
    {
        // Original-Neuberechnung der Fremdwährung (M:1652-1659) nahm den Faktor bei «Pauschalpreis»
        // dazu: 2 × 3.5 × 101.66 = 711.62. Richtig ist wie in Hauswährung ohne Faktor.
        var foreignPrice = CurrencyConversion.ToForeign(95m, Rate);
        var line = PriceLineCalculator.Calculate(OrderHeader(Rate), Line(PriceLineKind.Service, 2m, 3.5m, 95m, foreignPrice, isFlatPrice: true), Options);

        foreignPrice.Should().Be(101.66m);
        line.Home.Net.Should().Be(190.00m);
        line.Foreign.Net.Should().Be(203.32m);
    }

    [Fact]
    public void F03_ForeignAmountsUseTheSameFactorAsHomeAmounts_WithoutFlatPrice()
    {
        // Original-Neuberechnung nahm ohne «Pauschalpreis» keinen Faktor: 2 × 101.66 = 203.32.
        var foreignPrice = CurrencyConversion.ToForeign(95m, Rate);
        var line = PriceLineCalculator.Calculate(OrderHeader(Rate), Line(PriceLineKind.Service, 2m, 3.5m, 95m, foreignPrice), Options);

        line.Home.Net.Should().Be(665.00m);
        line.Foreign.Net.Should().Be(711.62m);
    }

    [Fact]
    public void R09_FactorFromTheDepotWindow_IsTheStoredFactor()
    {
        // 07:00–14:20 = 7.33 Stunden; die Maske des Originals rechnete mit 7.333… (733.33) und
        // speicherte den Faktor 7.33.
        var factor = TaskTimeWindow.DepotHours(new TimeOnly(7, 0), new TimeOnly(14, 20));
        var line = PriceLineCalculator.Calculate(OrderHeader(), Line(PriceLineKind.Service, 1m, factor, 100m, 100m), Options);

        factor.Should().Be(7.33m);
        line.Home.Net.Should().Be(733.00m);
    }
}
