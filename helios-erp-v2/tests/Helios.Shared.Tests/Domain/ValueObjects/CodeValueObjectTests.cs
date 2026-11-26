using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class CountryCodeTests
{
    [Theory]
    [InlineData("CH", "CH")]
    [InlineData("de", "DE")]
    [InlineData(" li ", "LI")]
    public void Constructor_NormalizesCode(string input, string expected)
    {
        new CountryCode(input).Value.Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("C")]
    [InlineData("CHE")]
    [InlineData("C1")]
    public void Constructor_WithInvalidCode_Throws(string input)
    {
        Action act = () => _ = new CountryCode(input);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void StaticCodes_AreAvailable()
    {
        CountryCode.CH.Value.Should().Be("CH");
        CountryCode.DE.Value.Should().Be("DE");
        CountryCode.AT.Value.Should().Be("AT");
        CountryCode.FR.Value.Should().Be("FR");
        CountryCode.IT.Value.Should().Be("IT");
        CountryCode.LI.Value.Should().Be("LI");
    }

    [Fact]
    public void IsSwitzerland_DetectsSwissCode()
    {
        CountryCode.CH.IsSwitzerland.Should().BeTrue();
        CountryCode.DE.IsSwitzerland.Should().BeFalse();
    }

    [Fact]
    public void Default_IsEmpty()
    {
        default(CountryCode).IsEmpty.Should().BeTrue();
        default(CountryCode).Value.Should().BeEmpty();
        default(CountryCode).ToString().Should().BeEmpty();
    }

    [Fact]
    public void TryParse_HandlesValidAndInvalidInput()
    {
        CountryCode.TryParse("fr", out var valid).Should().BeTrue();
        valid.Should().Be(CountryCode.FR);

        CountryCode.TryParse("xyz", out var invalid).Should().BeFalse();
        invalid.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Equality_IsValueBased()
    {
        CountryCode.Parse("ch").Should().Be(CountryCode.CH);
    }
}

public sealed class LanguageCodeTests
{
    [Theory]
    [InlineData("de")]
    [InlineData("FR")]
    [InlineData(" it ")]
    [InlineData("en")]
    public void Constructor_AcceptsSupportedLanguages(string input)
    {
        new LanguageCode(input).Value.Should().Be(input.Trim().ToLowerInvariant());
    }

    [Theory]
    [InlineData("")]
    [InlineData("es")]
    [InlineData("rm")]
    [InlineData("deu")]
    public void Constructor_WithUnsupportedLanguage_Throws(string input)
    {
        Action act = () => _ = new LanguageCode(input);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void All_ContainsFourLanguages()
    {
        LanguageCode.All.Should().HaveCount(4);
        LanguageCode.All.Should().Contain(LanguageCode.De);
        LanguageCode.All.Should().Contain(LanguageCode.Fr);
        LanguageCode.All.Should().Contain(LanguageCode.It);
        LanguageCode.All.Should().Contain(LanguageCode.En);
    }

    [Fact]
    public void Default_IsGerman()
    {
        LanguageCode.Default.Should().Be(LanguageCode.De);
        default(LanguageCode).Value.Should().Be("de");
    }

    [Theory]
    [InlineData("de", "de-CH")]
    [InlineData("fr", "fr-CH")]
    [InlineData("it", "it-CH")]
    [InlineData("en", "en-GB")]
    public void CultureName_MapsToSwissCultures(string language, string expected)
    {
        new LanguageCode(language).CultureName.Should().Be(expected);
    }

    [Fact]
    public void IsSupported_ChecksLanguage()
    {
        LanguageCode.IsSupported("IT").Should().BeTrue();
        LanguageCode.IsSupported("es").Should().BeFalse();
        LanguageCode.IsSupported(null).Should().BeFalse();
    }

    [Fact]
    public void TryParse_FallsBackToDefault()
    {
        LanguageCode.TryParse("es", out var result).Should().BeFalse();
        result.Should().Be(LanguageCode.Default);
    }

    [Fact]
    public void ToString_ReturnsCode()
    {
        LanguageCode.Fr.ToString().Should().Be("fr");
    }
}
