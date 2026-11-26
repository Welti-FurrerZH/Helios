using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class PercentageTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(8.1)]
    [InlineData(100)]
    public void Create_WithValidValue_Succeeds(decimal value)
    {
        Percentage.Create(value).Value.Should().Be(value);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(100.01)]
    [InlineData(1000)]
    public void Create_WithInvalidValue_Throws(decimal value)
    {
        Action act = () => Percentage.Create(value);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void AsFraction_DividesByHundred()
    {
        Percentage.Create(8.1m).AsFraction.Should().Be(0.081m);
    }

    [Fact]
    public void FromFraction_MultipliesByHundred()
    {
        Percentage.FromFraction(0.25m).Value.Should().Be(25m);
    }

    [Fact]
    public void ApplyTo_CalculatesShareOfAmount()
    {
        Percentage.SwissVatStandard.ApplyTo(Money.Chf(100m)).Should().Be(Money.Chf(8.10m));
    }

    [Fact]
    public void ApplyTo_RoundsToTwoDecimals()
    {
        Percentage.Create(10m).ApplyTo(Money.Chf(1234.56m)).Amount.Should().Be(123.46m);
    }

    [Fact]
    public void AddTo_ProducesGrossAmount()
    {
        Percentage.SwissVatStandard.AddTo(Money.Chf(1000m)).Amount.Should().Be(1081m);
    }

    [Fact]
    public void SubtractFrom_ProducesDiscountedAmount()
    {
        Percentage.Create(10m).SubtractFrom(Money.Chf(250m)).Amount.Should().Be(225m);
    }

    [Fact]
    public void Of_CalculatesShare()
    {
        Percentage.Of(25m, 200m).Value.Should().Be(12.5m);
    }

    [Fact]
    public void Of_WithZeroTotal_Throws()
    {
        Action act = () => Percentage.Of(1m, 0m);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void SwissVatRates_HaveExpectedValues()
    {
        Percentage.SwissVatStandard.Value.Should().Be(8.1m);
        Percentage.SwissVatReduced.Value.Should().Be(2.6m);
        Percentage.SwissVatAccommodation.Value.Should().Be(3.8m);
    }

    [Fact]
    public void CompareTo_OrdersByValue()
    {
        Percentage.Create(5m).CompareTo(Percentage.Create(10m)).Should().BeNegative();
    }

    [Fact]
    public void ToString_AppendsPercentSign()
    {
        Percentage.Create(8.1m).ToString().Should().Be("8.1 %");
    }
}

public sealed class QuantityTests
{
    [Fact]
    public void Create_StoresValueAndUnit()
    {
        var quantity = Quantity.Create(12m, "Kartons");

        quantity.Value.Should().Be(12m);
        quantity.UnitOfMeasure.Should().Be("Kartons");
    }

    [Fact]
    public void Create_WithNegativeValue_Throws()
    {
        Action act = () => Quantity.Create(-1m, "Stk");

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithMissingUnit_Throws(string? unit)
    {
        Action act = () => Quantity.Create(1m, unit);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Addition_WithSameUnit_SumsValues()
    {
        (Quantity.Pieces(3m) + Quantity.Pieces(4m)).Value.Should().Be(7m);
    }

    [Fact]
    public void Addition_WithDifferentUnit_Throws()
    {
        var pieces = Quantity.Pieces(3m);
        var hours = Quantity.Hours(4m);

        Action act = () => _ = pieces + hours;

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Subtraction_BelowZero_Throws()
    {
        var small = Quantity.Pieces(1m);
        var large = Quantity.Pieces(5m);

        Action act = () => _ = small - large;

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void MultiplyBy_CalculatesLineTotal()
    {
        Quantity.Hours(3m).MultiplyBy(Money.Chf(95m)).Should().Be(Money.Chf(285m));
    }

    [Fact]
    public void ToString_ShowsValueAndUnit()
    {
        Quantity.Pieces(5m).ToString().Should().Be("5 Stk");
    }
}
