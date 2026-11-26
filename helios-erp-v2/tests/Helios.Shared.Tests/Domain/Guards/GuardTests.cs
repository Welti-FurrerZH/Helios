using System.Text.RegularExpressions;
using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Guards;

namespace Helios.Shared.Tests.Domain.Guards;

public sealed class GuardTests
{
    [Fact]
    public void AgainstNull_WithValue_ReturnsValue()
    {
        var value = new object();

        Guard.AgainstNull(value).Should().BeSameAs(value);
    }

    [Fact]
    public void AgainstNull_WithNull_ThrowsArgumentNullException()
    {
        object? value = null;

        Action act = () => Guard.AgainstNull(value);

        act.Should().Throw<ArgumentNullException>()
            .And.ParamName.Should().Be("value");
    }

    [Fact]
    public void AgainstNullValue_WithValue_ReturnsValue()
    {
        int? value = 42;

        Guard.AgainstNullValue(value).Should().Be(42);
    }

    [Fact]
    public void AgainstNullValue_WithNull_ThrowsArgumentNullException()
    {
        int? value = null;

        Action act = () => Guard.AgainstNullValue(value);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void AgainstNullOrWhiteSpace_WithText_ReturnsText()
    {
        Guard.AgainstNullOrWhiteSpace("Helios").Should().Be("Helios");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AgainstNullOrWhiteSpace_WithEmptyText_ThrowsArgumentException(string? value)
    {
        Action act = () => Guard.AgainstNullOrWhiteSpace(value);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AgainstNegative_WithPositiveValue_ReturnsValue()
    {
        Guard.AgainstNegative(0m).Should().Be(0m);
        Guard.AgainstNegative(5).Should().Be(5);
    }

    [Fact]
    public void AgainstNegative_WithNegativeValue_Throws()
    {
        Action act = () => Guard.AgainstNegative(-0.01m);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AgainstNegativeOrZero_WithPositiveValue_ReturnsValue()
    {
        Guard.AgainstNegativeOrZero(1).Should().Be(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AgainstNegativeOrZero_WithInvalidValue_Throws(int value)
    {
        Action act = () => Guard.AgainstNegativeOrZero(value);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AgainstOutOfRange_WithinRange_ReturnsValue()
    {
        Guard.AgainstOutOfRange(5, 1, 10).Should().Be(5);
        Guard.AgainstOutOfRange(1, 1, 10).Should().Be(1);
        Guard.AgainstOutOfRange(10, 1, 10).Should().Be(10);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void AgainstOutOfRange_OutsideRange_Throws(int value)
    {
        Action act = () => Guard.AgainstOutOfRange(value, 1, 10);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AgainstInvalidLength_WithValidLength_ReturnsValue()
    {
        Guard.AgainstInvalidLength("Helios", 3, 10).Should().Be("Helios");
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("viel zu langer Text")]
    public void AgainstInvalidLength_WithInvalidLength_Throws(string value)
    {
        Action act = () => Guard.AgainstInvalidLength(value, 3, 10);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void AgainstInvalidLength_WithNull_Throws()
    {
        Action act = () => Guard.AgainstInvalidLength(null, 1, 10);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void AgainstInvalidFormat_WithMatchingValue_ReturnsValue()
    {
        var pattern = new Regex("^[0-9]{4}$");

        Guard.AgainstInvalidFormat("8001", pattern).Should().Be("8001");
    }

    [Fact]
    public void AgainstInvalidFormat_WithNonMatchingValue_Throws()
    {
        var pattern = new Regex("^[0-9]{4}$");

        Action act = () => Guard.AgainstInvalidFormat("80A1", pattern);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void AgainstEmptyGuid_WithValue_ReturnsValue()
    {
        var guid = Guid.NewGuid();

        Guard.AgainstEmptyGuid(guid).Should().Be(guid);
    }

    [Fact]
    public void AgainstEmptyGuid_WithEmptyGuid_Throws()
    {
        Action act = () => Guard.AgainstEmptyGuid(Guid.Empty);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Against_WithFalseCondition_DoesNotThrow()
    {
        Action act = () => Guard.Against(false, "darf nicht passieren");

        act.Should().NotThrow();
    }

    [Fact]
    public void Against_WithTrueCondition_Throws()
    {
        var amount = -5;

        Action act = () => Guard.Against(amount < 0, "Betrag muss positiv sein.");

        act.Should().Throw<InvalidValueObjectException>()
            .WithMessage("*Betrag muss positiv sein.*");
    }

    [Fact]
    public void CallerArgumentExpression_IsUsedInMessage()
    {
        var postalCode = string.Empty;

        Action act = () => Guard.AgainstNullOrWhiteSpace(postalCode);

        act.Should().Throw<ArgumentException>()
            .WithMessage("*postalCode*");
    }
}
