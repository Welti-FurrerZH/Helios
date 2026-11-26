using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class AddressTests
{
    [Fact]
    public void Swiss_WithValidData_CreatesAddress()
    {
        var address = Address.Swiss("Bahnhofstrasse", "8001", "Zürich", "12a", "ZH");

        address.Street.Should().Be("Bahnhofstrasse");
        address.StreetNumber.Should().Be("12a");
        address.PostalCode.Should().Be("8001");
        address.City.Should().Be("Zürich");
        address.Region.Should().Be("ZH");
        address.Country.Should().Be(CountryCode.CH);
    }

    [Theory]
    [InlineData("1000")]
    [InlineData("4001")]
    [InlineData("9999")]
    public void Swiss_WithValidPostalCode_Succeeds(string postalCode)
    {
        Address.Swiss("Teststrasse", postalCode, "Testort").PostalCode.Should().Be(postalCode);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("0801")]
    [InlineData("80A1")]
    public void Swiss_WithInvalidPostalCode_Throws(string postalCode)
    {
        Action act = () => Address.Swiss("Teststrasse", postalCode, "Testort");

        act.Should().Throw<InvalidValueObjectException>()
            .WithMessage("*Postleitzahl*");
    }

    [Fact]
    public void Create_WithForeignCountry_AllowsOtherPostalCodeFormats()
    {
        var address = Address.Create("Hauptstrasse", "80331", "München", CountryCode.DE);

        address.PostalCode.Should().Be("80331");
    }

    [Theory]
    [InlineData(null, "8001", "Zürich")]
    [InlineData("  ", "8001", "Zürich")]
    [InlineData("Bahnhofstrasse", null, "Zürich")]
    [InlineData("Bahnhofstrasse", "8001", "")]
    public void Create_WithMissingMandatoryFields_Throws(string? street, string? postalCode, string? city)
    {
        Action act = () => Address.Create(street, postalCode, city, CountryCode.CH);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Create_WithEmptyCountry_Throws()
    {
        Action act = () => Address.Create("Bahnhofstrasse", "8001", "Zürich", default);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void FormattedSingleLine_ForSwissAddress_OmitsCountry()
    {
        var address = Address.Swiss("Bahnhofstrasse", "8001", "Zürich", "12");

        address.FormattedSingleLine.Should().Be("Bahnhofstrasse 12, 8001 Zürich");
    }

    [Fact]
    public void FormattedSingleLine_ForForeignAddress_IncludesCountry()
    {
        var address = Address.Create("Hauptstrasse", "80331", "München", CountryCode.DE, "5");

        address.FormattedSingleLine.Should().Be("Hauptstrasse 5, 80331 München, DE");
    }

    [Fact]
    public void FormattedMultiLine_UsesSwissLayout()
    {
        var address = Address.Swiss("Bahnhofstrasse", "8001", "Zürich", "12");

        address.FormattedMultiLine.Should().Be($"Bahnhofstrasse 12{Environment.NewLine}8001 Zürich");
    }

    [Fact]
    public void StreetLine_WithoutNumber_ReturnsStreetOnly()
    {
        Address.Swiss("Postfach", "3000", "Bern").StreetLine.Should().Be("Postfach");
    }

    [Fact]
    public void Equality_IsValueBased()
    {
        Address.Swiss("Bahnhofstrasse", "8001", "Zürich", "12")
            .Should()
            .Be(Address.Swiss("Bahnhofstrasse", "8001", "Zürich", "12"));
    }

    [Fact]
    public void Create_TrimsWhitespace()
    {
        var address = Address.Swiss("  Bahnhofstrasse  ", " 8001 ", " Zürich ");

        address.Street.Should().Be("Bahnhofstrasse");
        address.City.Should().Be("Zürich");
    }
}
