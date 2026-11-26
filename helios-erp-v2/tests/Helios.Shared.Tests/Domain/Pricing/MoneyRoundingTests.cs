using FluentAssertions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Shared.Tests.Domain.Pricing;

/// <summary>Vertrag 4.3, RK-1: <c>R2</c> und <c>R5</c> kaufmännisch (Register B-007).</summary>
public sealed class MoneyRoundingTests
{
    public static TheoryData<decimal, decimal> T01Cases => new()
    {
        { 10.005m, 10.01m },
        { 10.015m, 10.02m },
        { 10.0049m, 10.00m },
        { -10.005m, -10.01m },
        { 0.125m, 0.13m },
    };

    public static TheoryData<decimal, decimal> T02Cases => new()
    {
        { 10.025m, 10.05m },
        { 10.075m, 10.10m },
        { 1.025m, 1.05m },
        { -10.025m, -10.05m },
    };

    public static TheoryData<decimal, decimal> T03Cases => new()
    {
        { 1234.57m, 1234.55m },
        { 1234.58m, 1234.60m },
        { 0.02m, 0.00m },
        { 0.03m, 0.05m },
        { 736.79m, 736.80m },
    };

    public static TheoryData<decimal, decimal> Round2Boundaries => new()
    {
        { 0m, 0m },
        { 2.675m, 2.68m },
        { 2.665m, 2.67m },
        { 1.005m, 1.01m },
        { -0.005m, -0.01m },
        { 0.0049999m, 0.00m },
        { -0.0049999m, 0.00m },
        { 12.3m, 12.30m },
        { 99_999_999.995m, 100_000_000.00m },
    };

    public static TheoryData<decimal, decimal> FiveCentimeBoundaries => new()
    {
        { 0m, 0m },
        { 0.025m, 0.05m },
        { 0.075m, 0.10m },
        { -0.075m, -0.10m },
        { 10.0249m, 10.00m },
        { 10.0251m, 10.05m },
        { 10.0749m, 10.05m },
        { 10.0750m, 10.10m },
        { 12.375m, 12.40m },
        { 12.325m, 12.35m },
        { -0.02m, 0.00m },
        { -0.03m, -0.05m },
        { 999_999.975m, 1_000_000.00m },
    };

    [Theory]
    [MemberData(nameof(T01Cases))]
    public void T01_Round2_RoundsCommerciallyToTwoDecimals(decimal value, decimal expected) =>
        MoneyRounding.Round2(value).Should().Be(expected);

    [Theory]
    [MemberData(nameof(T02Cases))]
    public void T02_RoundToFiveCentimes_RoundsMidpointsAwayFromZero(decimal value, decimal expected) =>
        MoneyRounding.RoundToFiveCentimes(value).Should().Be(expected);

    [Theory]
    [MemberData(nameof(T03Cases))]
    public void T03_RoundToFiveCentimes_RoundsTwoDecimalAmounts(decimal value, decimal expected) =>
        MoneyRounding.RoundToFiveCentimes(value).Should().Be(expected);

    [Theory]
    [MemberData(nameof(Round2Boundaries))]
    public void Round2_AtBoundaries_RoundsAwayFromZero(decimal value, decimal expected) =>
        MoneyRounding.Round2(value).Should().Be(expected);

    [Theory]
    [MemberData(nameof(FiveCentimeBoundaries))]
    public void RoundToFiveCentimes_AtBoundaries_RoundsAwayFromZero(decimal value, decimal expected) =>
        MoneyRounding.RoundToFiveCentimes(value).Should().Be(expected);

    [Fact]
    public void RoundToFiveCentimes_ForEveryCentValue_ReturnsNearestMultipleOfFiveCentimes()
    {
        for (var cents = -2_000; cents <= 2_000; cents++)
        {
            var value = cents / 100m;

            var rounded = MoneyRounding.RoundToFiveCentimes(value);

            (rounded * 20m % 1m).Should().Be(0m, "{0} muss auf ein Vielfaches von 0.05 fallen", value);
            Math.Abs(rounded - value).Should().BeLessThan(0.025m, "{0} hat zwei Stellen und liegt nie auf der Mitte", value);
            MoneyRounding.RoundToFiveCentimes(rounded).Should().Be(rounded);
        }
    }

    [Fact]
    public void Round2_IsIdempotent()
    {
        for (var thousandths = -3_000; thousandths <= 3_000; thousandths++)
        {
            var rounded = MoneyRounding.Round2(thousandths / 1_000m);

            MoneyRounding.Round2(rounded).Should().Be(rounded);
            Math.Abs(rounded - thousandths / 1_000m).Should().BeLessThanOrEqualTo(0.005m);
        }
    }
}
