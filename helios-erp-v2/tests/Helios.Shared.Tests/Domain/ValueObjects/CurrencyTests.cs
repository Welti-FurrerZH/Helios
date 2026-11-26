using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class CurrencyTests
{
    [Theory]
    [InlineData("CHF")]
    [InlineData("chf")]
    [InlineData(" EUR ")]
    [InlineData("usd")]
    public void FromCode_WithSupportedCode_ReturnsCurrency(string code)
    {
        var currency = Currency.FromCode(code);

        currency.Code.Should().Be(code.Trim().ToUpperInvariant());
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("CH")]
    [InlineData("CHFF")]
    [InlineData("12F")]
    public void FromCode_WithInvalidFormat_Throws(string code)
    {
        Action act = () => Currency.FromCode(code);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void FromCode_WithUnsupportedCurrency_Throws()
    {
        Action act = () => Currency.FromCode("JPY");

        act.Should().Throw<InvalidValueObjectException>()
            .WithMessage("*JPY*");
    }

    [Fact]
    public void All_ContainsFourSupportedCurrencies()
    {
        Currency.All.Should().HaveCount(4);
        Currency.All.Should().Contain(Currency.CHF);
        Currency.All.Should().Contain(Currency.EUR);
        Currency.All.Should().Contain(Currency.USD);
        Currency.All.Should().Contain(Currency.GBP);
    }

    [Fact]
    public void TryFromCode_WithUnsupportedCurrency_ReturnsFalse()
    {
        Currency.TryFromCode("XXX", out var currency).Should().BeFalse();
        currency.Should().BeNull();
    }

    [Fact]
    public void TryFromCode_WithSupportedCurrency_ReturnsTrue()
    {
        Currency.TryFromCode("chf", out var currency).Should().BeTrue();
        currency.Should().Be(Currency.CHF);
    }

    [Fact]
    public void ToString_ReturnsIsoCode()
    {
        Currency.CHF.ToString().Should().Be("CHF");
    }
}
