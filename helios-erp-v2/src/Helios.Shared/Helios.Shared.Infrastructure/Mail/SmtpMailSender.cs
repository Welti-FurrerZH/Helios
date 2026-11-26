using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using FluentResults;
using Helios.Shared.Application.Abstractions;
using Microsoft.Extensions.Logging;
using MailMessage = Helios.Shared.Application.Abstractions.MailMessage;
using NetMailMessage = System.Net.Mail.MailMessage;

namespace Helios.Shared.Infrastructure.Mail;

/// <summary>
/// Sendet über SMTP mit <c>System.Net.Mail</c> (Vorarbeit V-08). Jeder Versand öffnet eine
/// eigene Verbindung; die Klasse hält keinen Zustand und darf als Singleton laufen.
/// </summary>
/// <remarks>
/// Das Passwort wird erst beim Senden gelesen (<see cref="MailOptions.PasswordKey"/>) und geht nur
/// an den Mailserver. Ins Protokoll kommen Anzahlen, der Typ eines Fehlers und der SMTP-Status;
/// nie Adressen, Betreff, Text, Anhänge oder die Meldung einer Ausnahme, weil Antworten des
/// Servers Adressen enthalten können.
/// </remarks>
public sealed class SmtpMailSender : IMailSender
{
    private readonly MailOptions _options;
    private readonly Func<string?> _readPassword;
    private readonly ILogger<SmtpMailSender> _logger;

    /// <summary>Erzeugt den Versand.</summary>
    /// <param name="options">Geprüfte Einstellungen mit eingetragenem Mailserver.</param>
    /// <param name="readPassword">Liest das Passwort aus dem Geheimnisspeicher; wird nur mit Benutzername aufgerufen.</param>
    /// <param name="logger">Protokoll.</param>
    public SmtpMailSender(MailOptions options, Func<string?> readPassword, ILogger<SmtpMailSender> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(readPassword);
        ArgumentNullException.ThrowIfNull(logger);
        if (!options.HasServer)
        {
            throw new ArgumentException("Für den Versand über SMTP muss ein Mailserver eingetragen sein.", nameof(options));
        }

        _options = options;
        _readPassword = readPassword;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<Result> SendAsync(MailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var prepared = MailMessageRules.Prepare(message, _options);
        if (prepared.IsFailed)
        {
            _logger.LogWarning("Mail nicht gesendet: {ErrorCount} Prüfungen nicht bestanden.", prepared.Errors.Count);
            return prepared.ToResult();
        }

        var mail = prepared.Value;
        using var netMessage = CreateMessage(mail);
        using var client = CreateClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);

        try
        {
            // SmtpClient.Timeout gilt nur für das synchrone Senden; hier begrenzt das Abbruchsignal.
            await client.SendMailAsync(netMessage, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Mail nicht gesendet: Zeitlimit von {TimeoutSeconds} s überschritten.", _options.Timeout.TotalSeconds);
            return Result.Fail(MailErrors.Timeout());
        }
        catch (SmtpFailedRecipientException exception)
        {
            _logger.LogWarning(
                "Mail nicht gesendet: Der Mailserver hat Empfänger abgelehnt ({ErrorType}, SMTP-Status {StatusCode}).",
                exception.GetType().Name,
                (int)exception.StatusCode);
            return Result.Fail(MailErrors.RecipientRejected());
        }
        catch (SmtpException exception)
        {
            _logger.LogWarning(
                "Mail nicht gesendet: {ErrorType}, SMTP-Status {StatusCode}.",
                exception.GetType().Name,
                (int)exception.StatusCode);
            return Result.Fail(MailErrors.SendFailed());
        }
        catch (Exception exception) when (exception is IOException or SocketException or AuthenticationException or InvalidOperationException)
        {
            _logger.LogWarning("Mail nicht gesendet: {ErrorType}.", exception.GetType().Name);
            return Result.Fail(MailErrors.SendFailed());
        }

        _logger.LogInformation(
            "Mail gesendet: {RecipientCount} Empfänger, {AttachmentCount} Anhänge, {AttachmentBytes} Bytes.",
            mail.To.Count,
            mail.Attachments.Count,
            mail.Attachments.Sum(attachment => (long)attachment.Content.Length));
        return Result.Ok();
    }

    /// <summary>
    /// Baut aus einer geprüften Mail (<see cref="MailMessageRules.Prepare"/>) die Nachricht für
    /// <c>System.Net.Mail</c>: HTML-Text, Kopfzeilen und Anhänge in UTF-8. Jede Adresse wird
    /// einzeln eingetragen, nie als Liste gelesen.
    /// </summary>
    /// <param name="prepared">Die geprüfte Mail.</param>
    /// <returns>Die Nachricht; der Aufrufer gibt sie frei.</returns>
    public static NetMailMessage CreateMessage(MailMessage prepared)
    {
        ArgumentNullException.ThrowIfNull(prepared);

        var message = new NetMailMessage
        {
            From = new MailAddress(prepared.From),
            Subject = prepared.Subject,
            SubjectEncoding = Encoding.UTF8,
            Body = prepared.HtmlBody,
            BodyEncoding = Encoding.UTF8,
            HeadersEncoding = Encoding.UTF8,
            IsBodyHtml = true,
        };

        try
        {
            if (!string.IsNullOrEmpty(prepared.ReplyTo))
            {
                message.ReplyToList.Add(new MailAddress(prepared.ReplyTo));
            }

            foreach (var recipient in prepared.To)
            {
                message.To.Add(new MailAddress(recipient));
            }

            foreach (var attachment in prepared.Attachments)
            {
                var part = new Attachment(new MemoryStream(attachment.Content, writable: false), attachment.FileName, attachment.ContentType)
                {
                    NameEncoding = Encoding.UTF8,
                };
                if (part.ContentDisposition is { } disposition)
                {
                    disposition.FileName = attachment.FileName;
                }

                message.Attachments.Add(part);
            }

            return message;
        }
        catch
        {
            message.Dispose();
            throw;
        }
    }

    private SmtpClient CreateClient()
    {
        var client = new SmtpClient(_options.Host, _options.Port)
        {
            DeliveryMethod = SmtpDeliveryMethod.Network,
            EnableSsl = _options.EnableSsl,
            UseDefaultCredentials = false,
            Timeout = (int)_options.Timeout.TotalMilliseconds,
        };

        if (_options.UserName.Length > 0)
        {
            client.Credentials = new NetworkCredential(_options.UserName, _readPassword());
        }

        return client;
    }
}
