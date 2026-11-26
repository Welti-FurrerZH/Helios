using FluentAssertions;
using Helios.Api.Integration.Tablet;
using Helios.Modules.Tablet.Application.Common;

namespace Helios.Api.Tests.Integration.Tablet;

/// <summary>
/// Einstellungen der Schnittstelle zum Tablet aus <c>Helios:Tablet</c> (Entwurf XOR 3.3; Reg. C-072):
/// Vorgabe aus und Probelauf, ungültige Werte brechen den Start ab, Meldungen nennen nie Werte.
/// </summary>
public sealed class TabletConfigurationTests
{
    private const string Section = "Helios:Tablet:";

    // Erfundene Werte; sie dürfen in keiner Meldung erscheinen.
    private const string ShareUser = "MUSTERFIRMA\\dienst-tablet";
    private const string SharePassword = "Erfunden-7Qx!";

    private static TabletOptions Read(params (string Key, string? Value)[] values) =>
        TabletConfiguration.Read(IntegrationTestServices.Configuration(values.Select(value => (Section + value.Key, value.Value)).ToArray()));

    [Fact]
    public void Ohne_Abschnitt_gelten_die_Vorgaben_aus_und_Probelauf()
    {
        var options = Read();

        options.Enabled.Should().BeFalse();
        options.OutboundEnabled.Should().BeFalse();
        options.InboundEnabled.Should().BeFalse();
        options.DryRun.Should().BeTrue();
        options.RaiseStatusOnReturn.Should().BeFalse("Reg. C-075");
        options.NightlyTime.Should().Be(new TimeOnly(18, 0));
        options.ShareUserName.Should().BeEmpty();
        options.SharePassword.Should().BeEmpty();
    }

    [Fact]
    public void Eine_vollstaendige_Einstellung_wird_gelesen()
    {
        var options = Read(
            ("Enabled", "true"),
            ("OutboundEnabled", "true"),
            ("InboundEnabled", "true"),
            ("DryRun", "false"),
            ("OutboundFolder", @"\\xor-server\transfer\Firma\Dispo2XOR"),
            ("InboundFolder", @"\\xor-server\transfer\Firma\XOR2Dispo"),
            ("ArchiveFolder", @"D:\Helios\Tablet\Archiv"),
            ("ErrorFolder", @"D:\Helios\Tablet\Fehler"),
            ("DryRunFolder", @"D:\Helios\Tablet\Probe"),
            ("CompanyFileKey", "1"),
            ("PortalCompanyId", "4711"),
            ("NightlyTime", "17:45"),
            ("InboundIntervalSeconds", "120"),
            ("ShareUserName", ShareUser),
            ("SharePassword", SharePassword),
            ("DocumentBaseUrl", "https://dokumente.example.test/"));

        options.IsOutboundActive.Should().BeTrue();
        options.IsInboundActive.Should().BeTrue();
        options.DryRun.Should().BeFalse();
        options.OutboundFolder.Should().Be(@"\\xor-server\transfer\Firma\Dispo2XOR");
        options.PortalCompanyId.Should().Be(4711u);
        options.NightlyTime.Should().Be(new TimeOnly(17, 45));
        options.InboundIntervalSeconds.Should().Be(120);
        options.HasShareAccount.Should().BeTrue();
        options.SharePassword.Should().Be(SharePassword, "Geheimnisse werden unverändert übernommen");
        options.ToString().Should().NotContain(ShareUser).And.NotContain(SharePassword);
    }

    [Theory]
    [InlineData("Enabled", "ja")]
    [InlineData("PortalCompanyId", "-1")]
    [InlineData("NightlyTime", "abends")]
    [InlineData("InboundIntervalSeconds", "5")]
    [InlineData("AutoCloseAfterMonths", "zwei")]
    [InlineData("ArchiveFolder", @"D:\Helios\..\Windows")]
    [InlineData("ArchiveFolder", @"Ablage\Tablet")]
    public void Ein_ungueltiger_Wert_bricht_den_Start_ab_und_die_Meldung_nennt_nur_den_Namen(string key, string value)
    {
        var read = () => Read((key, value));

        var error = read.Should().Throw<InvalidOperationException>().Which;
        error.Message.Should().Contain(Section + key);
        error.Message.Should().NotContain(value);
    }

    [Fact]
    public void Dienstkonto_ohne_Passwort_bricht_ab_ohne_das_Konto_zu_nennen()
    {
        var read = () => Read(("ShareUserName", ShareUser));

        var error = read.Should().Throw<InvalidOperationException>().Which;
        error.Message.Should().Contain("SharePassword");
        error.Message.Should().NotContain(ShareUser);
    }

    [Fact]
    public void Eingeschaltet_ohne_Ordner_der_Richtung_bricht_ab()
    {
        var read = () => Read(("Enabled", "true"), ("InboundEnabled", "true"), ("CompanyFileKey", "1"), ("PortalCompanyId", "4711"));

        read.Should().Throw<InvalidOperationException>().WithMessage("*InboundFolder*");
    }

    [Fact]
    public void Zwei_Einstellungen_auf_denselben_Ordner_brechen_ab()
    {
        var read = () => Read(("ArchiveFolder", @"D:\Helios\Tablet"), ("ErrorFolder", @"D:\Helios\Tablet\"));

        read.Should().Throw<InvalidOperationException>().WithMessage("*ArchiveFolder*ErrorFolder*");
    }
}
