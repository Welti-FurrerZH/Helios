using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class MoneyTests
{
    [Fact]
    public void Chf_CreatesAmountInSwissFrancs()
    {
        var money = Money.Chf(19.90m);

        money.Amount.Should().Be(19.90m);
        money.Currency.Should().Be(Currency.CHF);
    }

    [Fact]
    public void Zero_CreatesEmptyAmount()
    {
        var money = Money.Zero(Currency.EUR);

        money.Amount.Should().Be(0m);
        money.Currency.Should().Be(Currency.EUR);
        money.IsZero.Should().BeTrue();
    }

    [Fact]
    public void Of_WithCurrencyCode_ResolvesCurrency()
    {
        var money = Money.Of(50m, "eur");

        money.Currency.Should().Be(Currency.EUR);
    }

    [Theory]
    [InlineData(1.005, 1.00)]
    [InlineData(1.015, 1.02)]
    [InlineData(2.345, 2.34)]
    [InlineData(2.355, 2.36)]
    public void Constructor_RoundsToTwoDecimalsUsingBankersRounding(decimal input, decimal expected)
    {
        Money.Chf(input).Amount.Should().Be(expected);
    }

    [Theory]
    [InlineData(1.02, 1.00)]
    [InlineData(1.03, 1.05)]
    [InlineData(12.34, 12.35)]
    [InlineData(12.31, 12.30)]
    [InlineData(12.375, 12.40)]
    [InlineData(-1.03, -1.05)]
    public void RoundToNearestFiveRappen_RoundsCorrectly(decimal input, decimal expected)
    {
        Money.Chf(input).RoundToNearestFiveRappen().Amount.Should().Be(expected);
    }

    [Fact]
    public void RoundToNearestFiveRappen_AppliesAfterTwoDecimalRounding()
    {
        // 1.025 wird bereits bei der Erzeugung symmetrisch auf 1.02 gerundet;
        // die 5-Rappen-Rundung arbeitet danach auf diesem Wert weiter.
        Money.Chf(1.025m).Amount.Should().Be(1.02m);
        Money.Chf(1.025m).RoundToNearestFiveRappen().Amount.Should().Be(1.00m);
    }

    [Fact]
    public void Addition_WithSameCurrency_SumsAmounts()
    {
        var result = Money.Chf(10.50m) + Money.Chf(4.50m);

        result.Should().Be(Money.Chf(15m));
    }

    [Fact]
    public void Addition_WithDifferentCurrency_Throws()
    {
        var chf = Money.Chf(10m);
        var eur = Money.Of(10m, Currency.EUR);

        Action act = () => _ = chf + eur;

        act.Should().Throw<CurrencyMismatchException>()
            .Which.Code.Should().Be("helios.domain.currency_mismatch");
    }

    [Fact]
    public void Subtraction_WithSameCurrency_SubtractsAmounts()
    {
        (Money.Chf(10m) - Money.Chf(2.50m)).Amount.Should().Be(7.50m);
    }

    [Fact]
    public void Subtraction_WithDifferentCurrency_Throws()
    {
        var chf = Money.Chf(10m);
        var usd = Money.Of(10m, Currency.USD);

        Action act = () => _ = chf - usd;

        act.Should().Throw<CurrencyMismatchException>();
    }

    [Fact]
    public void Multiplication_WithDecimal_ScalesAmount()
    {
        (Money.Chf(10m) * 3m).Amount.Should().Be(30m);
        (2m * Money.Chf(10m)).Amount.Should().Be(20m);
    }

    [Fact]
    public void Division_WithDecimal_DividesAmount()
    {
        (Money.Chf(10m) / 4m).Amount.Should().Be(2.50m);
    }

    [Fact]
    public void Division_ByZero_Throws()
    {
        var money = Money.Chf(10m);

        Action act = () => _ = money / 0m;

        act.Should().Throw<DivideByZeroException>();
    }

    [Fact]
    public void UnaryMinus_NegatesAmount()
    {
        (-Money.Chf(10m)).Amount.Should().Be(-10m);
    }

    [Fact]
    public void Abs_RemovesSign()
    {
        Money.Chf(-42.50m).Abs().Amount.Should().Be(42.50m);
    }

    [Fact]
    public void Comparison_ComparesAmounts()
    {
        var small = Money.Chf(10m);
        var large = Money.Chf(20m);

        (small < large).Should().BeTrue();
        (large > small).Should().BeTrue();
        (small <= Money.Chf(10m)).Should().BeTrue();
        (large >= Money.Chf(20m)).Should().BeTrue();
        small.CompareTo(large).Should().BeNegative();
    }

    [Fact]
    public void CompareTo_WithDifferentCurrency_Throws()
    {
        var chf = Money.Chf(10m);
        var gbp = Money.Of(10m, Currency.GBP);

        Action act = () => chf.CompareTo(gbp);

        act.Should().Throw<CurrencyMismatchException>();
    }

    [Theory]
    [InlineData(1234.5, "CHF 1'234.50")]
    [InlineData(1000000, "CHF 1'000'000.00")]
    [InlineData(0, "CHF 0.00")]
    [InlineData(-1234.5, "CHF -1'234.50")]
    public void ToString_UsesSwissFormatting(decimal amount, string expected)
    {
        Money.Chf(amount).ToString().Should().Be(expected);
    }

    [Fact]
    public void Equality_IsValueBased()
    {
        Money.Chf(10m).Should().Be(Money.Chf(10m));
        Money.Chf(10m).Should().NotBe(Money.Of(10m, Currency.EUR));
        (Money.Chf(10m) == Money.Chf(10m)).Should().BeTrue();
        Money.Chf(10m).GetHashCode().Should().Be(Money.Chf(10m).GetHashCode());
    }

    [Fact]
    public void Sum_AggregatesAmounts()
    {
        var amounts = new[] { Money.Chf(10m), Money.Chf(20m), Money.Chf(0.50m) };

        Money.Sum(amounts, Currency.CHF).Amount.Should().Be(30.50m);
    }

    [Fact]
    public void Sum_WithEmptySequence_ReturnsZero()
    {
        Money.Sum([], Currency.CHF).Should().Be(Money.Chf(0m));
    }

    [Fact]
    public void SignProperties_ReflectAmount()
    {
        Money.Chf(1m).IsPositive.Should().BeTrue();
        Money.Chf(-1m).IsNegative.Should().BeTrue();
        Money.Chf(0m).IsZero.Should().BeTrue();
    }
}
