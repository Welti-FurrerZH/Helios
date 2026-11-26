using FluentAssertions;
using Helios.Modules.Quotation.Application.OfferMailing;
using Helios.Modules.Quotation.Infrastructure.OfferMailing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace Helios.Api.Tests.Background.OfferMailing;

/// <summary>
/// Einstellungen von Mail und Nachfassen (<c>Helios:Quotation:Mail</c>, <c>Helios:Quotation:FollowUp</c>)
/// und ihre Registrierung. Vorgaben nach den vorläufigen Antworten zu C-042 und C-043.
/// </summary>
public sealed class OfferMailingSettingsTests
{
    private static IConfiguration Configuration(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
            .Build();

    [Fact]
    public void Ohne_Angaben_gelten_die_vorsichtigen_Vorgaben_und_in_der_Entwicklung_ist_der_Dienst_aus()
    {
        var settings = OfferMailingSettingsReader.ReadFollowUp(Configuration(), isDevelopment: true);

        settings.Enabled.Should().BeFalse();
        settings.WindowFrom.Should().Be(new TimeOnly(8, 0));
        settings.WindowTo.Should().Be(new TimeOnly(17, 0));
        settings.IntervalMinutes.Should().Be(60);
        settings.MaxAttempts.Should().Be(3);
        settings.CreatedAfter.Should().Be(new DateOnly(2026, 4, 27));
        settings.AttachPdf.Should().BeFalse("C-043 vorläufig: ohne Anhang");
        settings.IncludeFlatRateOffers.Should().BeTrue("C-043 vorläufig: Rabatt auf den Pauschalbetrag");
        OfferMailingSettingsReader.ReadMail(Configuration()).SendAsClerk.Should().BeFalse("C-042: gemeinsamer Absender, Antwort an den Sachbearbeiter");
    }

    [Fact]
    public void Ausserhalb_der_Entwicklung_laeuft_der_Dienst_ohne_Angabe_und_laesst_sich_abschalten()
    {
        OfferMailingSettingsReader.ReadFollowUp(Configuration(), isDevelopment: false).Enabled.Should().BeTrue();
        OfferMailingSettingsReader.ReadFollowUp(Configuration(("Helios:Quotation:FollowUp:Enabled", "false")), isDevelopment: false).Enabled.Should().BeFalse();
        OfferMailingSettingsReader.ReadFollowUp(Configuration(("Helios:Quotation:FollowUp:Enabled", "true")), isDevelopment: true).Enabled.Should().BeTrue();
    }

    [Fact]
    public void Alle_Werte_lassen_sich_einstellen()
    {
        var settings = OfferMailingSettingsReader.ReadFollowUp(
            Configuration(
                ("Helios:Quotation:FollowUp:CreatedAfter", "2026-05-01"),
                ("Helios:Quotation:FollowUp:WindowFrom", "07:30"),
                ("Helios:Quotation:FollowUp:WindowTo", "18:00"),
                ("Helios:Quotation:FollowUp:IntervalMinutes", "30"),
                ("Helios:Quotation:FollowUp:MaxAttempts", "5"),
                ("Helios:Quotation:FollowUp:AttachPdf", "true"),
                ("Helios:Quotation:FollowUp:IncludeFlatRateOffers", "false")),
            isDevelopment: false);

        settings.CreatedAfter.Should().Be(new DateOnly(2026, 5, 1));
        settings.WindowFrom.Should().Be(new TimeOnly(7, 30));
        settings.WindowTo.Should().Be(new TimeOnly(18, 0));
        settings.IntervalMinutes.Should().Be(30);
        settings.MaxAttempts.Should().Be(5);
        settings.AttachPdf.Should().BeTrue();
        settings.IncludeFlatRateOffers.Should().BeFalse();
        OfferMailingSettingsReader.ReadMail(Configuration(("Helios:Quotation:Mail:SendAsClerk", "true"))).SendAsClerk.Should().BeTrue();
    }

    [Theory]
    [InlineData("Helios:Quotation:FollowUp:Enabled", "ja")]
    [InlineData("Helios:Quotation:FollowUp:IntervalMinutes", "2")]
    [InlineData("Helios:Quotation:FollowUp:MaxAttempts", "0")]
    [InlineData("Helios:Quotation:FollowUp:WindowFrom", "8 Uhr")]
    [InlineData("Helios:Quotation:FollowUp:CreatedAfter", "gestern")]
    public void Ein_unzulaessiger_Wert_nennt_den_Schluessel_nicht_den_Wert(string key, string value)
    {
        var act = () => OfferMailingSettingsReader.ReadFollowUp(Configuration((key, value)), isDevelopment: false);

        var message = act.Should().Throw<InvalidOperationException>().Which.Message;
        message.Should().Contain(key);
        message.Should().NotContain($"«{value}»");
    }

    [Fact]
    public void Ein_leeres_Versandfenster_ist_unzulaessig()
    {
        var act = () => OfferMailingSettingsReader.ReadFollowUp(
            Configuration(("Helios:Quotation:FollowUp:WindowFrom", "09:00"), ("Helios:Quotation:FollowUp:WindowTo", "09:00")),
            isDevelopment: false);

        act.Should().Throw<InvalidOperationException>().WithMessage("*WindowFrom*");
    }

    [Fact]
    public void Die_Registrierung_traegt_Einstellungen_aus_dem_Host_und_den_Hintergrunddienst_ein()
    {
        var services = new ServiceCollection();
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Production);
        services.AddSingleton(environment);
        services.AddSingleton(Configuration(("Helios:Quotation:FollowUp:IntervalMinutes", "15"), ("Helios:Quotation:Mail:SendAsClerk", "true")));

        services.AddQuotationOfferMailing();

        services.Should().Contain(descriptor =>
            descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == typeof(OfferFollowUpWorker));
        using var provider = services.BuildServiceProvider();
        var settings = provider.GetRequiredService<OfferFollowUpSettings>();
        settings.Enabled.Should().BeTrue();
        settings.IntervalMinutes.Should().Be(15);
        provider.GetRequiredService<OfferMailSettings>().SendAsClerk.Should().BeTrue();
    }

    [Fact]
    public void In_der_Entwicklung_ist_der_Dienst_nach_der_Registrierung_aus()
    {
        var services = new ServiceCollection();
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Development);
        services.AddSingleton(environment);
        services.AddSingleton(Configuration());

        services.AddQuotationOfferMailing();

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<OfferFollowUpSettings>().Enabled.Should().BeFalse();
    }
}
