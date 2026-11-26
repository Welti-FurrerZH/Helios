using FluentResults;
using Helios.Shared.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Shared.Infrastructure.Mail;

/// <summary>
/// Umsetzung ohne Mailserver (Entwicklung, Tests): prüft die Mail wie der Versand über SMTP und
/// hält sie nur im Speicher fest, statt sie zu senden.
/// </summary>
/// <remarks>
/// Festgehalten werden die letzten <see cref="Capacity"/> Mails, damit ein lange laufender
/// Entwicklungsserver nicht wächst. Ins Protokoll kommen nur Anzahlen und Grössen, keine
/// Adressen und keine Inhalte.
/// </remarks>
public sealed class RecordingMailSender : IMailSender
{
    /// <summary>So viele Mails bleiben festgehalten; ältere fallen weg.</summary>
    public const int Capacity = 100;

    private readonly MailOptions _options;
    private readonly ILogger<RecordingMailSender> _logger;
    private readonly Lock _gate = new();
    private readonly Queue<MailMessage> _sent = new();

    /// <summary>Erzeugt die Umsetzung.</summary>
    /// <param name="options">Einstellungen; geprüft wird nach denselben Regeln wie beim Senden.</param>
    /// <param name="logger">Protokoll.</param>
    public RecordingMailSender(MailOptions options, ILogger<RecordingMailSender> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        _options = options;
        _logger = logger;
    }

    /// <summary>Die festgehaltenen Mails, bereinigt wie zum Senden, die älteste zuerst.</summary>
    public IReadOnlyList<MailMessage> Sent
    {
        get
        {
            lock (_gate)
            {
                return [.. _sent];
            }
        }
    }

    /// <summary>Vergisst alle festgehaltenen Mails.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _sent.Clear();
        }
    }

    /// <inheritdoc />
    public Task<Result> SendAsync(MailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var prepared = MailMessageRules.Prepare(message, _options);
        if (prepared.IsFailed)
        {
            _logger.LogWarning("Mail nicht festgehalten: {ErrorCount} Prüfungen nicht bestanden.", prepared.Errors.Count);
            return Task.FromResult(prepared.ToResult());
        }

        var mail = prepared.Value;
        lock (_gate)
        {
            _sent.Enqueue(mail);
            while (_sent.Count > Capacity)
            {
                _sent.Dequeue();
            }
        }

        _logger.LogInformation(
            "Kein Mailserver eingetragen: Mail nicht gesendet, nur festgehalten ({RecipientCount} Empfänger, {AttachmentCount} Anhänge, {AttachmentBytes} Bytes).",
            mail.To.Count,
            mail.Attachments.Count,
            mail.Attachments.Sum(attachment => (long)attachment.Content.Length));
        return Task.FromResult(Result.Ok());
    }
}
