using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class EmailAddressTests
{
    [Theory]
    [InlineData("info@helios.ch")]
    [InlineData("first.last@sub.domain.ch")]
    [InlineData("user+tag@example.org")]
    [InlineData("a@b.co")]
    [InlineData("disposition_2025@umzug-basel.ch")]
    public void Create_WithValidAddress_Succeeds(string input)
    {
        var email = EmailAddress.Create(input);

        email.Value.Should().Be(input);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("kein-at-zeichen")]
    [InlineData("@helios.ch")]
    [InlineData("info@")]
    [InlineData("info@helios")]
    [InlineData("in fo@helios.ch")]
    [InlineData("info@@helios.ch")]
    [InlineData("info@helios..ch")]
    public void Create_WithInvalidAddress_Throws(string input)
    {
        Action act = () => EmailAddress.Create(input);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Create_NormalizesDomainToLowerCase()
    {
        var email = EmailAddress.Create("  Info@HELIOS.CH ");

        email.Value.Should().Be("Info@helios.ch");
        email.Normalized.Should().Be("Info@helios.ch");
    }

    [Fact]
    public void LocalPartAndDomain_AreExtracted()
    {
        var email = EmailAddress.Create("disposition@helios-erp.ch");

        email.LocalPart.Should().Be("disposition");
        email.Domain.Should().Be("helios-erp.ch");
    }

    [Fact]
    public void Create_WithTooLongAddress_Throws()
    {
        var local = new string('a', 250);

        Action act = () => EmailAddress.Create($"{local}@helios.ch");

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void TryCreate_WithInvalidAddress_ReturnsFalse()
    {
        EmailAddress.TryCreate("ungueltig", out var email).Should().BeFalse();
        email.Should().BeNull();
    }

    [Fact]
    public void TryCreate_WithValidAddress_ReturnsTrue()
    {
        EmailAddress.TryCreate("info@helios.ch", out var email).Should().BeTrue();
        email!.Value.Should().Be("info@helios.ch");
    }

    [Fact]
    public void IsValid_ChecksWithoutThrowing()
    {
        EmailAddress.IsValid("info@helios.ch").Should().BeTrue();
        EmailAddress.IsValid("info@").Should().BeFalse();
    }

    [Fact]
    public void Equality_IsValueBased()
    {
        EmailAddress.Create("info@helios.ch")
            .Should()
            .Be(EmailAddress.Create("info@HELIOS.ch"));
    }

    [Fact]
    public void ToString_ReturnsNormalizedValue()
    {
        EmailAddress.Create("Info@Helios.CH").ToString().Should().Be("Info@helios.ch");
    }
}
