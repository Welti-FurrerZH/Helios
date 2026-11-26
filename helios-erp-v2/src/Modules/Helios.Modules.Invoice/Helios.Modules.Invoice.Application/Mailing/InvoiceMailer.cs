using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Invoice.Application.Mailing;

/// <summary>Vorschlag der Mail einer Rechnung für den Dialog «Mailen» (Entwurf «Rechnung» 5.8).</summary>
/// <param name="InvoiceId">Die Rechnung.</param>
/// <param name="TemplateId">Die Druckvorlage, deren Mailtext vorgeschlagen ist (die gewählte, sonst die Vorgabe des Bereichs); <c>null</c>, wenn es keine gibt.</param>
/// <param name="TemplateName">Bezeichnung der Druckvorlage; leer ohne.</param>
/// <param name="To">Vorgeschlagene Empfänger: E-Mail des Kontakts, sonst der Rechnungsadresse; leer, wenn keine bekannt ist.</param>
/// <param name="Subject">Betreff «Rechnung {Nr}» in der Sprache der Rechnung.</param>
/// <param name="Body">Mailtext der Vorlage (formatierter Text) mit ersetzten Marken; leer ohne Mailtext.</param>
/// <param name="SenderMode"><c>shared</c>: Vorgabe-Absender des Servers mit Antwort an den Sachbearbeiter; <c>clerk</c>: Absender ist der Sachbearbeiter.</param>
/// <param name="From">Absender, wenn er feststeht (Sachbearbeiter); leer = Vorgabe-Absender des Servers.</param>
/// <param name="ReplyTo">Antwortadresse; <c>null</c> ohne.</param>
/// <param name="AttachmentFileName">Dateiname des PDF-Anhangs («Rechnung-{Nr}.pdf»).</param>
/// <param name="Unresolved">Marken ohne Wert oder unbekannt; sie stehen im Text und müssen vor dem Senden ersetzt werden.</param>
/// <param name="Split">Marken, die durch Formatierung zerrissen sind.</param>
/// <param name="Warnings">Hinweise (z. B. was beim Lesen der Rechnung fehlte).</param>
public sealed record InvoiceMailProposalDto(
    Guid InvoiceId,
    Guid? TemplateId,
    string TemplateName,
    IReadOnlyList<string> To,
    string Subject,
    string Body,
    string SenderMode,
    string From,
    string? ReplyTo,
    string AttachmentFileName,
    IReadOnlyList<string> Unresolved,
    IReadOnlyList<string> Split,
    IReadOnlyList<string> Warnings)
{
    /// <summary>Nur Anzahlen: Adressen und Text gehören in kein Protokoll.</summary>
    public override string ToString() => $"{nameof(InvoiceMailProposalDto)} {{ Empfänger = {To?.Count ?? 0} }}";
}

/// <summary>Ergebnis des Versands.</summary>
/// <param name="RecipientCount">Anzahl Empfänger.</param>
/// <param name="AttachmentFileName">Dateiname des PDF-Anhangs.</param>
/// <param name="Warnings">Hinweise des Drucks bzw. der Ablage.</param>
public sealed record InvoiceMailSentDto(int RecipientCount, string AttachmentFileName, IReadOnlyList<string> Warnings);

/// <summary>
/// Mail der Rechnung ohne Rechteprüfung (benutzt von den Befehlen dieses Pakets und von der
/// Sammelmail der Serie, Paket R5). Der Aufrufer prüft das Recht.
/// </summary>
public interface IInvoiceMailer
{
    /// <summary>
    /// Vorschlag der Mail: Empfänger, Betreff, Mailtext der Druckvorlage mit ersetzten Marken,
    /// Absender, Dateiname des Anhangs. Nur für definitive Rechnungen. Ohne <paramref name="templateId"/>
    /// gilt die erste Vorlage «Rechnung» des Bereichs, sonst die erste für alle Bereiche; welche es
    /// war, nennt <see cref="InvoiceMailProposalDto.TemplateId"/>.
    /// </summary>
    Task<Result<InvoiceMailProposalDto>> ProposeAsync(Guid invoiceId, Guid? templateId, CancellationToken ct);

    /// <summary>
    /// Sendet die Mail mit dem Beleg der Rechnung als PDF-Anhang über <see cref="IMailSender"/> und
    /// trägt «gemailt» mit den Empfängern ins Journal der Rechnung ein. Der Eintrag wird mit dem
    /// Befehl des Aufrufers gespeichert (<c>UnitOfWorkBehavior</c>): Der Aufruf gehört in einen Befehl.
    /// </summary>
    /// <param name="invoiceId">Die Rechnung (Status 45).</param>
    /// <param name="templateId">Druckvorlage für ein PDF, das noch nicht abgelegt ist; <c>null</c> = ohne.</param>
    /// <param name="to">Empfänger, je Eintrag eine Adresse.</param>
    /// <param name="subject">Betreff (reiner Text).</param>
    /// <param name="body">Text (formatierter Text); er wird geprüft.</param>
    /// <param name="ct">Abbruchsignal.</param>
    Task<Result<InvoiceMailSentDto>> SendAsync(Guid invoiceId, Guid? templateId, IReadOnlyList<string> to, string subject, string body, CancellationToken ct);
}

/// <summary>Fehler der Mail der Rechnung.</summary>
public static class InvoiceMailErrors
{
    /// <summary>Regelname: In Betreff oder Text stehen noch Marken.</summary>
    public const string PlaceholdersRemainRule = "invoice.mail.placeholders_remain";

    /// <summary>Regelname: Die Druckvorlage gehört zu einem anderen Dokument.</summary>
    public const string TemplateUsageRule = InvoicePrintErrors.TemplateUsageRule;

    /// <summary>Regelname: Das PDF hat keinen Briefkopf (Drucklayout nicht lesbar) und geht nicht hinaus.</summary>
    public const string WithoutLayoutRule = "invoice.mail.pdf_without_layout";

    /// <summary>Meldung zu <see cref="WithoutLayoutRule"/>.</summary>
    public const string WithoutLayoutMessage =
        "Das PDF der Rechnung hat keinen Briefkopf, weil das Drucklayout nicht lesbar ist. Die Mail wurde nicht gesendet; bitte später erneut senden.";

    public static BusinessRuleError PlaceholdersRemain(IReadOnlyList<string> names)
    {
        var error = new BusinessRuleError(
            $"In Betreff oder Text stehen noch Marken ohne Wert: {InvoicePlaceholders.Tokens(names)}. Bitte ersetzen oder entfernen.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, PlaceholdersRemainRule);
        return error;
    }

    /// <summary>Fehler <see cref="WithoutLayoutRule"/> (Nachzug N1, zahlteil/B5).</summary>
    public static BusinessRuleError WithoutLayout()
    {
        var error = new BusinessRuleError(WithoutLayoutMessage);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, WithoutLayoutRule);
        return error;
    }
}

/// <summary>Umsetzung von <see cref="IInvoiceMailer"/> (Entwurf 5.8).</summary>
public sealed class InvoiceMailer(
    IInvoiceRepository invoices,
    IInvoicePrintModelLoader loader,
    IInvoiceTemplateSource templates,
    IInvoiceMailTexts mailTexts,
    IInvoicePdfArchive pdfs,
    IInvoiceOrganisation organisation,
    IMailSender mailSender,
    InvoiceMailSettings settings,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IInvoiceMailer
{
    /// <inheritdoc />
    public async Task<Result<InvoiceMailProposalDto>> ProposeAsync(Guid invoiceId, Guid? templateId, CancellationToken ct)
    {
        var source = await loader.LoadAsync(invoiceId, false, ct);
        if (source.IsFailed)
        {
            return Result.Fail<InvoiceMailProposalDto>(source.Errors);
        }

        if (!source.Value.IsFinal)
        {
            return Result.Fail<InvoiceMailProposalDto>(InvoicePrintErrors.NotFinal());
        }

        var model = source.Value.Model;
        var warnings = new List<string>(source.Value.Warnings);

        var templateName = string.Empty;
        var fill = new InvoiceMailFill(string.Empty, [], []);
        var chosen = templateId is { } value && value != Guid.Empty
            ? value
            : await DefaultTemplateAsync(source.Value.DepartmentId, ct);
        if (chosen is { } wanted)
        {
            var content = await templates.GetContentAsync(wanted, model.Language, ct);
            if (content.IsFailed)
            {
                return Result.Fail<InvoiceMailProposalDto>(content.Errors);
            }

            if (!InvoicePdfBuilder.TemplateUsages.Contains(content.Value.Usage, StringComparer.Ordinal))
            {
                return Result.Fail<InvoiceMailProposalDto>(InvoicePrintErrors.TemplateNotForInvoices(content.Value.Name));
            }

            templateName = content.Value.Name;
            var text = await MailTextAsync(content.Value, model.Language, warnings, ct);
            fill = InvoiceMailComposer.Fill(text, model);
        }
        else
        {
            warnings.Add("Für den Bereich gibt es keine Druckvorlage «Rechnung» und damit keinen Mailtext; der Text ist leer.");
        }

        var recipient = model.RecipientEmail.Trim();
        if (recipient.Length == 0)
        {
            warnings.Add("Für die Rechnungsadresse ist keine E-Mail hinterlegt; bitte den Empfänger eingeben.");
        }

        var sender = InvoiceMailComposer.Sender(settings, model.Clerk?.Email);
        if (sender.ReplyTo is null && !settings.SendAsClerk)
        {
            warnings.Add("Für den Sachbearbeiter ist keine E-Mail bekannt; Antworten gehen an den Absender des Servers.");
        }

        return Result.Ok(new InvoiceMailProposalDto(
            model.InvoiceId,
            chosen,
            templateName,
            recipient.Length > 0 ? [recipient] : [],
            InvoiceMailComposer.Subject(model),
            fill.Body,
            InvoiceMailComposer.SenderMode(settings),
            sender.From,
            sender.ReplyTo,
            InvoicePrintComposer.FileName(model),
            fill.Unresolved,
            fill.Split,
            warnings));
    }

    /// <inheritdoc />
    public async Task<Result<InvoiceMailSentDto>> SendAsync(
        Guid invoiceId,
        Guid? templateId,
        IReadOnlyList<string> to,
        string subject,
        string body,
        CancellationToken ct)
    {
        var invoice = await invoices.GetByIdAsync(InvoiceDocumentId.From(invoiceId), ct);
        if (invoice is null)
        {
            return Result.Fail<InvoiceMailSentDto>(InvoicePrintErrors.InvoiceNotFound(invoiceId));
        }

        if (!invoice.IsFinal || invoice.IsLegacy)
        {
            return Result.Fail<InvoiceMailSentDto>(InvoicePrintErrors.NotFinal());
        }

        var recipients = InvoiceMailComposer.Recipients(to);
        if (recipients.Count == 0)
        {
            return Result.Fail<InvoiceMailSentDto>(new ValidationError(nameof(to), "Bitte mindestens einen Empfänger eingeben."));
        }

        var subjectLine = InvoiceMailComposer.SubjectLine(subject);
        if (subjectLine.Length == 0)
        {
            return Result.Fail<InvoiceMailSentDto>(new ValidationError(nameof(subject), "Bitte einen Betreff eingeben."));
        }

        var text = RichText.Sanitize(body);
        if (RichText.IsEmpty(text))
        {
            return Result.Fail<InvoiceMailSentDto>(new ValidationError(nameof(body), "Bitte einen Text eingeben."));
        }

        var remaining = InvoiceMailComposer.RemainingPlaceholders(subjectLine, text);
        if (remaining.Count > 0)
        {
            return Result.Fail<InvoiceMailSentDto>(InvoiceMailErrors.PlaceholdersRemain(remaining));
        }

        // Angehängt wird der Beleg: das beim Abschliessen abgelegte PDF (fehlt es, wird es erzeugt und abgelegt).
        var pdf = await pdfs.GetAsync(invoiceId, templateId, false, ct);
        if (pdf.IsFailed)
        {
            return Result.Fail<InvoiceMailSentDto>(pdf.Errors);
        }

        // Berichtigt (Nachzug N1, Nachprüfung C-zahlteil Punkt 4): Ohne lesbares Drucklayout fehlt dem PDF
        // der Briefkopf; es ist kein vollständiger Beleg und wird nicht abgelegt. Es geht auch nicht als
        // Rechnung an den Kunden, sonst stünde «gemailt» im Journal für ein unvollständiges Dokument.
        if (pdf.Value.IsWithoutLayout)
        {
            return Result.Fail<InvoiceMailSentDto>(InvoiceMailErrors.WithoutLayout());
        }

        var sender = InvoiceMailComposer.Sender(settings, await ClerkEmailAsync(invoice.ResponsibleUserId, ct));
        var message = new MailMessage(
            sender.From,
            sender.ReplyTo,
            recipients,
            subjectLine,
            InvoiceMailComposer.HtmlDocument(text, invoice.Language),
            [new MailAttachment(pdf.Value.FileName, InvoiceMailComposer.PdfContentType, pdf.Value.Content)]);
        var sent = await mailSender.SendAsync(message, ct);
        if (sent.IsFailed)
        {
            return Result.Fail<InvoiceMailSentDto>(sent.Errors);
        }

        invoice.AddJournal(
            InvoiceJournalKind.Mailed,
            clock.UtcNow,
            currentUser.Id?.Value,
            $"Gemailt an {string.Join(", ", recipients)}, Anhang «{pdf.Value.FileName}»");

        return Result.Ok(new InvoiceMailSentDto(recipients.Count, pdf.Value.FileName, pdf.Value.Warnings));
    }

    /// <summary>
    /// Vorgabe ohne gewählte Vorlage (Sammelmail der Serie, Dialog ohne Auswahl): die erste Vorlage
    /// mit Verwendung «Rechnung» des Bereichs, sonst die erste «Rechnung» für alle Bereiche. Vorlagen
    /// für «alle Dokumente» gelten nur, wenn der Benutzer sie wählt.
    /// </summary>
    private async Task<Guid?> DefaultTemplateAsync(Guid? departmentId, CancellationToken ct)
    {
        var found = await templates.ListAsync(departmentId, ct);
        if (found.IsFailed)
        {
            return null;
        }

        var own = found.Value.Where(template => template.Usage == InvoicePdfBuilder.InvoiceUsage).ToList();
        return (own.FirstOrDefault(template => template.DepartmentId is not null) ?? own.FirstOrDefault())?.Id;
    }

    /// <summary>Der Mailtext, den die Druckvorlage nennt; fehlt er, ein Hinweis und ein leerer Text.</summary>
    private async Task<string> MailTextAsync(InvoiceTemplateContent content, string language, List<string> warnings, CancellationToken ct)
    {
        if (content.MailTextId is not { } mailTextId || mailTextId == Guid.Empty)
        {
            warnings.Add($"Die Druckvorlage «{content.Name}» nennt keinen Mailtext; der Text ist leer.");
            return string.Empty;
        }

        var mailText = await mailTexts.GetAsync(mailTextId, language, ct);
        if (mailText is null || RichText.IsEmpty(mailText.Body))
        {
            warnings.Add(mailTexts.IsAvailable
                ? $"Der Mailtext der Druckvorlage «{content.Name}» ist gelöscht oder leer; der Text ist leer."
                : "Die Mailtexte sind noch nicht angeschlossen; der Text ist leer.");
            return string.Empty;
        }

        return mailText.Body;
    }

    private async Task<string?> ClerkEmailAsync(Guid userId, CancellationToken ct)
    {
        if (userId == Guid.Empty)
        {
            return null;
        }

        var found = await organisation.GetUserContactsAsync([userId], ct);
        return found.FirstOrDefault(contact => contact.Id == userId)?.Email;
    }
}
