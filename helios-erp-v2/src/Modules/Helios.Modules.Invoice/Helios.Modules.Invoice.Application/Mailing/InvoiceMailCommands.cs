using FluentResults;
using FluentValidation;
using Helios.Modules.Invoice.Application.Common;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Application.Mailing;

// ---------------------------------------------------------------------------
// Mail der Rechnung: Vorschlag und Versand (Entwurf «Rechnung» 5.8 und 8.4)
// ---------------------------------------------------------------------------

/// <summary>
/// Vorschlag der Mail einer definitiven Rechnung: Empfänger (E-Mail des Kontakts, sonst der
/// Rechnungsadresse), Betreff «Rechnung {Nr}», Mailtext der Druckvorlage mit ersetzten Marken
/// (<c>[[BriefAnrede]]</c>, <c>[[Sachbearbeiter]]</c>, <c>[[TelDirekt]]</c>, <c>[[EMail]]</c>,
/// <c>[[Zahlungskondition]]</c>, <c>[[RechnungNr]]</c> …), Absender und Name des PDF-Anhangs. Der
/// Benutzer ändert ihn im Dialog und sendet mit <see cref="SendInvoiceMail"/>. Verlangt das
/// Änderungsrecht der Rechnung.
/// </summary>
/// <param name="TemplateId">Druckvorlage, deren Mailtext vorgeschlagen wird; <c>null</c> = die erste Vorlage «Rechnung» des Bereichs.</param>
public sealed record GetInvoiceMailProposal(Guid Id, Guid? TemplateId) : IQuery<InvoiceMailProposalDto>;

public sealed class GetInvoiceMailProposalValidator : AbstractValidator<GetInvoiceMailProposal>
{
    public GetInvoiceMailProposalValidator()
    {
        RuleFor(query => query.Id).NotEmpty();
    }
}

public sealed class GetInvoiceMailProposalHandler(IInvoiceMailer mailer, ICurrentUser currentUser)
    : IQueryHandler<GetInvoiceMailProposal, InvoiceMailProposalDto>
{
    public async Task<Result<InvoiceMailProposalDto>> Handle(GetInvoiceMailProposal query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(InvoicePermissions.Edit))
        {
            return Result.Fail<InvoiceMailProposalDto>(ForbiddenError.MissingPermission(InvoicePermissions.Edit));
        }

        return await mailer.ProposeAsync(query.Id, query.TemplateId, cancellationToken);
    }
}

/// <summary>
/// Sendet die Mail einer definitiven Rechnung (Status 45) aus dem Dialog «Mailen»: Anhang ist der
/// Beleg «Rechnung-{Nr}.pdf», gesendet wird über <see cref="IMailSender"/>, das Journal der Rechnung
/// erhält «gemailt» mit den Empfängern. Absender nach <see cref="InvoiceMailSettings"/> (wie die
/// Offerte, Register C-042). Verlangt das Änderungsrecht der Rechnung.
/// </summary>
/// <param name="TemplateId">Druckvorlage für ein PDF, das noch nicht abgelegt ist; <c>null</c> = ohne.</param>
/// <param name="To">Empfänger, je Eintrag eine Adresse.</param>
/// <param name="Subject">Betreff (reiner Text).</param>
/// <param name="Body">Text (formatierter Text); er wird geprüft.</param>
public sealed record SendInvoiceMail(Guid Id, Guid? TemplateId, IReadOnlyList<string> To, string Subject, string Body)
    : ICommand<InvoiceMailSentDto>
{
    /// <summary>Nur die Anzahl: Adressen, Betreff und Text gehören in kein Protokoll.</summary>
    public override string ToString() => $"{nameof(SendInvoiceMail)} {{ Id = {Id}, Empfänger = {To?.Count ?? 0} }}";
}

public sealed class SendInvoiceMailValidator : AbstractValidator<SendInvoiceMail>
{
    /// <summary>Höchstzahl der Empfänger im Dialog.</summary>
    public const int MaxRecipients = 20;

    /// <summary>Höchstlänge einer Empfängeradresse.</summary>
    public const int AddressMaxLength = 320;

    /// <summary>Höchstlänge des Texts.</summary>
    public const int BodyMaxLength = 100_000;

    public SendInvoiceMailValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.To)
            .NotNull().WithMessage("Bitte mindestens einen Empfänger eingeben.")
            .Must(to => to is { Count: > 0 } && to.Any(entry => !string.IsNullOrWhiteSpace(entry)))
            .WithMessage("Bitte mindestens einen Empfänger eingeben.")
            .Must(to => to is null || to.Count <= MaxRecipients)
            .WithMessage($"Höchstens {MaxRecipients} Empfänger.");
        RuleForEach(command => command.To)
            .MaximumLength(AddressMaxLength).WithMessage("Eine Empfängeradresse ist zu lang.");
        RuleFor(command => command.Subject)
            .NotEmpty().WithMessage("Bitte einen Betreff eingeben.")
            .MaximumLength(InvoiceMailComposer.SubjectMaxLength);
        RuleFor(command => command.Body)
            .NotNull()
            .MaximumLength(BodyMaxLength);
    }
}

public sealed class SendInvoiceMailHandler(IInvoiceMailer mailer, ICurrentUser currentUser)
    : ICommandHandler<SendInvoiceMail, InvoiceMailSentDto>
{
    public async Task<Result<InvoiceMailSentDto>> Handle(SendInvoiceMail command, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(InvoicePermissions.Edit))
        {
            return Result.Fail<InvoiceMailSentDto>(ForbiddenError.MissingPermission(InvoicePermissions.Edit));
        }

        return await mailer.SendAsync(command.Id, command.TemplateId, command.To, command.Subject, command.Body, cancellationToken);
    }
}
