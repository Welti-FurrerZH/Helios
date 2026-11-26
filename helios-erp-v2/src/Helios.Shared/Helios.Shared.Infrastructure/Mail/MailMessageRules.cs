using System.Globalization;
using System.Net.Mime;
using System.Text;
using FluentResults;
using Helios.Shared.Application.Abstractions;

namespace Helios.Shared.Infrastructure.Mail;

/// <summary>
/// Prüfungen vor dem Senden, für jede Umsetzung von <see cref="IMailSender"/> dieselben.
/// </summary>
public static class MailMessageRules
{
    /// <summary>Höchstlänge des Betreffs.</summary>
    public const int MaxSubjectLength = 255;

    /// <summary>Höchstlänge eines Dateinamens nach der Bereinigung.</summary>
    public const int MaxFileNameLength = 150;

    /// <summary>MIME-Typ eines Anhangs ohne Angabe.</summary>
    public const string DefaultContentType = "application/octet-stream";

    private const int MaxExtensionLength = 20;

    /// <summary>Zeichen, die in Dateinamen unter Windows unzulässig sind; ersetzt durch «_».</summary>
    private const string InvalidFileNameCharacters = "<>:\"/\\|?*";

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// Prüft eine Mail und liefert sie so, wie sie gesendet wird: Absender eingesetzt, Adressen
    /// ohne umgebende Leerzeichen, Dateinamen bereinigt, MIME-Typen ergänzt.
    /// </summary>
    /// <param name="message">Die Mail.</param>
    /// <param name="options">Die Einstellungen des Mailversands.</param>
    /// <returns>Die bereinigte Mail oder alle gefundenen Fehler.</returns>
    public static Result<MailMessage> Prepare(MailMessage message, MailOptions options)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<IError>();
        var from = PrepareSender(message.From, options, errors);
        var replyTo = PrepareReplyTo(message.ReplyTo, errors);
        var to = PrepareRecipients(message.To, options, errors);
        var subject = PrepareSubject(message.Subject, errors);
        if (message.HtmlBody is null)
        {
            errors.Add(MailErrors.Required(nameof(MailMessage.HtmlBody), "Der Text der Mail fehlt."));
        }

        var attachments = PrepareAttachments(message.Attachments, options, errors);

        return errors.Count > 0
            ? Result.Fail<MailMessage>(errors)
            : Result.Ok(new MailMessage(from, replyTo, to, subject, message.HtmlBody ?? string.Empty, attachments));
    }

    /// <summary>
    /// Bereinigt einen Dateinamen: ohne Pfad, Steuerzeichen und unter Windows unzulässige Zeichen
    /// (ersetzt durch «_»), ohne Punkte und Leerzeichen am Anfang und Ende, höchstens
    /// <see cref="MaxFileNameLength"/> Zeichen mit erhaltener Endung, nie ein reservierter
    /// Gerätename. Bleibt nichts übrig: <c>Anhang-&lt;Nummer&gt;</c>.
    /// </summary>
    /// <param name="fileName">Der Dateiname, wie ihn der Aufrufer nennt.</param>
    /// <param name="index">Stelle des Anhangs, ab 0.</param>
    /// <returns>Der bereinigte Dateiname.</returns>
    public static string SanitizeFileName(string? fileName, int index)
    {
        var name = fileName ?? string.Empty;
        var lastSeparator = name.LastIndexOfAny(['/', '\\']);
        if (lastSeparator >= 0)
        {
            name = name[(lastSeparator + 1)..];
        }

        var builder = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            builder.Append(MailAddressRules.IsLineBreakOrControl(character) || InvalidFileNameCharacters.Contains(character)
                ? '_'
                : character);
        }

        name = TrimDotsAndSpaces(builder.ToString());
        if (name.Length > MaxFileNameLength)
        {
            name = TrimDotsAndSpaces(Shorten(name));
        }

        if (name.Length == 0)
        {
            return $"Anhang-{index + 1}";
        }

        var stem = name.Split('.')[0].TrimEnd();
        return ReservedDeviceNames.Contains(stem) ? "_" + name : name;
    }

    private static string PrepareSender(string? from, MailOptions options, List<IError> errors)
    {
        var text = string.IsNullOrWhiteSpace(from) ? options.DefaultFrom : from.Trim();
        if (text.Length == 0)
        {
            errors.Add(MailErrors.Required(nameof(MailMessage.From), "Es ist kein Absender angegeben und kein Vorgabe-Absender eingetragen."));
            return string.Empty;
        }

        if (!MailAddressRules.TryParse(text, out var address))
        {
            errors.Add(MailErrors.InvalidFormat(nameof(MailMessage.From), "Der Absender ist keine gültige Mailadresse."));
            return string.Empty;
        }

        if (!options.IsAllowedSender(address))
        {
            errors.Add(MailErrors.SenderNotAllowed());
            return string.Empty;
        }

        return text;
    }

    private static string? PrepareReplyTo(string? replyTo, List<IError> errors)
    {
        if (string.IsNullOrWhiteSpace(replyTo))
        {
            return null;
        }

        if (!MailAddressRules.TryParse(replyTo, out _))
        {
            errors.Add(MailErrors.InvalidFormat(nameof(MailMessage.ReplyTo), "Die Antwortadresse ist keine gültige Mailadresse."));
            return null;
        }

        return replyTo.Trim();
    }

    private static List<string> PrepareRecipients(IReadOnlyList<string>? to, MailOptions options, List<IError> errors)
    {
        var recipients = new List<string>();
        if (to is null || to.Count == 0)
        {
            errors.Add(MailErrors.Required(nameof(MailMessage.To), "Die Mail braucht mindestens einen Empfänger."));
            return recipients;
        }

        if (to.Count > options.MaxRecipients)
        {
            errors.Add(MailErrors.OutOfRange(nameof(MailMessage.To), $"Eine Mail darf höchstens {options.MaxRecipients} Empfänger haben."));
            return recipients;
        }

        for (var index = 0; index < to.Count; index++)
        {
            if (MailAddressRules.TryParse(to[index], out _))
            {
                recipients.Add(to[index].Trim());
            }
            else
            {
                errors.Add(MailErrors.InvalidFormat($"{nameof(MailMessage.To)}[{index}]", $"Der {index + 1}. Empfänger ist keine gültige Mailadresse."));
            }
        }

        return recipients;
    }

    private static string PrepareSubject(string? subject, List<IError> errors)
    {
        if (subject is null)
        {
            errors.Add(MailErrors.Required(nameof(MailMessage.Subject), "Der Betreff fehlt."));
            return string.Empty;
        }

        if (MailAddressRules.ContainsLineBreakOrControl(subject))
        {
            errors.Add(MailErrors.InvalidFormat(nameof(MailMessage.Subject), "Der Betreff darf keine Zeilenumbrüche oder Steuerzeichen enthalten."));
        }
        else if (subject.Length > MaxSubjectLength)
        {
            errors.Add(MailErrors.TooLong(nameof(MailMessage.Subject), $"Der Betreff darf höchstens {MaxSubjectLength} Zeichen lang sein."));
        }

        return subject.Trim();
    }

    private static List<MailAttachment> PrepareAttachments(IReadOnlyList<MailAttachment>? attachments, MailOptions options, List<IError> errors)
    {
        var prepared = new List<MailAttachment>();
        if (attachments is null || attachments.Count == 0)
        {
            return prepared;
        }

        if (attachments.Count > options.MaxAttachments)
        {
            errors.Add(MailErrors.OutOfRange(nameof(MailMessage.Attachments), $"Eine Mail darf höchstens {options.MaxAttachments} Anhänge haben."));
            return prepared;
        }

        long totalBytes = 0;
        for (var index = 0; index < attachments.Count; index++)
        {
            var attachment = attachments[index];
            var property = $"{nameof(MailMessage.Attachments)}[{index}]";
            if (attachment?.Content is null)
            {
                errors.Add(MailErrors.Required(property, $"Der {index + 1}. Anhang hat keinen Inhalt."));
                continue;
            }

            totalBytes += attachment.Content.Length;
            if (!TryNormalizeContentType(attachment.ContentType, out var contentType))
            {
                errors.Add(MailErrors.InvalidFormat($"{property}.{nameof(MailAttachment.ContentType)}", $"Der {index + 1}. Anhang hat keinen gültigen MIME-Typ."));
                continue;
            }

            prepared.Add(new MailAttachment(SanitizeFileName(attachment.FileName, index), contentType, attachment.Content));
        }

        if (totalBytes > options.MaxAttachmentBytes)
        {
            errors.Add(MailErrors.OutOfRange(
                nameof(MailMessage.Attachments),
                $"Die Anhänge sind zusammen grösser als erlaubt (höchstens {FormatMegabytes(options.MaxAttachmentBytes)} MB)."));
        }

        return prepared;
    }

    private static bool TryNormalizeContentType(string? value, out string contentType)
    {
        contentType = DefaultContentType;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        if (MailAddressRules.ContainsLineBreakOrControl(trimmed))
        {
            return false;
        }

        try
        {
            var parsed = new ContentType(trimmed);
            if (!parsed.MediaType.Contains('/'))
            {
                return false;
            }

            contentType = parsed.ToString();
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string TrimDotsAndSpaces(string value)
    {
        var start = 0;
        var end = value.Length;
        while (start < end && (value[start] == '.' || char.IsWhiteSpace(value[start])))
        {
            start++;
        }

        while (end > start && (value[end - 1] == '.' || char.IsWhiteSpace(value[end - 1])))
        {
            end--;
        }

        return value[start..end];
    }

    /// <summary>Kürzt auf <see cref="MaxFileNameLength"/> Zeichen und behält eine kurze Endung.</summary>
    private static string Shorten(string name)
    {
        var dot = name.LastIndexOf('.');
        var extension = dot > 0 && name.Length - dot <= MaxExtensionLength ? name[dot..] : string.Empty;
        var cut = MaxFileNameLength - extension.Length;
        if (char.IsHighSurrogate(name[cut - 1]))
        {
            cut--;
        }

        return name[..cut] + extension;
    }

    private static string FormatMegabytes(long bytes) =>
        (bytes / 1024d / 1024d).ToString("0.#", CultureInfo.InvariantCulture);
}
