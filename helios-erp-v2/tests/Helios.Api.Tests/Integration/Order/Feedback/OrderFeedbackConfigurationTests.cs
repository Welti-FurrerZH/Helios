using FluentAssertions;
using Helios.Api.Integration.Order.Feedback;
using Helios.Modules.Order.Application.Feedback.Common;

namespace Helios.Api.Tests.Integration.Order.Feedback;

/// <summary>
/// Einstellungen der Firma für die Amortisation aus <c>Helios:Order:Feedback</c> (Entwurf Rückmeldung
/// 6.2, A-Rm-11; Reg. C-063): vorbelegt mit den Werten des Originals (Preisliste 83, 75 Prozent).
/// </summary>
public sealed class OrderFeedbackConfigurationTests
{
    private const string PriceList = "Helios:Order:Feedback:InternalPriceListLegacyId";
    private const string Percent = "Helios:Order:Feedback:DefaultAmortizationPercent";

    [Fact]
    public void Ohne_Abschnitt_gelten_die_Werte_des_Originals()
    {
        var options = OrderFeedbackConfiguration.Read(IntegrationTestServices.Configuration());

        options.InternalPriceListLegacyId.Should().Be(83);
        options.DefaultAmortizationPercent.Should().Be(75m);
    }

    [Fact]
    public void Abschnitt_und_Schluessel_sind_die_des_Fundaments()
    {
        OrderFeedbackOptions.SectionName.Should().Be("Helios:Order:Feedback").And.Be(FeedbackDefaults.SectionName);
        $"{OrderFeedbackOptions.SectionName}:{OrderFeedbackOptions.InternalPriceListKey}".Should().Be(PriceList);
        $"{OrderFeedbackOptions.SectionName}:{OrderFeedbackOptions.DefaultPercentKey}".Should().Be(Percent);
    }

    [Theory]
    [InlineData("91", "60", 91, "60")]
    [InlineData(" 7 ", " 62.5 ", 7, "62.5")]
    [InlineData("", "0", 83, "0")]
    [InlineData("12", "", 12, "75")]
    [InlineData("12", "100", 12, "100")]
    public void Die_Werte_werden_gelesen_ein_fehlender_bleibt_beim_Original(string priceList, string percent, int expectedPriceList, string expectedPercent)
    {
        var options = OrderFeedbackConfiguration.Read(IntegrationTestServices.Configuration((PriceList, priceList), (Percent, percent)));

        options.InternalPriceListLegacyId.Should().Be(expectedPriceList);
        options.DefaultAmortizationPercent.Should().Be(decimal.Parse(expectedPercent, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("0", "75")]
    [InlineData("-83", "75")]
    [InlineData("intern", "75")]
    [InlineData("83.5", "75")]
    [InlineData("83", "101")]
    [InlineData("83", "-1")]
    [InlineData("83", "75,5")]
    [InlineData("83", "33.333")]
    [InlineData("83", "drei Viertel")]
    public void Eine_ungueltige_Einstellung_bricht_den_Start_ab(string priceList, string percent)
    {
        var read = () => OrderFeedbackConfiguration.Read(IntegrationTestServices.Configuration((PriceList, priceList), (Percent, percent)));

        read.Should().Throw<InvalidOperationException>().WithMessage("*Helios:Order:Feedback*");
    }
}
