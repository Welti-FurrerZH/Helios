using FluentAssertions;
using Helios.Shared.Domain.Pricing;
using static Helios.Shared.Tests.Domain.Pricing.PricingTestData;

namespace Helios.Shared.Tests.Domain.Pricing;

/// <summary>Vertrag 4.3, RK-2 bis RK-7 und RK-11; Testfälle T-05 bis T-17.</summary>
public sealed class PriceLineCalculatorTests
{
    private static PriceLineResult Calculate(PriceLine line, PriceHeader? header = null, PricingOptions? options = null) =>
        PriceLineCalculator.Calculate(header ?? Header(), line, options ?? Defaults);

    [Fact]
    public void T05_ServiceLine_MultipliesByFactor()
    {
        var line = T05Service();

        var result = Calculate(line);

        PriceLineCalculator.Factor(line).Should().Be(3.5m);
        result.Key.Should().Be(line.Key);
        result.EffectiveDiscountPercent.Should().Be(10m);
        result.Home.Should().Be(new PriceAmounts(665.00m, 66.50m, 0m, 0m, 0m, 598.50m));
        result.Foreign.Should().Be(result.Home, "ohne Fremdwährung tragen die Fremdwährungsfelder dieselben Werte");
    }

    [Fact]
    public void T06_ServiceLineWithFlatPrice_IgnoresFactor()
    {
        var line = Line(PriceLineKind.Service, 2m, 95m, factor: 3.5m, discountPercent: 10m, isFlatPrice: true);

        var result = Calculate(line);

        PriceLineCalculator.Factor(line).Should().Be(1m);
        result.Home.Net.Should().Be(190.00m);
        result.Home.Discount1.Should().Be(19.00m);
        result.Home.Total.Should().Be(171.00m);
    }

    [Fact]
    public void T07_SalesLine_IgnoresFactor()
    {
        var line = T07Sales();

        var result = Calculate(line);

        PriceLineCalculator.Factor(line).Should().Be(1m);
        result.Home.Net.Should().Be(37.05m);
        result.Home.Discount.Should().Be(0m);
        result.Home.Total.Should().Be(37.05m);
    }

    [Fact]
    public void T08_RentLine_RoundsEachLineToTwoDecimals()
    {
        var result = Calculate(T08Rent());

        result.Home.Net.Should().Be(112.49m, "roh 112.48875");
        result.Home.Discount1.Should().Be(11.25m, "roh 11.249");
        result.Home.Total.Should().Be(101.24m);
    }

    [Fact]
    public void T09_LineAtRoundingBoundary_RoundsNetAndDiscountAwayFromZero()
    {
        var result = Calculate(Line(PriceLineKind.Sales, 0.5m, 20.01m, discountPercent: 50m));

        result.Home.Net.Should().Be(10.01m, "roh 10.005");
        result.Home.Discount1.Should().Be(5.01m, "roh 5.005");
        result.Home.Total.Should().Be(5.00m);
        result.Home.Total.Should().Be(result.Home.Net - result.Home.Discount1);
    }

    [Fact]
    public void T10_NegativeQuantity_RoundsAwayFromZero()
    {
        var result = Calculate(Line(PriceLineKind.Sales, -0.5m, 20.01m));

        result.Home.Net.Should().Be(-10.01m);
        result.Home.Total.Should().Be(-10.01m);
    }

    [Fact]
    public void T11_FeeWithLineDiscount_GetsNoDiscount()
    {
        var line = Line(PriceLineKind.Fee, 1m, 200m, discountPercent: 10m);

        foreach (var options in AllOptions)
        {
            var result = Calculate(line, options: options);

            result.EffectiveDiscountPercent.Should().Be(0m);
            result.Home.Total.Should().Be(200.00m);
        }
    }

    [Fact]
    public void T12_FeeWithHeaderDiscount_DependsOnSwitch()
    {
        var line = Line(PriceLineKind.Fee, 1m, 200m);
        var header = Header(discountPercent: 5m);

        var applies = Calculate(line, header, new PricingOptions(HeaderDiscountAppliesToFees: true));
        var notApplies = Calculate(line, header, new PricingOptions(HeaderDiscountAppliesToFees: false));

        applies.EffectiveDiscountPercent.Should().Be(5m);
        applies.Home.Discount1.Should().Be(10.00m);
        applies.Home.Total.Should().Be(190.00m);
        notApplies.EffectiveDiscountPercent.Should().Be(0m);
        notApplies.Home.Total.Should().Be(200.00m);
    }

    [Fact]
    public void T13_LineNotEligibleForDiscount_GetsNoDiscount()
    {
        var line = Line(PriceLineKind.Sales, 1m, 100m, discountPercent: 10m, isDiscountAllowed: false);

        var result = Calculate(line, Header(discountPercent: 5m));

        result.EffectiveDiscountPercent.Should().Be(0m);
        result.Home.Total.Should().Be(100.00m);
    }

    [Fact]
    public void T14_HeaderDiscount_OverridesLineDiscount()
    {
        var line = Line(PriceLineKind.Sales, 1m, 100m, discountPercent: 10m);

        var result = Calculate(line, Header(discountPercent: 5m));

        result.EffectiveDiscountPercent.Should().Be(5m);
        result.Home.Discount1.Should().Be(5.00m);
        result.Home.Total.Should().Be(95.00m);
    }

    [Fact]
    public void T15_DiscountStages_ApplyOnRemainingAmountAlsoForLinesNotEligible()
    {
        var header = Header(discountPercent: 10m, discount2Percent: 5m, discount3Percent: 2m, discount4Percent: 1m);

        var eligible = Calculate(Line(PriceLineKind.Sales, 1m, 1000m), header);
        var notEligible = Calculate(Line(PriceLineKind.Sales, 1m, 1000m, isDiscountAllowed: false), header);

        eligible.Home.Should().Be(new PriceAmounts(1000m, 100.00m, 45.00m, 17.10m, 8.38m, 829.52m), "D4 roh 8.379");
        notEligible.Home.Should().Be(new PriceAmounts(1000m, 0m, 50.00m, 19.00m, 9.31m, 921.69m));
        eligible.Home.Discount.Should().Be(170.48m);
    }

    [Fact]
    public void T16_ForeignAmounts_ComeFromForeignPriceNotFromAmountDividedByRate()
    {
        const decimal rate = 0.9345m;
        var foreignPrice = CurrencyConversion.ToForeign(100m, rate);
        var line = Line(PriceLineKind.Sales, 7m, 100m, discountPercent: 10m, unitPriceForeign: foreignPrice);

        var result = Calculate(line, Header(exchangeRate: rate));

        foreignPrice.Should().Be(107.01m);
        result.Home.Should().Be(new PriceAmounts(700.00m, 70.00m, 0m, 0m, 0m, 630.00m));
        result.Foreign.Net.Should().Be(749.07m);
        result.Foreign.Net.Should().NotBe(CurrencyConversion.ToForeign(700m, rate), "700 / 0.9345 = 749.06");
        result.Foreign.Discount1.Should().Be(74.91m, "roh 74.907");
        result.Foreign.Total.Should().Be(674.16m);
    }

    [Fact]
    public void T17_DiscountPercentAfterHeaderDiscountCleared_ClearsEligibleLines()
    {
        var eligible = Line(PriceLineKind.Sales, 1m, 100m, discountPercent: 5m);
        var notEligible = Line(PriceLineKind.Sales, 1m, 100m, discountPercent: 0m, isDiscountAllowed: false);

        PriceLineCalculator.DiscountPercentAfterHeaderDiscountCleared(eligible).Should().Be(0m);
        PriceLineCalculator.DiscountPercentAfterHeaderDiscountCleared(notEligible).Should().Be(0m);
    }

    [Fact]
    public void T17_DiscountPercentAfterHeaderDiscountCleared_KeepsDiscountOfLineNotEligible()
    {
        var notEligible = Line(PriceLineKind.Sales, 1m, 100m, discountPercent: 7m, isDiscountAllowed: false);

        PriceLineCalculator.DiscountPercentAfterHeaderDiscountCleared(notEligible).Should().Be(7m);
    }

    [Fact]
    public void T17_ClearingHeaderDiscountThenRecalculating_LeavesEligibleLineWithoutDiscount()
    {
        var line = Line(PriceLineKind.Sales, 1m, 100m, discountPercent: 5m);
        var before = Calculate(line, Header(discountPercent: 10m));
        var stored = line with { DiscountPercent = before.EffectiveDiscountPercent };

        var cleared = stored with { DiscountPercent = PriceLineCalculator.DiscountPercentAfterHeaderDiscountCleared(stored) };
        var after = Calculate(cleared, Header(discountPercent: 0m));

        before.EffectiveDiscountPercent.Should().Be(10m);
        after.EffectiveDiscountPercent.Should().Be(0m);
        after.Home.Total.Should().Be(100.00m);
    }

    [Theory]
    [InlineData(PriceLineKind.Service, false, true)]
    [InlineData(PriceLineKind.Rent, false, true)]
    [InlineData(PriceLineKind.WarehouseRent, false, true)]
    [InlineData(PriceLineKind.Service, true, false)]
    [InlineData(PriceLineKind.Rent, true, false)]
    [InlineData(PriceLineKind.WarehouseRent, true, false)]
    [InlineData(PriceLineKind.Sales, false, false)]
    [InlineData(PriceLineKind.Fee, false, false)]
    [InlineData(PriceLineKind.FlatNational, false, false)]
    [InlineData(PriceLineKind.FlatInternational, false, false)]
    [InlineData(PriceLineKind.Other, false, false)]
    public void Factor_CountsOnlyForServiceRentAndWarehouseRentWithoutFlatPrice(PriceLineKind kind, bool isFlatPrice, bool factorCounts)
    {
        var line = Line(kind, 1m, 10m, factor: 2.5m, isFlatPrice: isFlatPrice);
        var expectedFactor = factorCounts ? 2.5m : 1m;

        PriceLineCalculator.Factor(line).Should().Be(expectedFactor);
        Calculate(line).Home.Net.Should().Be(10m * expectedFactor);
    }

    [Fact]
    public void Calculate_WithQuantityZero_ReturnsZeroAmounts()
    {
        var line = Line(PriceLineKind.Service, 0m, 95m, factor: 3.5m, discountPercent: 10m);

        var result = Calculate(line, Header(discount2Percent: 5m, discount3Percent: 2m, discount4Percent: 1m));

        result.Home.Should().Be(PriceAmounts.Zero);
        result.Foreign.Should().Be(PriceAmounts.Zero);
    }

    [Fact]
    public void Calculate_WithFactorZero_ReturnsZeroAmounts()
    {
        var result = Calculate(Line(PriceLineKind.Rent, 4m, 95m, factor: 0m));

        result.Home.Should().Be(PriceAmounts.Zero);
    }

    [Fact]
    public void Calculate_WithDiscountZero_HasNoDiscountAmount()
    {
        var result = Calculate(Line(PriceLineKind.Sales, 3m, 19.95m, discountPercent: 0m));

        result.EffectiveDiscountPercent.Should().Be(0m);
        result.Home.Should().Be(new PriceAmounts(59.85m, 0m, 0m, 0m, 0m, 59.85m));
    }

    [Fact]
    public void Calculate_WithDiscountHundredPercent_LeavesNothingForLaterStages()
    {
        var header = Header(discount2Percent: 5m, discount3Percent: 2m, discount4Percent: 1m);

        var result = Calculate(Line(PriceLineKind.Sales, 3m, 19.95m, discountPercent: 100m), header);

        result.Home.Should().Be(new PriceAmounts(59.85m, 59.85m, 0m, 0m, 0m, 0m));
    }

    [Fact]
    public void Calculate_WithHeaderDiscountHundredPercent_DiscountsWholeNet()
    {
        var result = Calculate(Line(PriceLineKind.Sales, 1m, 123.45m, discountPercent: 10m), Header(discountPercent: 100m));

        result.EffectiveDiscountPercent.Should().Be(100m);
        result.Home.Discount1.Should().Be(123.45m);
        result.Home.Total.Should().Be(0m);
    }

    [Fact]
    public void Calculate_WithNonPositiveStagePercent_SkipsStage()
    {
        var header = Header(discount2Percent: -5m, discount3Percent: 0m, discount4Percent: 10m);

        var result = Calculate(Line(PriceLineKind.Sales, 1m, 100m), header);

        result.Home.Should().Be(new PriceAmounts(100m, 0m, 0m, 0m, 10.00m, 90.00m));
    }

    [Fact]
    public void Calculate_StagesApplyToFeeEvenWhenHeaderDiscountDoesNot()
    {
        var header = Header(discountPercent: 10m, discount2Percent: 5m);

        var result = Calculate(Line(PriceLineKind.Fee, 1m, 100m), header, new PricingOptions(HeaderDiscountAppliesToFees: false));

        result.EffectiveDiscountPercent.Should().Be(0m);
        result.Home.Should().Be(new PriceAmounts(100m, 0m, 5.00m, 0m, 0m, 95.00m));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Calculate_HeaderDiscountSwitch_DoesNotAffectOtherKinds(bool headerDiscountAppliesToFees)
    {
        var options = new PricingOptions(HeaderDiscountAppliesToFees: headerDiscountAppliesToFees);

        foreach (var kind in PriceLineKinds.DisplayOrder.Where(kind => kind != PriceLineKind.Fee))
        {
            var result = Calculate(Line(kind, 1m, 100m, discountPercent: 10m), Header(discountPercent: 5m), options);

            result.EffectiveDiscountPercent.Should().Be(5m);
            result.Home.Total.Should().Be(95.00m);
        }
    }

    [Fact]
    public void EffectiveDiscountPercent_WithoutHeaderDiscount_UsesLineDiscountExceptForFees()
    {
        var header = Header();

        PriceLineCalculator.EffectiveDiscountPercent(header, Line(PriceLineKind.Service, 1m, 1m, discountPercent: 12.5m), Defaults)
            .Should().Be(12.5m);
        PriceLineCalculator.EffectiveDiscountPercent(header, Line(PriceLineKind.Fee, 1m, 1m, discountPercent: 12.5m), Defaults)
            .Should().Be(0m);
        PriceLineCalculator.EffectiveDiscountPercent(header, Line(PriceLineKind.Sales, 1m, 1m, discountPercent: 12.5m, isDiscountAllowed: false), Defaults)
            .Should().Be(0m);
    }

    [Fact]
    public void Calculate_RoundsForeignAmountsAtBoundary()
    {
        var result = Calculate(Line(PriceLineKind.Sales, 1m, 0.10m, unitPriceForeign: 0.125m, discountPercent: 50m), Header(exchangeRate: 0.8m));

        result.Foreign.Net.Should().Be(0.13m, "roh 0.125");
        result.Foreign.Discount1.Should().Be(0.07m, "roh 0.065");
        result.Foreign.Total.Should().Be(0.06m);
    }

    [Fact]
    public void Calculate_WithVerySmallRate_KeepsLargeForeignAmountsExact()
    {
        const decimal rate = 0.000055m;
        var foreignPrice = CurrencyConversion.ToForeign(100m, rate);

        var result = Calculate(Line(PriceLineKind.Sales, 7m, 100m, unitPriceForeign: foreignPrice), Header(exchangeRate: rate));

        foreignPrice.Should().Be(1_818_181.82m);
        result.Home.Total.Should().Be(700.00m);
        result.Foreign.Total.Should().Be(12_727_272.74m);
    }

    [Fact]
    public void Calculate_WithVeryLargeRate_KeepsSmallForeignAmounts()
    {
        const decimal rate = 12_345.6789m;
        var foreignPrice = CurrencyConversion.ToForeign(500m, rate);

        var result = Calculate(Line(PriceLineKind.Sales, 3m, 500m, unitPriceForeign: foreignPrice), Header(exchangeRate: rate));

        foreignPrice.Should().Be(0.04m, "roh 0.0405");
        result.Foreign.Total.Should().Be(0.12m);
        result.Home.Total.Should().Be(1_500.00m);
    }

    [Fact]
    public void Calculate_IgnoresFlatRateModeOfHeader()
    {
        var line = T05Service();

        var normal = Calculate(line);
        var flat = Calculate(line, Header(isFlatRate: true, flatTotal: 5_000m, flatTotalForeign: 5_000m));

        flat.Should().Be(normal);
    }
}
