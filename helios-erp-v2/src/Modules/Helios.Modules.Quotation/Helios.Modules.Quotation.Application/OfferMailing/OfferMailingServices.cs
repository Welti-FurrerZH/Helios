using FluentResults;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.OfferMailing;

/// <summary>
/// Speichern innerhalb eines Laufs: Das Nachfassen speichert jede Offerte für sich, bevor es die
/// Mail sendet (F-22). Scheitert eine Offerte, verwirft es deren ungespeicherte Änderungen, damit
/// sie nicht mit der nächsten gespeichert werden.
/// </summary>
public interface IOfferMailingTransaction
{
    /// <summary>Speichert die offenen Änderungen des Moduls; ein Konflikt mit einer gleichzeitigen Änderung ist ein Fehler, keine Ausnahme.</summary>
    Task<Result> SaveAsync(CancellationToken ct);

    /// <summary>Verwirft alle noch nicht gespeicherten Änderungen des Moduls.</summary>
    void Discard();
}

/// <summary>Fehler von Mail und Nachfassen der Offerte.</summary>
public static class OfferMailErrors
{
    public const string TemplateWithoutMailTextRule = "quotation.offer_mail.template_without_mail_text";
    public const string PlaceholdersRemainRule = "quotation.offer_mail.placeholders_remain";
    public const string AlreadySentRule = "quotation.offer_follow_up.already_sent";

    public static NotFoundError OfferNotFound(Guid id) => new("Offerte", id);

    public static NotFoundError FollowUpNotFound(Guid id) => new("Nachfass-Mail", id);

    public static BusinessRuleError PlaceholdersRemain(IEnumerable<string> names) =>
        Rule(
            PlaceholdersRemainRule,
            $"Betreff oder Text enthalten noch Platzhalter: {OfferMailComposer.Tokens(names)}. Bitte ersetzen oder entfernen.");

    public static BusinessRuleError AlreadySent() =>
        Rule(AlreadySentRule, "Die Nachfass-Mail ist bereits gesendet.");

    private static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>Die Meldungen von Fehlern für Protokoll und Anzeige (sie enthalten keine Adressen).</summary>
    public static string Messages(IEnumerable<IError> errors)
    {
        var text = string.Join(" ", errors.Select(error => error.Message).Where(message => !string.IsNullOrWhiteSpace(message)).Distinct());
        return text.Length > 0 ? text : "Unbekannter Fehler.";
    }
}

/// <summary>
/// Sendet die Mail eines Eintrags im Ausgang des Nachfassens und hält das Ergebnis am Eintrag fest
/// (Versuch, Zeitpunkt, Meldung). Gespeichert wird vom Aufrufer.
/// </summary>
public sealed class OfferFollowUpDispatcher(
    IMailSender mailSender,
    IOfferPdfBuilder pdfBuilder,
    IOfferRepository offers,
    OfferFollowUpSettings settings,
    IDateTimeProvider clock)
{
    /// <summary>
    /// Sendet die Mail. Ist die Kopie inzwischen gelöscht, wird der Eintrag aufgegeben. Liegt ein
    /// PDF bei, wird es jetzt aus dem gespeicherten Stand der Kopie erzeugt.
    /// </summary>
    /// <returns><c>true</c>, wenn der Mailserver die Mail angenommen hat (oder sie schon gesendet war).</returns>
    public async Task<bool> SendAsync(OfferFollowUp entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.CanSend)
        {
            return true;
        }

        if (!await offers.ExistsAsync(entry.CopyOfferId, ct))
        {
            entry.RecordFailure(clock.UtcNow, "Die Nachfass-Kopie ist gelöscht; die Mail wird nicht mehr gesendet.", settings.MaxAttempts, giveUp: true);
            return false;
        }

        var attachments = new List<MailAttachment>();
        if (entry.AttachmentTemplateId is { } templateId)
        {
            var pdf = await pdfBuilder.BuildAsync(entry.CopyOfferId, templateId, ct);
            if (pdf.IsFailed)
            {
                entry.RecordFailure(clock.UtcNow, "Das PDF der Offerte lässt sich nicht erstellen: " + OfferMailErrors.Messages(pdf.Errors), settings.MaxAttempts);
                return false;
            }

            attachments.Add(new MailAttachment(pdf.Value.FileName, OfferMailComposer.PdfContentType, pdf.Value.Content));
        }

        var message = new MailMessage(
            entry.Sender,
            entry.ReplyTo,
            [entry.Recipient],
            entry.Subject,
            OfferMailComposer.HtmlDocument(entry.Body, entry.Language),
            attachments);
        var sent = await mailSender.SendAsync(message, ct);
        if (sent.IsSuccess)
        {
            entry.RecordSent(clock.UtcNow);
            return true;
        }

        entry.RecordFailure(clock.UtcNow, OfferMailErrors.Messages(sent.Errors), settings.MaxAttempts);
        return false;
    }
}
