using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class PhoneNumberTests
{
    [Theory]
    [InlineData("+41 44 123 45 67", "+41441234567")]
    [InlineData("044 123 45 67", "+41441234567")]
    [InlineData("0041 44 123 45 67", "+41441234567")]
    [InlineData("+41-44-123-45-67", "+41441234567")]
    [InlineData("(044) 123 45 67", "+41441234567")]
    [InlineData("+49 30 12345678", "+493012345678")]
    public void Create_NormalizesToE164(string input, string expected)
    {
        PhoneNumber.Create(input).Value.Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("keine-nummer")]
    [InlineData("123")]
    [InlineData("+0 44 123 45 67")]
    [InlineData("+")]
    public void Create_WithInvalidNumber_Throws(string input)
    {
        Action act = () => PhoneNumber.Create(input);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void IsSwiss_DetectsSwissNumbers()
    {
        PhoneNumber.Create("044 123 45 67").IsSwiss.Should().BeTrue();
        PhoneNumber.Create("+49 30 12345678").IsSwiss.Should().BeFalse();
    }

    [Fact]
    public void Formatted_GroupsSwissNumbers()
    {
        PhoneNumber.Create("0441234567").Formatted.Should().Be("+41 44 123 45 67");
    }

    [Fact]
    public void Formatted_ForForeignNumbers_ReturnsE164()
    {
        PhoneNumber.Create("+49 30 12345678").Formatted.Should().Be("+493012345678");
    }

    [Fact]
    public void TryCreate_WithInvalidNumber_ReturnsFalse()
    {
        PhoneNumber.TryCreate("abc", out var number).Should().BeFalse();
        number.Should().BeNull();
    }

    [Fact]
    public void TryCreate_WithValidNumber_ReturnsTrue()
    {
        PhoneNumber.TryCreate("+41 79 123 45 67", out var number).Should().BeTrue();
        number!.Value.Should().Be("+41791234567");
    }

    [Fact]
    public void IsValid_ChecksWithoutThrowing()
    {
        PhoneNumber.IsValid("079 123 45 67").Should().BeTrue();
        PhoneNumber.IsValid("12").Should().BeFalse();
    }

    [Fact]
    public void Equality_IgnoresInputNotation()
    {
        PhoneNumber.Create("044 123 45 67")
            .Should()
            .Be(PhoneNumber.Create("+41441234567"));
    }

    [Fact]
    public void E164_IsAliasForValue()
    {
        var number = PhoneNumber.Create("0441234567");

        number.E164.Should().Be(number.Value);
        number.ToString().Should().Be("+41441234567");
    }
}
