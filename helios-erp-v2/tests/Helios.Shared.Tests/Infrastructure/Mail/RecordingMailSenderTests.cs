using FluentAssertions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Infrastructure.Mail;
using Microsoft.Extensions.Logging;

namespace Helios.Shared.Tests.Infrastructure.Mail;

public sealed class RecordingMailSenderTests
{
    private readonly CapturingLogger<RecordingMailSender> _logger = new();
    private readonly RecordingMailSender _sender;

    public RecordingMailSenderTests()
    {
        _sender = new RecordingMailSender(TestMails.Options(), _logger);
    }

    [Fact]
    public async Task Eine_gueltige_Mail_wird_bereinigt_festgehalten_und_nicht_gesendet()
    {
        var result = await _sender.SendAsync(
            TestMails.Valid(from: string.Empty, attachments: [TestMails.Pdf("../Offerte 4711.pdf", 1000)]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var mail = _sender.Sent.Should().ContainSingle().Which;
        mail.From.Should().Be(TestMails.Sender);
        mail.To.Should().Equal(TestMails.Recipient);
        mail.Attachments.Should().ContainSingle().Which.FileName.Should().Be("Offerte 4711.pdf");
    }

    [Fact]
    public async Task Eine_ungueltige_Mail_wird_nicht_festgehalten()
    {
        var result = await _sender.SendAsync(TestMails.Valid(to: []), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        _sender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Ins_Protokoll_kommen_nur_Anzahlen_und_Groessen()
    {
        await _sender.SendAsync(
            TestMails.Valid(to: [TestMails.Recipient, "Zweiter <zweiter@kunde.example>"], attachments: [TestMails.Pdf("Geheim.pdf", 1000), TestMails.Pdf("Anhang.pdf", 24)]),
            CancellationToken.None);
        await _sender.SendAsync(TestMails.Valid(to: ["kaputt@"]), CancellationToken.None);

        var entry = _logger.Entries.Should().HaveCount(2).And.Subject.First();
        entry.Level.Should().Be(LogLevel.Information);
        entry.Text.Should().Contain("2 Empfänger, 2 Anhänge, 1024 Bytes");
        _logger.AllText.Should().NotContainAny(
            "@", TestMails.Subject, TestMails.Body, "Muster", "Geheim", "Zweiter", "kaputt", "Offerte");
    }

    [Fact]
    public async Task Festgehalten_werden_hoechstens_die_letzten_Mails()
    {
        for (var index = 0; index <= RecordingMailSender.Capacity; index++)
        {
            await _sender.SendAsync(TestMails.Valid(subject: $"Nr. {index}"), CancellationToken.None);
        }

        _sender.Sent.Should().HaveCount(RecordingMailSender.Capacity);
        _sender.Sent[0].Subject.Should().Be("Nr. 1");

        _sender.Clear();
        _sender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_Abbruch_wirft_und_haelt_nichts_fest()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var act = () => _sender.SendAsync(TestMails.Valid(), cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _sender.Sent.Should().BeEmpty();
    }
}
