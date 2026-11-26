using FluentAssertions;
using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Quotation.Tests.OfferPrinting;

public sealed class OfferPrintFormatTests
{
    [Theory]
    [InlineData("0", "0.00")]
    [InlineData("1234.5", "1'234.50")]
    [InlineData("-1234567.891", "-1'234'567.89")]
    [InlineData("0.005", "0.01")]
    public void Betrag(string value, string expected) =>
        OfferPrintFormat.Amount(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);

    [Theory]
    [InlineData("2", "2")]
    [InlineData("3.50", "3.5")]
    [InlineData("1000", "1'000")]
    [InlineData("0.125", "0.13")]
    public void Zahl_ohne_ueberfluessige_Nullen(string value, string expected) =>
        OfferPrintFormat.Number(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);

    [Fact]
    public void Datum_und_der_leere_Tag_des_Altsystems()
    {
        OfferPrintFormat.Date(new DateOnly(2026, 3, 9)).Should().Be("09.03.2026");
        OfferPrintFormat.Date(new DateOnly(1900, 1, 1)).Should().BeEmpty();
        OfferPrintFormat.Date(null).Should().BeEmpty();
        OfferPrintFormat.DateOrEmpty(null).Should().BeNull();
    }

    [Theory]
    [InlineData("fr", "fr")]
    [InlineData("EN", "en")]
    [InlineData("rm", "de")]
    [InlineData(null, "de")]
    public void Sprache(string? language, string expected) => OfferPrintFormat.Language(language).Should().Be(expected);

    [Fact]
    public async Task Ersatz_Umsetzungen_der_Ports_liefern_harmlose_Vorgaben()
    {
        var templates = new UnavailableOfferTemplateSource();
        templates.IsAvailable.Should().BeFalse();
        (await templates.ListAsync(null, CancellationToken.None)).Value.Should().BeEmpty();
        var content = await templates.GetContentAsync(Guid.NewGuid(), "de", CancellationToken.None);
        content.IsFailed.Should().BeTrue();
        var error = content.Errors.Single().Should().BeOfType<BusinessRuleError>().Subject;
        error.Code.Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("integration.offer_template_source.unavailable");

        var addresses = new UnavailableOfferAddressBook();
        addresses.IsAvailable.Should().BeFalse();
        (await addresses.GetAddressAsync(Guid.NewGuid(), null, "de", CancellationToken.None)).Value.Should().BeNull();
        (await addresses.GetCountryNamesAsync([Guid.NewGuid()], "de", CancellationToken.None)).Value.Should().BeEmpty();
        (await addresses.GetCustomerNumberAsync(Guid.NewGuid(), CancellationToken.None)).Value.Should().BeNull();

        var people = new UnavailableOfferPeople();
        people.IsAvailable.Should().BeFalse();
        (await people.FindManyAsync([Guid.NewGuid()], CancellationToken.None)).Value.Should().BeEmpty();

        var types = new UnavailableOfferTypeTexts();
        types.IsAvailable.Should().BeFalse();
        Result<IReadOnlyDictionary<int, string>> texts = await types.GetTextsAsync(OfferTypeGroups.Unit, "de", CancellationToken.None);
        texts.Value.Should().BeEmpty();
    }
}
