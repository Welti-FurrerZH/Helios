using FluentAssertions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Shared.Tests.Domain.Pricing;

/// <summary>Vertrag 4.3, RK-11: voller Kurs, 0 oder kleiner gilt als 1 (Register A-047).</summary>
public sealed class CurrencyConversionTests
{
    public static TheoryData<decimal, decimal> EffectiveRateCases => new()
    {
        { 1m, 1m },
        { 0m, 1m },
        { -1m, 1m },
        { -0.0001m, 1m },
        { 0.9345m, 0.9345m },
        { 0.0000001m, 0.0000001m },
        { 125_000m, 125_000m },
    };

    public static TheoryData<decimal, decimal, decimal> ToForeignCases => new()
    {
        // Betrag, Kurs, erwartet
        { 123.45m, 1m, 123.45m },
        { 10.005m, 1m, 10.01m },
        { 10.01m, 2m, 5.01m },          // roh 5.005
        { 100m, 0.000055m, 1_818_181.82m }, // sehr kleiner Kurs, roh 1'818'181.8181…
        { 100m, 0.0000001m, 1_000_000_000.00m },
        { 100m, 12_345.6789m, 0.01m },  // sehr grosser Kurs, roh 0.0081
        { 100m, 1_000_000m, 0.00m },    // roh 0.0001
        { -100m, 0.9345m, -107.01m },
        { 0m, 0.9345m, 0m },
    };

    public static TheoryData<decimal, decimal, decimal> ToHomeCases => new()
    {
        { 123.45m, 1m, 123.45m },
        { 1_818_181.82m, 0.000055m, 100.00m },  // roh 100.0000001
        { 0.01m, 12_345.6789m, 123.46m },       // roh 123.456789
        { 0.01m, 1_000_000m, 10_000.00m },
        { 2.005m, 1m, 2.01m },
        { 107.01m, 0m, 107.01m },
        { 107.01m, -2m, 107.01m },
    };

    [Fact]
    public void T04_ToForeignAndToHome_UseFullRateAndTreatNonPositiveRateAsOne()
    {
        CurrencyConversion.ToForeign(100m, 0.9345m).Should().Be(107.01m);
        CurrencyConversion.ToForeign(100m, 0m).Should().Be(100.00m);
        CurrencyConversion.ToForeign(100m, -1m).Should().Be(100.00m);
        CurrencyConversion.ToHome(107.01m, 0.9345m).Should().Be(100.00m);
    }

    [Theory]
    [MemberData(nameof(EffectiveRateCases))]
    public void EffectiveRate_ReturnsRateOrOne(decimal rate, decimal expected) =>
        CurrencyConversion.EffectiveRate(rate).Should().Be(expected);

    [Theory]
    [MemberData(nameof(ToForeignCases))]
    public void ToForeign_DividesByRateAndRoundsToTwoDecimals(decimal homeAmount, decimal rate, decimal expected) =>
        CurrencyConversion.ToForeign(homeAmount, rate).Should().Be(expected);

    [Theory]
    [MemberData(nameof(ToHomeCases))]
    public void ToHome_MultipliesByRateAndRoundsToTwoDecimals(decimal foreignAmount, decimal rate, decimal expected) =>
        CurrencyConversion.ToHome(foreignAmount, rate).Should().Be(expected);

    [Fact]
    public void ToForeign_WithRateOne_KeepsTwoDecimalAmounts()
    {
        for (var cents = -1_000; cents <= 1_000; cents += 7)
        {
            var amount = cents / 100m;

            CurrencyConversion.ToForeign(amount, 1m).Should().Be(amount);
            CurrencyConversion.ToHome(amount, 1m).Should().Be(amount);
        }
    }
}
