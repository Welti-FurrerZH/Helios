using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Application.OfferMailing;

// ---------------------------------------------------------------------------
// Mail und Nachfassen der Offerte, Befehle (Entwurf «Offerte» 5.8, 5.9 und 8.5)
// ---------------------------------------------------------------------------

/// <summary>
/// Sendet die Offert-Mail aus dem Dialog «Mailen»: Der Server erzeugt das PDF mit der gewählten
/// Druckvorlage neu aus dem gespeicherten Stand (auf Wunsch dazu den Vertrag der Vorlage als
/// zweites PDF), sendet über <see cref="IMailSender"/> und schreibt
/// den Eintrag <c>Mailed</c> ins Journal (Entwurf 5.8; ersetzt Outlook und das Adressjournal
/// Kontext 10, Art 7). Absender nach <see cref="OfferMailSettings"/> (Register C-042). Verlangt das
/// Änderungsrecht; auch eine umgewandelte Offerte lässt sich mailen.
/// </summary>
/// <param name="To">Empfänger, je Eintrag eine Adresse.</param>
/// <param name="Subject">Betreff (reiner Text).</param>
/// <param name="Body">Text (formatierter Text); er wird geprüft.</param>
/// <param name="AttachContract">
/// Den Vertrag der Vorlage als zweites PDF anhängen (wie der Druck, <see cref="IOfferContractPdfBuilder"/>);
/// nennt die Vorlage keinen Vertrag, scheitert der Befehl mit <see cref="OfferPrintErrors.NoContractRule"/>.
/// </param>
public sealed record SendOfferMail(
    Guid OfferId,
    Guid TemplateId,
    IReadOnlyList<string> To,
    string Subject,
    string Body,
    bool AttachContract = false) : ICommand<OfferMailSentDto>;

public sealed class SendOfferMailValidator : AbstractValidator<SendOfferMail>
{
    /// <summary>Höchstzahl der Empfänger im Dialog.</summary>
    public const int MaxRecipients = 20;

    /// <summary>Höchstlänge des Texts.</summary>
    public const int BodyMaxLength = 100_000;

    public SendOfferMailValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.TemplateId).NotEmpty().WithMessage("Bitte eine Druckvorlage wählen.");
        RuleFor(command => command.To)
            .NotNull().WithMessage("Bitte mindestens einen Empfänger eingeben.")
            .Must(to => to is { Count: > 0 } && to.Any(entry => !string.IsNullOrWhiteSpace(entry)))
            .WithMessage("Bitte mindestens einen Empfänger eingeben.")
            .Must(to => to is null || to.Count <= MaxRecipients)
            .WithMessage($"Höchstens {MaxRecipients} Empfänger.");
        RuleForEach(command => command.To)
            .MaximumLength(OfferFollowUp.AddressMaxLength).WithMessage("Eine Empfängeradresse ist zu lang.");
        RuleFor(command => command.Subject)
            .NotEmpty().WithMessage("Bitte einen Betreff eingeben.")
            .MaximumLength(OfferMailComposer.SubjectMaxLength);
        RuleFor(command => command.Body)
            .NotNull()
            .MaximumLength(BodyMaxLength);
    }
}

public sealed class SendOfferMailHandler(
    IOfferRepository offers,
    IOfferPdfBuilder pdfBuilder,
    IOfferContractPdfBuilder contractBuilder,
    IOfferPeople people,
    IMailSender mailSender,
    IOfferJournal journal,
    OfferMailSettings settings,
    ICurrentUser currentUser)
    : ICommandHandler<SendOfferMail, OfferMailSentDto>
{
    public async Task<Result<OfferMailSentDto>> Handle(SendOfferMail command, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(OfferPermissions.Edit))
        {
            return Result.Fail<OfferMailSentDto>(ForbiddenError.MissingPermission(OfferPermissions.Edit));
        }

        var offer = await offers.GetByIdAsync(OfferId.From(command.OfferId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<OfferMailSentDto>(OfferMailErrors.OfferNotFound(command.OfferId));
        }

        var subject = MailSubject(command.Subject);
        var body = RichText.Sanitize(command.Body);
        if (RichText.IsEmpty(body))
        {
            return Result.Fail<OfferMailSentDto>(new ValidationError(nameof(SendOfferMail.Body), "Bitte einen Text eingeben."));
        }

        var remaining = OfferMailComposer.RemainingPlaceholders(subject, body);
        if (remaining.Count > 0)
        {
            return Result.Fail<OfferMailSentDto>(OfferMailErrors.PlaceholdersRemain(remaining));
        }

        var pdf = await pdfBuilder.BuildAsync(offer.Id, command.TemplateId, cancellationToken);
        if (pdf.IsFailed)
        {
            return Result.Fail<OfferMailSentDto>(pdf.Errors);
        }

        var attachments = new List<MailAttachment> { new(pdf.Value.FileName, OfferMailComposer.PdfContentType, pdf.Value.Content) };
        OfferPdf? contract = null;
        if (command.AttachContract)
        {
            // Der Vertrag der Vorlage wie im Druck als zweites PDF (Original LLQ:127-138).
            var built = await contractBuilder.BuildContractAsync(offer.Id, command.TemplateId, cancellationToken);
            if (built.IsFailed)
            {
                return Result.Fail<OfferMailSentDto>(built.Errors);
            }

            if (built.Value is null)
            {
                return Result.Fail<OfferMailSentDto>(OfferPrintErrors.NoContract());
            }

            contract = built.Value;
            attachments.Add(new MailAttachment(contract.FileName, OfferMailComposer.PdfContentType, contract.Content));
        }

        var recipients = command.To.Select(entry => entry.Trim()).Where(entry => entry.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var sender = OfferMailComposer.Sender(settings, await ClerkEmailAsync(offer.ClerkUserId, cancellationToken));
        var message = new MailMessage(
            sender.From,
            sender.ReplyTo,
            recipients,
            subject,
            OfferMailComposer.HtmlDocument(body, offer.Language),
            attachments);
        var sent = await mailSender.SendAsync(message, cancellationToken);
        if (sent.IsFailed)
        {
            return Result.Fail<OfferMailSentDto>(sent.Errors);
        }

        // Journal statt Adressjournal (Kontext 10, Art 7), bis es das Adressjournal im Modul Adressen gibt.
        var files = string.Join(", ", attachments.Select(attachment => $"«{attachment.FileName}»"));
        await journal.RecordAsync(
            offer.Id,
            OfferEventKind.Mailed,
            $"Gemailt an {string.Join(", ", recipients)}, {(attachments.Count > 1 ? "Anhänge" : "Anhang")} {files}",
            cancellationToken);

        IReadOnlyList<string> unresolved = contract is null ? pdf.Value.Unresolved : [.. pdf.Value.Unresolved.Union(contract.Unresolved, StringComparer.Ordinal)];
        IReadOnlyList<string> warnings = contract is null ? pdf.Value.Warnings : [.. pdf.Value.Warnings.Union(contract.Warnings, StringComparer.Ordinal)];
        return Result.Ok(new OfferMailSentDto(recipients.Count, pdf.Value.FileName, unresolved, warnings)
        {
            ContractFileName = contract?.FileName,
        });
    }

    /// <summary>Der Betreff einzeilig: Zeilenumbrüche aus der Eingabe werden zu Leerzeichen.</summary>
    private static string MailSubject(string? subject) =>
        string.Join(' ', (subject ?? string.Empty).Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();

    private async Task<string?> ClerkEmailAsync(Guid? clerkUserId, CancellationToken cancellationToken)
    {
        if (clerkUserId is not { } id || id == Guid.Empty)
        {
            return null;
        }

        var found = await people.FindManyAsync([id], cancellationToken);
        return found.IsSuccess
            ? found.Value.FirstOrDefault(person => person.UserId == id && person.HasContactDetails)?.Email
            : null;
    }
}

/// <summary>
/// Sendet eine noch nicht gesendete Nachfass-Mail sofort (Reiter «Nachfassen», «Erneut senden»).
/// Das Ergebnis des Versuchs steht am Eintrag, auch wenn er scheitert; der Befehl gelingt dann
/// trotzdem, damit der Versuch gespeichert wird. Verlangt das Änderungsrecht der Offerte.
/// </summary>
public sealed record RetryOfferFollowUp(Guid Id) : ICommand<OfferFollowUpDto>;

public sealed class RetryOfferFollowUpValidator : AbstractValidator<RetryOfferFollowUp>
{
    public RetryOfferFollowUpValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class RetryOfferFollowUpHandler(
    IOfferFollowUpRepository followUps,
    OfferFollowUpDispatcher dispatcher,
    ICurrentUser currentUser)
    : ICommandHandler<RetryOfferFollowUp, OfferFollowUpDto>
{
    public async Task<Result<OfferFollowUpDto>> Handle(RetryOfferFollowUp command, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(OfferPermissions.Edit))
        {
            return Result.Fail<OfferFollowUpDto>(ForbiddenError.MissingPermission(OfferPermissions.Edit));
        }

        var entry = await followUps.GetByIdAsync(OfferFollowUpId.From(command.Id), cancellationToken);
        if (entry is null)
        {
            return Result.Fail<OfferFollowUpDto>(OfferMailErrors.FollowUpNotFound(command.Id));
        }

        if (!entry.CanSend)
        {
            return Result.Fail<OfferFollowUpDto>(OfferMailErrors.AlreadySent());
        }

        await dispatcher.SendAsync(entry, cancellationToken);
        return Result.Ok(OfferFollowUpDto.From(entry));
    }
}
