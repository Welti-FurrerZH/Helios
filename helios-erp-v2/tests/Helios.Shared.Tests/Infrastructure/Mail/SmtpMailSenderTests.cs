using System.Net.Mail;
using System.Text;
using FluentAssertions;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Infrastructure.Mail;

namespace Helios.Shared.Tests.Infrastructure.Mail;

/// <summary>
/// Der Versand über SMTP ohne Netz: Prüfungen vor dem Verbindungsaufbau und der Aufbau der
/// Nachricht. Wie die Nachricht auf dem Draht aussieht, zeigt die Ablage in einen Ordner
/// (<see cref="SmtpDeliveryMethod.SpecifiedPickupDirectory"/>), die ebenfalls kein Netz braucht.
/// </summary>
public sealed class SmtpMailSenderTests : IDisposable
{
    private const string Secret = "Pw-nur-im-Test-7f3a";

    // Die Domain «.invalid» ist reserviert und wird nie aufgelöst (RFC 2606).
    private static readonly MailOptions Options = new()
    {
        Host = "smtp.helios.invalid",
        DefaultFrom = TestMails.Sender,
        UserName = "helios-versand",
    };

    private readonly CapturingLogger<SmtpMailSender> _logger = new();
    private readonly string _pickupDirectory = Path.Combine(Path.GetTempPath(), "helios-mail-tests", Guid.NewGuid().ToString("N"));
    private int _passwordReads;

    public void Dispose()
    {
        if (Directory.Exists(_pickupDirectory))
        {
            Directory.Delete(_pickupDirectory, recursive: true);
        }
    }

    private SmtpMailSender CreateSender() => new(Options, () =>
    {
        _passwordReads++;
        return Secret;
    }, _logger);

    [Fact]
    public void Ohne_Mailserver_laesst_sich_der_Versand_nicht_anlegen()
    {
        var act = () => new SmtpMailSender(new MailOptions(), () => null, _logger);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Eine_ungueltige_Mail_scheitert_vor_dem_Verbindungsaufbau()
    {
        var result = await CreateSender().SendAsync(
            TestMails.Valid(to: ["kunde@kunde.example\r\nBcc: fremd@boese.example"]),
            CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be("To[0]");
        _passwordReads.Should().Be(0);
        _logger.AllText.Should().NotContainAny("@", Secret, TestMails.Subject);
    }

    [Fact]
    public async Task Ein_Abbruch_vor_dem_Senden_wirft()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var act = () => CreateSender().SendAsync(TestMails.Valid(), cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _passwordReads.Should().Be(0);
    }

    [Fact]
    public void Die_Nachricht_traegt_jede_Adresse_einzeln_HTML_und_UTF_8()
    {
        var prepared = MailMessageRules.Prepare(
            TestMails.Valid(
                replyTo: "Anna Muster <anna.muster@firma.example>",
                to: [TestMails.Recipient, "Beat Beispiel <beat@kunde.example>"],
                attachments: [TestMails.Pdf("Offerte 4711.pdf", 3)]),
            Options).Value;

        using var message = SmtpMailSender.CreateMessage(prepared);

        message.From!.Address.Should().Be(TestMails.Sender);
        message.ReplyToList.Select(address => address.Address).Should().Equal("anna.muster@firma.example");
        message.To.Select(address => address.Address).Should().Equal(TestMails.Recipient, "beat@kunde.example");
        message.CC.Should().BeEmpty();
        message.Bcc.Should().BeEmpty();
        message.Subject.Should().Be(TestMails.Subject);
        message.IsBodyHtml.Should().BeTrue();
        message.Body.Should().Be(TestMails.Body);
        message.SubjectEncoding.Should().Be(Encoding.UTF8);
        message.BodyEncoding.Should().Be(Encoding.UTF8);
        var attachment = message.Attachments.Should().ContainSingle().Which;
        attachment.Name.Should().Be("Offerte 4711.pdf");
        attachment.ContentType.MediaType.Should().Be("application/pdf");
        attachment.ContentStream.Length.Should().Be(3);
    }

    [Fact]
    public void Die_Nachricht_laesst_sich_mit_Umlauten_schreiben_und_hat_keine_eingeschleusten_Kopfzeilen()
    {
        Directory.CreateDirectory(_pickupDirectory);
        var prepared = MailMessageRules.Prepare(
            TestMails.Valid(
                to: ["Jürg Müller <juerg@kunde.example>"],
                subject: "Offerte für Familie Müller",
                body: "<p>Grüezi</p>",
                attachments: [TestMails.Pdf("Offerte Müller.pdf", 3)]),
            Options).Value;
        using var message = SmtpMailSender.CreateMessage(prepared);

        // Schreibt die Nachricht als Datei, statt sie über das Netz zu senden.
        using (var client = new SmtpClient
        {
            DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
            PickupDirectoryLocation = _pickupDirectory,
        })
        {
            client.Send(message);
        }

        var file = Directory.GetFiles(_pickupDirectory, "*.eml").Should().ContainSingle().Which;
        var text = File.ReadAllText(file);
        var headers = text[..text.IndexOf("\r\n\r\n", StringComparison.Ordinal)];
        headers.Should().Contain("To: =?utf-8?");
        headers.Should().Contain("Subject: =?utf-8?");
        headers.Should().NotContain("Bcc:");
        text.Should().NotContain("Müller", "Namen und Dateinamen mit Umlauten werden kodiert");
        text.Should().Contain("Content-Type: application/pdf;");
        text.Should().Contain("name=\"=?utf-8?B?");
        text.Should().Contain("Content-Disposition: attachment;");
        text.Should().NotContain(Secret);
    }
}
