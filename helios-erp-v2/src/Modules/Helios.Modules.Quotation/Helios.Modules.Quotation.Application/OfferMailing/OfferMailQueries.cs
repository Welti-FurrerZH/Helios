using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Application.OfferMailing;

// ---------------------------------------------------------------------------
// Mail und Nachfassen der Offerte, Abfragen (Entwurf «Offerte» 5.8, 5.9 und 8.5)
// ---------------------------------------------------------------------------

/// <summary>
/// Entwurf der Offert-Mail: Empfänger, Betreff «Offerte {Nummer}», Text des Mailtexts der
/// Druckvorlage in der Sprache der Offerte (ersatzweise Deutsch) mit ersetzten Platzhaltern,
/// Absender und Name des PDF-Anhangs. Der Benutzer ändert ihn im Dialog und sendet mit
/// <see cref="SendOfferMail"/>. Original: <c>clsQuotation.SendMail</c> (<c>BL:723-755</c>) mit Outlook.
/// Verlangt das Leserecht der Offerte.
/// </summary>
public sealed record PrepareOfferMail(Guid OfferId, Guid TemplateId) : IQuery<OfferMailDraftDto>;

public sealed class PrepareOfferMailValidator : AbstractValidator<PrepareOfferMail>
{
    public PrepareOfferMailValidator()
    {
        RuleFor(query => query.OfferId).NotEmpty();
        RuleFor(query => query.TemplateId).NotEmpty().WithMessage("Bitte eine Druckvorlage wählen.");
    }
}

public sealed class PrepareOfferMailHandler(
    IOfferRepository offers,
    IOfferTemplateSource templates,
    IMailTextRepository mailTexts,
    IOfferPrintModelLoader printModels,
    OfferMailSettings settings,
    ICurrentUser currentUser)
    : IQueryHandler<PrepareOfferMail, OfferMailDraftDto>
{
    /// <summary>Verwendungen der Druckvorlagen, mit denen eine Offerte gemailt werden darf (wie der Druck, A-040).</summary>
    private static readonly string[] _usages = ["quotation", "general"];

    public async Task<Result<OfferMailDraftDto>> Handle(PrepareOfferMail query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(OfferPermissions.View))
        {
            return Result.Fail<OfferMailDraftDto>(ForbiddenError.MissingPermission(OfferPermissions.View));
        }

        var offer = await offers.GetByIdAsync(OfferId.From(query.OfferId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<OfferMailDraftDto>(OfferMailErrors.OfferNotFound(query.OfferId));
        }

        var language = OfferPrintFormat.Language(offer.Language);
        var content = await templates.GetContentAsync(query.TemplateId, language, cancellationToken);
        if (content.IsFailed)
        {
            return Result.Fail<OfferMailDraftDto>(content.Errors);
        }

        if (!_usages.Contains(content.Value.Usage, StringComparer.Ordinal))
        {
            return Result.Fail<OfferMailDraftDto>(OfferPrintErrors.TemplateNotForOffers(content.Value.Name));
        }

        var source = await printModels.LoadAsync(offer.Id, cancellationToken);
        if (source.IsFailed)
        {
            return Result.Fail<OfferMailDraftDto>(source.Errors);
        }

        var model = source.Value.Model;
        var warnings = new List<string>(source.Value.Warnings);
        var values = OfferMailComposer.FromPrintModel(model);

        var body = string.Empty;
        IReadOnlyList<string> unresolved = [];
        IReadOnlyList<string> split = [];
        var block = await BlockAsync(content.Value, warnings, cancellationToken);
        if (block is not null)
        {
            var text = block.ContentIn(LanguageCode.TryParse(language, out var code) ? code : LanguageCode.Default);
            var filled = OfferMailComposer.Fill(title: null, text.Body, values, blankMissing: false);
            body = filled.Body;
            unresolved = filled.Unresolved;
            split = filled.Split;
        }

        var recipient = model.Recipient?.Email?.Trim() ?? string.Empty;
        if (recipient.Length == 0)
        {
            warnings.Add("Für die Kundenadresse ist keine E-Mail hinterlegt; bitte den Empfänger eingeben.");
        }

        var sender = OfferMailComposer.Sender(settings, model.Clerk?.Email);
        if (sender.ReplyTo is null && !settings.SendAsClerk)
        {
            warnings.Add("Für den Sachbearbeiter ist keine E-Mail bekannt; Antworten gehen an den Absender des Servers.");
        }

        // Wie der Druck (OfferPdfBuilder.BuildContractAsync): Die Vorlage nennt einen Abschnitt eines Vertrags.
        var canAttachContract = content.Value.ContractBlockId is { } contractBlockId && contractBlockId != Guid.Empty;
        return Result.Ok(new OfferMailDraftDto(
            offer.Id.Value,
            content.Value.Id,
            content.Value.Name,
            recipient.Length > 0 ? [recipient] : [],
            OfferMailComposer.QuotationSubject(offer.Number, language),
            body,
            settings.SenderMode,
            sender.From,
            sender.ReplyTo,
            OfferPrintComposer.FileName(model),
            canAttachContract,
            unresolved,
            split,
            warnings)
        {
            ContractFileName = canAttachContract ? OfferPrintComposer.ContractFileName(model) : null,
        });
    }

    /// <summary>Der Textblock, den die Druckvorlage nennt; fehlt er, ein Hinweis und ein leerer Text.</summary>
    private async Task<MailTextBlock?> BlockAsync(OfferTemplateContent content, List<string> warnings, CancellationToken cancellationToken)
    {
        if (content.MailTextId is not { } mailTextId || mailTextId == Guid.Empty)
        {
            warnings.Add($"Die Druckvorlage «{content.Name}» nennt keinen Mailtext; der Text ist leer.");
            return null;
        }

        var mailText = await mailTexts.GetByIdAsync(MailTextId.From(mailTextId), cancellationToken);
        var active = mailText?.ActiveBlocks ?? [];
        var block = content.MailTextBlockId is { } blockId && blockId != Guid.Empty
            ? active.FirstOrDefault(candidate => candidate.Id.Value == blockId)
            : active.FirstOrDefault();
        if (block is null)
        {
            warnings.Add($"Der Mailtext der Druckvorlage «{content.Name}» ist gelöscht oder hat keinen Textblock mehr; der Text ist leer.");
        }

        return block;
    }
}

/// <summary>
/// Das Protokoll des Nachfassens, die neuesten zuerst (höchstens 200 Einträge): mit
/// <see cref="OfferId"/> die Einträge, in denen diese Offerte nachgefasst wurde oder die Kopie ist,
/// sonst alle (nur für Administratoren). Dazu die Einstellungen. Verlangt das Leserecht der Offerte.
/// </summary>
public sealed record ListOfferFollowUps(Guid? OfferId) : IQuery<OfferFollowUpOverviewDto>;

public sealed class ListOfferFollowUpsHandler(
    IOfferFollowUpRepository followUps,
    OfferFollowUpSettings settings,
    OfferMailSettings mailSettings,
    ICurrentUser currentUser)
    : IQueryHandler<ListOfferFollowUps, OfferFollowUpOverviewDto>
{
    /// <summary>Höchstzahl der Einträge einer Antwort.</summary>
    public const int MaxItems = 200;

    public async Task<Result<OfferFollowUpOverviewDto>> Handle(ListOfferFollowUps query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(OfferPermissions.View))
        {
            return Result.Fail<OfferFollowUpOverviewDto>(ForbiddenError.MissingPermission(OfferPermissions.View));
        }

        // Das Protokoll aller Offerten (alle Bereiche) sieht nur ein Administrator.
        var canRun = currentUser.HasPermission(OfferPermissions.Administrator);
        var offerId = query.OfferId is { } id && id != Guid.Empty ? OfferId.From(id) : (OfferId?)null;
        if (offerId is null && !canRun)
        {
            return Result.Fail<OfferFollowUpOverviewDto>(ForbiddenError.MissingPermission(OfferPermissions.Administrator));
        }

        var entries = await followUps.ListAsync(offerId, MaxItems, cancellationToken);
        return Result.Ok(new OfferFollowUpOverviewDto(
            OfferFollowUpSettingsDto.From(settings, mailSettings, canRun),
            entries.Select(OfferFollowUpDto.From).ToList()));
    }
}
