using FluentAssertions;
using Helios.Shared.Domain.Pricing;
using static Helios.Shared.Tests.Domain.Pricing.PricingTestData;

namespace Helios.Shared.Tests.Domain.Pricing;

/// <summary>Vertrag 4.3, RK-12; Testfälle T-22 bis T-27 (Register A-022, C-037).</summary>
public sealed class VatCalculatorTests
{
    [Fact]
    public void T22_WithoutLines_VatIsZero()
    {
        var vat = Vat(Header());

        vat.Lines.Should().BeEmpty();
        vat.VatAmount.Should().Be(0m);
        vat.TotalInclVat.Should().Be(0m);
        vat.VatCodesWithoutRate.Should().BeEmpty();
        vat.LinesWithoutVatCode.Should().Be(0);
    }

    [Fact]
    public void T23_VatPerCode_SumsLineTotalsPerCode()
    {
        var vat = Vat(Header(), T05Service(VatA), T07Sales(VatB), T08Rent(VatA));

        vat.Lines.Should().Equal(
            new VatLine(VatA, 8.1m, 699.74m, 56.68m),
            new VatLine(VatB, 2.6m, 37.05m, 0.96m));
        vat.VatAmount.Should().Be(57.64m);
        vat.TotalInclVat.Should().Be(794.45m, "roh 794.43");
        vat.VatCodesWithoutRate.Should().BeEmpty();
        vat.LinesWithoutVatCode.Should().Be(0);
    }

    [Fact]
    public void T23_VatPerCode_WithoutSwissFrancs_IsNotRoundedToFiveCentimes()
    {
        var vat = Vat(Header(roundTotalsToFiveCentimes: false), T05Service(VatA), T07Sales(VatB), T08Rent(VatA));

        vat.VatAmount.Should().Be(57.64m);
        vat.TotalInclVat.Should().Be(794.43m);
    }

    [Fact]
    public void T24_VatCodeWithoutRate_CountsToTotalAndIsReported()
    {
        var vat = Vat(Header(), T05Service(VatA), T07Sales(VatWithoutRate));

        vat.Lines.Should().Equal(new VatLine(VatA, 8.1m, 598.50m, 48.48m));
        vat.VatAmount.Should().Be(48.48m);
        vat.VatCodesWithoutRate.Should().Equal(VatWithoutRate);
        vat.TotalInclVat.Should().Be(684.05m, "roh 684.03");
    }

    [Fact]
    public void T24_VatCodeMissingFromRates_IsTreatedAsWithoutRate()
    {
        var vat = Vat(Header(), T05Service(VatA), T07Sales(VatUnknown), T08Rent(VatUnknown), Line(PriceLineKind.Sales, 1m, 10m));

        vat.Lines.Should().ContainSingle().Which.VatCodeId.Should().Be(VatA);
        vat.VatCodesWithoutRate.Should().Equal(VatUnknown);
        vat.LinesWithoutVatCode.Should().Be(1);
        vat.TotalInclVat.Should().Be(MoneyRounding.RoundToFiveCentimes(598.50m + 37.05m + 101.24m + 10m + 48.48m));
    }

    [Fact]
    public void T25_FlatRate_DistributesFlatTotalProportionally()
    {
        var header = Header(isFlatRate: true, flatTotal: 1000m, flatTotalForeign: 1000m);

        var vat = Vat(header, LineWithTotal(600m, VatA), LineWithTotal(200m, VatB));

        vat.Lines.Should().Equal(
            new VatLine(VatA, 8.1m, 750.00m, 60.75m),
            new VatLine(VatB, 2.6m, 250.00m, 6.50m));
        vat.VatAmount.Should().Be(67.25m);
        vat.TotalInclVat.Should().Be(1067.25m);
    }

    [Fact]
    public void T26_FlatRate_RoundingRemainderGoesToLargestBaseThenHighestRate()
    {
        var header = Header(isFlatRate: true, flatTotal: 100m, flatTotalForeign: 100m);

        var vat = Vat(header, LineWithTotal(50m, VatA), LineWithTotal(50m, VatB), LineWithTotal(50m, VatC));

        var byCode = vat.Lines.ToDictionary(line => line.VatCodeId);
        byCode[VatA].BaseAmount.Should().Be(33.34m);
        byCode[VatB].BaseAmount.Should().Be(33.33m);
        byCode[VatC].BaseAmount.Should().Be(33.33m);
        byCode[VatA].VatAmount.Should().Be(2.70m);
        byCode[VatB].VatAmount.Should().Be(0.87m);
        byCode[VatC].VatAmount.Should().Be(1.27m);
        vat.Lines.Sum(line => line.BaseAmount).Should().Be(100m);
        vat.VatAmount.Should().Be(4.84m);
        vat.TotalInclVat.Should().Be(104.85m, "roh 104.84");
    }

    [Fact]
    public void T27_FlatRateWithoutLines_HasNoTotalInclVat()
    {
        var vat = Vat(Header(isFlatRate: true, flatTotal: 1000m, flatTotalForeign: 1000m));

        vat.Lines.Should().BeEmpty();
        vat.VatAmount.Should().Be(0m);
        vat.TotalInclVat.Should().BeNull();
    }

    [Fact]
    public void FlatRate_WithNonPositiveLineTotal_HasNoTotalInclVat()
    {
        var header = Header(isFlatRate: true, flatTotal: 1000m, flatTotalForeign: 1000m);

        var vat = Vat(header, LineWithTotal(100m, VatA), LineWithTotal(-100m, VatB));

        vat.Lines.Should().BeEmpty();
        vat.VatAmount.Should().Be(0m);
        vat.TotalInclVat.Should().BeNull();
    }

    [Fact]
    public void FlatRate_RemainderGoesToGroupWithoutVatWhenItHasLargestBase()
    {
        var header = Header(isFlatRate: true, flatTotal: 100m, flatTotalForeign: 100m);

        var vat = Vat(header, LineWithTotal(70m), LineWithTotal(40m, VatA), LineWithTotal(40m, VatB));

        // Anteile roh 46.666…, 26.666…, 26.666…: gerundet 46.67 + 26.67 + 26.67 = 100.01, Rest −0.01 an die Gruppe ohne MwSt.
        vat.Lines.Should().Equal(
            new VatLine(VatA, 8.1m, 26.67m, 2.16m),
            new VatLine(VatB, 2.6m, 26.67m, 0.69m));
        vat.VatAmount.Should().Be(2.85m);
        vat.TotalInclVat.Should().Be(102.85m);
        vat.LinesWithoutVatCode.Should().Be(1);
    }

    [Fact]
    public void FlatRate_RemainderOnEqualBaseAndRate_GoesToSmallerId()
    {
        var smallerId = new Guid("00000000-0000-0000-0000-000000000001");
        var largerId = new Guid("00000000-0000-0000-0000-000000000002");
        var rates = new Dictionary<Guid, decimal?> { [smallerId] = 8.1m, [largerId] = 8.1m, [VatB] = 2.6m };
        var header = Header(isFlatRate: true, flatTotal: 100m, flatTotalForeign: 100m);
        PriceLine[] lines = [LineWithTotal(50m, largerId), LineWithTotal(50m, VatB), LineWithTotal(50m, smallerId)];

        var vat = VatCalculator.Calculate(header, PriceCalculator.Calculate(header, lines, Defaults), lines, rates, Defaults);

        vat.Lines.Should().Equal(
            new VatLine(smallerId, 8.1m, 33.34m, 2.70m),
            new VatLine(largerId, 8.1m, 33.33m, 2.70m),
            new VatLine(VatB, 2.6m, 33.33m, 0.87m));
    }

    [Fact]
    public void FlatRate_WithCodeWithoutRate_ReportsCodeAndGivesItNoVatLine()
    {
        var header = Header(isFlatRate: true, flatTotal: 1000m, flatTotalForeign: 1000m);

        var vat = Vat(header, LineWithTotal(600m, VatA), LineWithTotal(200m, VatWithoutRate));

        vat.Lines.Should().Equal(new VatLine(VatA, 8.1m, 750.00m, 60.75m));
        vat.VatCodesWithoutRate.Should().Equal(VatWithoutRate);
        vat.TotalInclVat.Should().Be(1060.75m);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Calculate_OptionStageSwitch_DecidesWhetherOptionLinesCarryVat(bool optionStagesCountInTotal)
    {
        var options = new PricingOptions(OptionStagesCountInTotal: optionStagesCountInTotal);
        PriceLine[] lines = [LineWithTotal(1000m, VatA), LineWithTotal(250m, VatA, isOptionStage: true), LineWithTotal(50m, isOptionStage: true)];

        var prices = PriceCalculator.Calculate(Header(), lines, options);
        var vat = VatCalculator.Calculate(Header(), prices, lines, Rates, options);

        if (optionStagesCountInTotal)
        {
            vat.Lines.Should().Equal(new VatLine(VatA, 8.1m, 1250m, 101.25m));
            vat.LinesWithoutVatCode.Should().Be(1);
            vat.TotalInclVat.Should().Be(1401.25m);
        }
        else
        {
            vat.Lines.Should().Equal(new VatLine(VatA, 8.1m, 1000m, 81.00m));
            vat.LinesWithoutVatCode.Should().Be(0);
            vat.TotalInclVat.Should().Be(1081.00m);
        }
    }

    [Fact]
    public void Calculate_OrdersVatLinesByRateDescendingThenId()
    {
        var vat = Vat(Header(), LineWithTotal(10m, VatB), LineWithTotal(10m, VatC), LineWithTotal(10m, VatA));

        vat.Lines.Select(line => line.VatCodeId).Should().Equal(VatA, VatC, VatB);
    }

    [Fact]
    public void Calculate_MatchesResultsByKeyIndependentOfOrder()
    {
        PriceLine[] lines = [T05Service(VatA), T07Sales(VatB), T08Rent(VatA)];
        var prices = PriceCalculator.Calculate(Header(), lines, Defaults);

        var vat = VatCalculator.Calculate(Header(), prices, lines.Reverse().ToArray(), Rates, Defaults);

        vat.VatAmount.Should().Be(57.64m);
        vat.TotalInclVat.Should().Be(794.45m);
    }

    [Fact]
    public void Calculate_WithLinesNotMatchingPrices_Throws()
    {
        PriceLine[] lines = [T05Service(VatA), T07Sales(VatB)];
        var prices = PriceCalculator.Calculate(Header(), lines, Defaults);

        var tooFew = () => VatCalculator.Calculate(Header(), prices, [lines[0]], Rates, Defaults);
        var otherLine = () => VatCalculator.Calculate(Header(), prices, [lines[0], T08Rent(VatA)], Rates, Defaults);

        tooFew.Should().Throw<ArgumentException>();
        otherLine.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    public void Property_FlatRateBasesAddUpToFlatTotal(int seed)
    {
        var header = RandomHeader(seed, isFlatRate: true);
        var lines = RandomLines(seed, 50, header.ExchangeRate, withVatGaps: false)
            .Select(line => line with { Quantity = Math.Abs(line.Quantity), UnitPrice = Math.Abs(line.UnitPrice) })
            .ToArray();

        foreach (var options in AllOptions)
        {
            var vat = VatCalculator.Calculate(header, PriceCalculator.Calculate(header, lines, options), lines, Rates, options);

            vat.Lines.Sum(line => line.BaseAmount).Should().Be(header.FlatTotal);
            vat.VatAmount.Should().Be(vat.Lines.Sum(line => line.VatAmount));
        }
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    public void Property_VatBasesPlusLinesWithoutVatEqualLineTotals(int seed)
    {
        var header = RandomHeader(seed);
        var lines = RandomLines(seed, 50, header.ExchangeRate);

        foreach (var options in AllOptions)
        {
            var prices = PriceCalculator.Calculate(header, lines, options);
            var vat = VatCalculator.Calculate(header, prices, lines, Rates, options);

            var withoutVat = lines
                .Zip(prices.Lines, (line, result) => (line, result))
                .Where(pair => options.OptionStagesCountInTotal || !pair.line.IsOptionStage)
                .Where(pair => pair.line.VatCodeId is not { } code || Rates.GetValueOrDefault(code) is null)
                .Sum(pair => pair.result.Home.Total);
            (vat.Lines.Sum(line => line.BaseAmount) + withoutVat).Should().Be(prices.LineTotals.TotalBeforeFiveCentimes);
            vat.TotalInclVat.Should().Be(header.RoundTotalsToFiveCentimes
                ? MoneyRounding.RoundToFiveCentimes(prices.LineTotals.TotalBeforeFiveCentimes + vat.VatAmount)
                : prices.LineTotals.TotalBeforeFiveCentimes + vat.VatAmount);
        }
    }
}
