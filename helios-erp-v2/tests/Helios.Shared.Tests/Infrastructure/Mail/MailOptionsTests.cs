using System.Net.Mail;
using FluentAssertions;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Infrastructure.Mail;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Shared.Tests.Infrastructure.Mail;

public sealed class MailOptionsTests
{
    private const string Secret = "Pw-nur-im-Test-7f3a";

    private static TestConfiguration Config(params (string Key, string? Value)[] values) =>
        new([.. values.Select(value => ($"{MailOptions.SectionName}:{value.Key}", value.Value))]);

    [Fact]
    public void Ohne_Abschnitt_gelten_die_Vorgaben_und_es_gibt_keinen_Server()
    {
        var options = MailOptions.FromConfiguration(new TestConfiguration());

        options.HasServer.Should().BeFalse();
        options.Port.Should().Be(587);
        options.EnableSsl.Should().BeTrue();
        options.Timeout.Should().Be(TimeSpan.FromSeconds(30));
        options.MaxAttachmentBytes.Should().Be(10L * 1024 * 1024);
        options.AllowedFrom.Should().BeEmpty();
    }

    [Fact]
    public void Alle_Schluessel_werden_gelesen()
    {
        var options = MailOptions.FromConfiguration(Config(
            ("Host", " smtp.firma.example "),
            ("Port", "25"),
            ("EnableSsl", "false"),
            ("DefaultFrom", "offerten@firma.example"),
            ("AllowedFrom:0", "@firma.example"),
            ("AllowedFrom:1", "einzeln@partner.example"),
            ("TimeoutSeconds", "12"),
            ("MaxAttachmentBytes", "2048"),
            ("MaxRecipients", "5"),
            ("MaxAttachments", "3")));

        options.HasServer.Should().BeTrue();
        options.Host.Should().Be("smtp.firma.example");
        options.Port.Should().Be(25);
        options.EnableSsl.Should().BeFalse();
        options.DefaultFrom.Should().Be("offerten@firma.example");
        options.AllowedFrom.Should().Equal("@firma.example", "einzeln@partner.example");
        options.Timeout.Should().Be(TimeSpan.FromSeconds(12));
        options.MaxAttachmentBytes.Should().Be(2048);
        options.MaxRecipients.Should().Be(5);
        options.MaxAttachments.Should().Be(3);
    }

    [Fact]
    public void Erlaubte_Absender_duerfen_als_Text_mit_Semikolon_stehen()
    {
        var options = MailOptions.FromConfiguration(Config(("AllowedFrom", "@firma.example; einzeln@partner.example,@FIRMA.example")));

        options.AllowedFrom.Should().Equal("@firma.example", "einzeln@partner.example");
    }

    [Theory]
    [InlineData("Port", "abc")]
    [InlineData("Port", "70000")]
    [InlineData("TimeoutSeconds", "9999")]
    [InlineData("MaxAttachmentBytes", "-1")]
    [InlineData("EnableSsl", "vielleicht")]
    [InlineData("DefaultFrom", "keine-adresse")]
    [InlineData("AllowedFrom:0", "@@")]
    [InlineData("AllowedFrom:0", "firma.example")]
    public void Unzulaessige_Werte_fallen_beim_Start_auf_und_die_Meldung_nennt_nur_den_Schluessel(string key, string value)
    {
        var act = () => MailOptions.FromConfiguration(Config((key, value)));

        var message = act.Should().Throw<InvalidOperationException>().Which.Message;
        message.Should().Contain(MailOptions.SectionName);
        message.Should().NotContain(value);
    }

    [Fact]
    public void Mit_Server_braucht_es_einen_Absender()
    {
        var act = () => MailOptions.FromConfiguration(Config(("Host", "smtp.firma.example")));

        act.Should().Throw<InvalidOperationException>().WithMessage("*DefaultFrom*AllowedFrom*");
    }

    [Fact]
    public void Port_465_wird_abgelehnt_weil_System_Net_Mail_nur_STARTTLS_kann()
    {
        var act = () => MailOptions.FromConfiguration(Config(("Host", "smtp.firma.example"), ("Port", "465"), ("DefaultFrom", "a@firma.example")));

        act.Should().Throw<InvalidOperationException>().WithMessage("*STARTTLS*");
    }

    [Fact]
    public void Mit_Benutzername_ist_ein_Passwort_im_Geheimnisspeicher_Pflicht()
    {
        var act = () => MailOptions.FromConfiguration(Config(
            ("Host", "smtp.firma.example"), ("DefaultFrom", "a@firma.example"), ("UserName", "helios-versand")));

        var message = act.Should().Throw<InvalidOperationException>().Which.Message;
        message.Should().Contain("Helios__Mail__Password");
        message.Should().NotContain("helios-versand");
    }

    [Fact]
    public void Mit_Benutzername_ist_die_Verschluesselung_Pflicht()
    {
        var act = () => MailOptions.FromConfiguration(Config(
            ("Host", "smtp.firma.example"),
            ("DefaultFrom", "a@firma.example"),
            ("UserName", "helios-versand"),
            ("Password", Secret),
            ("EnableSsl", "false")));

        act.Should().Throw<InvalidOperationException>().WithMessage("*EnableSsl*");
    }

    [Fact]
    public void Das_Passwort_steht_in_keiner_Eigenschaft_der_Einstellungen()
    {
        var options = MailOptions.FromConfiguration(Config(
            ("Host", "smtp.firma.example"), ("DefaultFrom", "a@firma.example"), ("UserName", "helios-versand"), ("Password", Secret)));

        var values = typeof(MailOptions).GetProperties().Select(property => property.GetValue(options)?.ToString() ?? string.Empty);
        values.Should().NotContain(value => value.Contains(Secret));
        options.ToString().Should().NotContain(Secret);
    }

    [Fact]
    public void Ohne_Server_haelt_AddHeliosMail_nur_fest()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddHeliosMail(new TestConfiguration())
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var sender = provider.GetRequiredService<IMailSender>();
        sender.Should().BeOfType<RecordingMailSender>();
        sender.Should().BeSameAs(provider.GetRequiredService<RecordingMailSender>());
        provider.GetRequiredService<MailOptions>().HasServer.Should().BeFalse();
    }

    [Fact]
    public void Mit_Server_sendet_AddHeliosMail_ueber_SMTP()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddHeliosMail(Config(("Host", "smtp.firma.example"), ("DefaultFrom", "a@firma.example")))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        provider.GetRequiredService<IMailSender>().Should().BeOfType<SmtpMailSender>();
    }

    [Fact]
    public void AddHeliosMail_prueft_die_Einstellungen_schon_bei_der_Registrierung()
    {
        var act = () => new ServiceCollection().AddHeliosMail(Config(("Host", "smtp.firma.example")));

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("offerten@firma.example", true)]
    [InlineData("Offerten@FIRMA.example", true)]
    [InlineData("anna@firma.example", true)]
    [InlineData("anna@partner.example", false)]
    [InlineData("einzeln@partner.example", true)]
    public void Erlaubte_Absender_nach_Adresse_und_Domain(string address, bool allowed)
    {
        var options = new MailOptions { DefaultFrom = "offerten@firma.example", AllowedFrom = ["@firma.example", "Partner <einzeln@partner.example>"] };

        options.IsAllowedSender(new MailAddress(address)).Should().Be(allowed);
    }
}
