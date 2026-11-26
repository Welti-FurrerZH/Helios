using FluentAssertions;
using Helios.Shared.Domain.Pricing;
using static Helios.Shared.Tests.Domain.Pricing.PricingTestData;

namespace Helios.Shared.Tests.Domain.Pricing;

/// <summary>Vertrag 4.3, RK-8 bis RK-10 und RK-13; Testfälle T-18 bis T-22 und T-28.</summary>
public sealed class PriceCalculatorTests
{
    [Fact]
    public void T18_Totals_SumRoundedLinesAndPerKind()
    {
        var calculation = Calculate(Header(), T05Service(), T07Sales(), T08Rent());

        calculation.Totals.Home.Net.Should().Be(814.54m);
        calculation.Totals.Home.Discount1.Should().Be(77.75m);
        calculation.Totals.TotalBeforeFiveCentimes.Should().Be(736.79m);
        calculation.Totals.Home.Total.Should().Be(736.80m);
        calculation.Totals.Foreign.Total.Should().Be(736.79m, "die Fremdwährung wird nie auf 5 Rappen gerundet");
        calculation.LineTotals.Should().Be(calculation.Totals);
        calculation.KindTotals.Select(total => (total.Kind, total.Home.Total)).Should().Equal(
            (PriceLineKind.Service, 598.50m),
            (PriceLineKind.Sales, 37.05m),
            (PriceLineKind.Rent, 101.24m));
    }

    [Fact]
    public void T19_FiveCentimeRounding_OnlyForSwissFrancs()
    {
        var line = Line(PriceLineKind.Sales, 1m, 1234.57m);

        var otherCurrency = Calculate(Header(roundTotalsToFiveCentimes: false), line);
        var swissFrancs = Calculate(Header(roundTotalsToFiveCentimes: true), line);

        otherCurrency.Totals.Home.Total.Should().Be(1234.57m);
        otherCurrency.Totals.TotalBeforeFiveCentimes.Should().Be(1234.57m);
        swissFrancs.Totals.Home.Total.Should().Be(1234.55m);
        swissFrancs.Totals.TotalBeforeFiveCentimes.Should().Be(1234.57m);
        swissFrancs.Totals.Foreign.Total.Should().Be(1234.57m);
    }

    [Fact]
    public void T20_OptionStages_DependOnSwitchAndAreAlwaysShownSeparately()
    {
        PriceLine[] lines = [LineWithTotal(1000m), LineWithTotal(250m, isOptionStage: true)];

        var counting = PriceCalculator.Calculate(Header(), lines, new PricingOptions(OptionStagesCountInTotal: true));
        var notCounting = PriceCalculator.Calculate(Header(), lines, new PricingOptions(OptionStagesCountInTotal: false));

        counting.Totals.Home.Total.Should().Be(1250.00m);
        counting.OptionTotals.Home.Total.Should().Be(250.00m);
        notCounting.Totals.Home.Total.Should().Be(1000.00m);
        notCounting.OptionTotals.Home.Total.Should().Be(250.00m);
        notCounting.Lines.Should().HaveCount(2, "die Zeilen optionaler Etappen werden trotzdem gerechnet");
    }

    [Fact]
    public void T21_FlatRate_ReplacesTotalsButKeepsLineTotals()
    {
        const decimal rate = 0.9345m;
        var flatTotalForeign = PriceCalculator.FlatTotalToForeign(5000m, rate);
        var header = Header(exchangeRate: rate, isFlatRate: true, flatTotal: 5000m, flatTotalForeign: flatTotalForeign);

        var calculation = Calculate(header, T05Service(exchangeRate: rate), T07Sales(exchangeRate: rate), T08Rent(exchangeRate: rate));

        calculation.Totals.Home.Should().Be(new PriceAmounts(0m, 0m, 0m, 0m, 0m, 5000.00m));
        calculation.Totals.Foreign.Should().Be(new PriceAmounts(0m, 0m, 0m, 0m, 0m, 5350.45m));
        calculation.Totals.TotalBeforeFiveCentimes.Should().Be(5000.00m);
        calculation.LineTotals.TotalBeforeFiveCentimes.Should().Be(736.79m);
        calculation.KindTotals.Should().HaveCount(3);
        flatTotalForeign.Should().Be(5350.45m);
        PriceCalculator.FlatTotalFromForeign(5350.45m, rate, true).Should().Be(5000.00m);
        PriceCalculator.FlatTotalFromForeign(1001m, rate, true).Should().Be(935.45m, "roh 935.4345");
        PriceCalculator.FlatTotalFromForeign(1001m, rate, false).Should().Be(935.43m);
    }

    [Fact]
    public void T22_WithoutLines_AllTotalsAreZero()
    {
        var calculation = Calculate(Header());

        var zero = new PriceTotals(PriceAmounts.Zero, PriceAmounts.Zero, 0m);
        calculation.Lines.Should().BeEmpty();
        calculation.Totals.Should().Be(zero);
        calculation.LineTotals.Should().Be(zero);
        calculation.OptionTotals.Should().Be(zero);
        calculation.KindTotals.Should().BeEmpty();
    }

    [Fact]
    public void T28_Summarize_DoesNotRecalculateLines()
    {
        var line = Line(PriceLineKind.Sales, 1m, 100m, discountPercent: 10m);
        var takenOver = new PriceLineResult(
            line.Key,
            10m,
            new PriceAmounts(100.00m, 9.99m, 0m, 0m, 0m, 90.01m),
            new PriceAmounts(100.00m, 9.99m, 0m, 0m, 0m, 90.01m));

        var calculation = PriceCalculator.Summarize(Header(), [(line, takenOver)], Defaults);

        calculation.Totals.Home.Net.Should().Be(100.00m);
        calculation.Totals.Home.Discount1.Should().Be(9.99m);
        calculation.Totals.TotalBeforeFiveCentimes.Should().Be(90.01m);
        calculation.Totals.Home.Total.Should().Be(90.00m);
        calculation.Lines.Should().ContainSingle().Which.Should().BeSameAs(takenOver);
        PriceLineCalculator.Calculate(Header(), line, Defaults).Home.Discount1.Should().Be(10.00m, "neu gerechnet wäre der Rabatt 10.00");
    }

    [Fact]
    public void Summarize_WithoutLines_AllTotalsAreZero()
    {
        var calculation = PriceCalculator.Summarize(Header(), [], Defaults);

        calculation.Lines.Should().BeEmpty();
        calculation.Totals.Should().Be(new PriceTotals(PriceAmounts.Zero, PriceAmounts.Zero, 0m));
        calculation.KindTotals.Should().BeEmpty();
    }

    [Fact]
    public void Summarize_OfCalculatedLines_EqualsCalculate()
    {
        var header = Header(discountPercent: 5m, discount2Percent: 2m);
        PriceLine[] lines = [T05Service(), T07Sales(), T08Rent(), LineWithTotal(99.99m, isOptionStage: true)];

        foreach (var options in AllOptions)
        {
            var calculated = PriceCalculator.Calculate(header, lines, options);
            var pairs = lines.Zip(calculated.Lines, (line, result) => (line, result)).ToArray();

            var summarized = PriceCalculator.Summarize(header, pairs, options);

            summarized.Lines.Should().Equal(calculated.Lines);
            summarized.Totals.Should().Be(calculated.Totals);
            summarized.LineTotals.Should().Be(calculated.LineTotals);
            summarized.OptionTotals.Should().Be(calculated.OptionTotals);
            summarized.KindTotals.Should().Equal(calculated.KindTotals);
        }
    }

    [Fact]
    public void Calculate_FlatRateWithHeaderDiscount_DoesNotDiscountFlatTotal()
    {
        var header = Header(discountPercent: 10m, isFlatRate: true, flatTotal: 1000m, flatTotalForeign: 1000m);

        var calculation = Calculate(header, LineWithTotal(400m), LineWithTotal(600m));

        calculation.Totals.Home.Should().Be(new PriceAmounts(0m, 0m, 0m, 0m, 0m, 1000m));
        calculation.LineTotals.Home.Discount1.Should().Be(100.00m);
        calculation.LineTotals.TotalBeforeFiveCentimes.Should().Be(900.00m);
    }

    [Fact]
    public void Calculate_FlatRateWithoutLines_TotalIsFlatTotal()
    {
        var calculation = Calculate(Header(isFlatRate: true, flatTotal: 1000m, flatTotalForeign: 1070.09m));

        calculation.Totals.Home.Total.Should().Be(1000m);
        calculation.Totals.Foreign.Total.Should().Be(1070.09m);
        calculation.LineTotals.Should().Be(new PriceTotals(PriceAmounts.Zero, PriceAmounts.Zero, 0m));
        calculation.OptionTotals.Should().Be(new PriceTotals(PriceAmounts.Zero, PriceAmounts.Zero, 0m));
    }

    [Fact]
    public void Calculate_FlatRate_KeepsOptionAndKindTotalsOfLines()
    {
        PriceLine[] lines = [T05Service(), LineWithTotal(250.02m, isOptionStage: true)];

        var normal = PriceCalculator.Calculate(Header(), lines, Defaults);
        var flat = PriceCalculator.Calculate(Header(isFlatRate: true, flatTotal: 777m, flatTotalForeign: 777m), lines, Defaults);

        flat.LineTotals.Should().Be(normal.LineTotals);
        flat.OptionTotals.Should().Be(normal.OptionTotals);
        flat.KindTotals.Should().Equal(normal.KindTotals);
        flat.Lines.Should().Equal(normal.Lines);
    }

    [Fact]
    public void Calculate_OptionTotals_FollowSameRoundingAsTotals()
    {
        var calculation = Calculate(Header(), LineWithTotal(1000m), LineWithTotal(250.02m, isOptionStage: true));

        calculation.OptionTotals.TotalBeforeFiveCentimes.Should().Be(250.02m);
        calculation.OptionTotals.Home.Total.Should().Be(250.00m);
        calculation.OptionTotals.Foreign.Total.Should().Be(250.02m);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Calculate_KindTotals_FollowDisplayOrderAndOnlyCountingLines(bool optionStagesCountInTotal)
    {
        PriceLine[] lines =
        [
            Line(PriceLineKind.Other, 1m, 1m),
            Line(PriceLineKind.FlatInternational, 1m, 7m),
            Line(PriceLineKind.Fee, 1m, 4m),
            Line(PriceLineKind.WarehouseRent, 1m, 31m),
            Line(PriceLineKind.Sales, 1m, 10m),
            Line(PriceLineKind.Sales, 2m, 10m),
            Line(PriceLineKind.Service, 1m, 2m, isOptionStage: true),
        ];

        var calculation = PriceCalculator.Calculate(Header(), lines, new PricingOptions(OptionStagesCountInTotal: optionStagesCountInTotal));

        var expectedKinds = optionStagesCountInTotal
            ? new[] { PriceLineKind.Service, PriceLineKind.Sales, PriceLineKind.WarehouseRent, PriceLineKind.Fee, PriceLineKind.FlatInternational, PriceLineKind.Other }
            : new[] { PriceLineKind.Sales, PriceLineKind.WarehouseRent, PriceLineKind.Fee, PriceLineKind.FlatInternational, PriceLineKind.Other };
        calculation.KindTotals.Select(total => total.Kind).Should().Equal(expectedKinds);
        calculation.KindTotals.Single(total => total.Kind == PriceLineKind.Sales).Home.Total.Should().Be(30m);
        calculation.KindTotals.Sum(total => total.Home.Total).Should().Be(calculation.LineTotals.TotalBeforeFiveCentimes);
    }

    [Fact]
    public void Calculate_KindTotals_AreNotRoundedToFiveCentimes()
    {
        var calculation = Calculate(Header(), Line(PriceLineKind.Sales, 1m, 10.01m), Line(PriceLineKind.Fee, 1m, 10.03m));

        calculation.KindTotals.Select(total => total.Home.Total).Should().Equal(10.01m, 10.03m);
        calculation.Totals.Home.Total.Should().Be(20.05m, "roh 20.04");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Calculate_HeaderDiscountSwitch_ChangesOnlyFeeLinesInTotals(bool headerDiscountAppliesToFees)
    {
        PriceLine[] lines = [Line(PriceLineKind.Fee, 1m, 200m), Line(PriceLineKind.Sales, 1m, 100m)];

        var calculation = PriceCalculator.Calculate(
            Header(discountPercent: 5m),
            lines,
            new PricingOptions(HeaderDiscountAppliesToFees: headerDiscountAppliesToFees));

        calculation.Totals.Home.Discount1.Should().Be(headerDiscountAppliesToFees ? 15.00m : 5.00m);
        calculation.Totals.Home.Total.Should().Be(headerDiscountAppliesToFees ? 285.00m : 295.00m);
    }

    [Fact]
    public void Calculate_ReturnsLinesInInputOrderWithTheirKeys()
    {
        PriceLine[] lines = [T08Rent(), T05Service(), T07Sales()];

        var calculation = Calculate(Header(), lines);

        calculation.Lines.Select(result => result.Key).Should().Equal(lines.Select(line => line.Key));
    }

    [Fact]
    public void FlatTotalConversion_TreatsNonPositiveRateAsOne()
    {
        PriceCalculator.FlatTotalToForeign(1234.56m, 0m).Should().Be(1234.56m);
        PriceCalculator.FlatTotalToForeign(1234.56m, -3m).Should().Be(1234.56m);
        PriceCalculator.FlatTotalFromForeign(1234.56m, 0m, false).Should().Be(1234.56m);
        PriceCalculator.FlatTotalFromForeign(1234.56m, 0m, true).Should().Be(1234.55m);
        PriceCalculator.FlatTotalFromForeign(1234.575m, 1m, true).Should().Be(1234.60m, "erst R2 (1234.58), dann R5");
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(4, false)]
    public void Property_SumOfRoundedLinesEqualsTotals(int seed, bool optionStagesCountInTotal)
    {
        var options = new PricingOptions(optionStagesCountInTotal, HeaderDiscountAppliesToFees: seed % 2 == 0);
        var header = RandomHeader(seed);
        var lines = RandomLines(seed, 80, header.ExchangeRate);

        var calculation = PriceCalculator.Calculate(header, lines, options);

        var pairs = lines.Zip(calculation.Lines, (line, result) => (line, result)).ToArray();
        var counting = pairs.Where(pair => optionStagesCountInTotal || !pair.line.IsOptionStage).Select(pair => pair.result).ToArray();
        var optional = pairs.Where(pair => pair.line.IsOptionStage).Select(pair => pair.result).ToArray();

        foreach (var result in calculation.Lines)
        {
            ShouldBeConsistentLine(result.Home);
            ShouldBeConsistentLine(result.Foreign);
        }

        var countingHome = Sum(counting.Select(result => result.Home));
        calculation.LineTotals.TotalBeforeFiveCentimes.Should().Be(countingHome.Total);
        calculation.LineTotals.Home.Should().Be(header.RoundTotalsToFiveCentimes
            ? countingHome with { Total = MoneyRounding.RoundToFiveCentimes(countingHome.Total) }
            : countingHome);
        calculation.LineTotals.Foreign.Should().Be(Sum(counting.Select(result => result.Foreign)));
        calculation.Totals.Should().Be(calculation.LineTotals);
        calculation.OptionTotals.TotalBeforeFiveCentimes.Should().Be(optional.Sum(result => result.Home.Total));
        calculation.OptionTotals.Foreign.Should().Be(Sum(optional.Select(result => result.Foreign)));
        Sum(calculation.KindTotals.Select(total => total.Home)).Should().Be(countingHome);
        Sum(calculation.KindTotals.Select(total => total.Foreign)).Should().Be(calculation.LineTotals.Foreign);
    }

    [Theory]
    [InlineData(11, false)]
    [InlineData(12, false)]
    [InlineData(13, true)]
    [InlineData(14, true)]
    public void Property_OrderOfLinesDoesNotChangeResult(int seed, bool isFlatRate)
    {
        var header = RandomHeader(seed, isFlatRate);
        var lines = RandomLines(seed, 60, header.ExchangeRate);
        var variants = new[] { Shuffle(lines, seed + 100), lines.Reverse().ToArray() };

        foreach (var options in AllOptions)
        {
            var expected = PriceCalculator.Calculate(header, lines, options);
            var expectedVat = VatCalculator.Calculate(header, expected, lines, Rates, options);

            foreach (var variant in variants)
            {
                var actual = PriceCalculator.Calculate(header, variant, options);
                var actualVat = VatCalculator.Calculate(header, actual, variant, Rates, options);

                actual.Totals.Should().Be(expected.Totals);
                actual.LineTotals.Should().Be(expected.LineTotals);
                actual.OptionTotals.Should().Be(expected.OptionTotals);
                actual.KindTotals.Should().Equal(expected.KindTotals);
                actual.Lines.OrderBy(result => result.Key).Should().Equal(expected.Lines.OrderBy(result => result.Key));
                actualVat.Lines.Should().Equal(expectedVat.Lines);
                actualVat.VatAmount.Should().Be(expectedVat.VatAmount);
                actualVat.TotalInclVat.Should().Be(expectedVat.TotalInclVat);
                actualVat.VatCodesWithoutRate.Should().Equal(expectedVat.VatCodesWithoutRate);
                actualVat.LinesWithoutVatCode.Should().Be(expectedVat.LinesWithoutVatCode);
            }
        }
    }

    private static void ShouldBeConsistentLine(PriceAmounts amounts)
    {
        foreach (var value in new[] { amounts.Net, amounts.Discount1, amounts.Discount2, amounts.Discount3, amounts.Discount4, amounts.Total })
        {
            MoneyRounding.Round2(value).Should().Be(value, "jeder Zeilenbetrag hat höchstens zwei Stellen");
        }

        amounts.Total.Should().Be(amounts.Net - amounts.Discount, "T = N − D1 − D2 − D3 − D4");
    }
}
