using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Quotation.Application.OfferMailing;

/// <summary>
/// Ein Lauf des automatischen Nachfassens (Entwurf «Offerte» 5.9, Register C-022): Zuerst werden
/// offene Nachfass-Mails erneut gesendet, dann an einem Werktag alle fälligen Offerten nachgefasst.
/// Je Offerte entstehen Kopie mit Zusatzrabatt, Statuswechsel, Eintrag im Ausgang und Journal in
/// einer Speicherung; danach wird gesendet (F-22). Der Probelauf (<paramref name="DryRun"/>) listet,
/// was geschähe, und ändert nichts. Aufgerufen vom Hintergrunddienst je Mandant und von Hand durch
/// einen Administrator (<c>POST follow-up/run</c>). Das Zeitfenster prüft nur der Hintergrunddienst.
/// </summary>
/// <param name="Today">Stichtag (Schweizer Datum).</param>
/// <param name="DryRun">Nur auflisten, nichts ändern und nichts senden.</param>
public sealed record RunOfferFollowUp(DateOnly Today, bool DryRun) : ICommand<OfferFollowUpRunDto>;

public sealed class RunOfferFollowUpValidator : AbstractValidator<RunOfferFollowUp>
{
    public RunOfferFollowUpValidator()
    {
        RuleFor(command => command.Today).NotEqual(default(DateOnly)).WithMessage("Bitte den Stichtag angeben.");
    }
}

public sealed class RunOfferFollowUpHandler(
    IOfferFollowUpRepository followUps,
    IOfferRepository offers,
    IMailTextRepository mailTexts,
    IOfferCurrencyRates currencies,
    OfferFollowUpPlanner planner,
    OfferFollowUpExecutor executor,
    OfferFollowUpDispatcher dispatcher,
    IOfferMailingTransaction transaction,
    OfferFollowUpSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser,
    ILogger<RunOfferFollowUpHandler> logger)
    : ICommandHandler<RunOfferFollowUp, OfferFollowUpRunDto>
{
    /// <summary>Höchstzahl der Offerten, die ein Lauf je Mandant prüft; der Rest folgt im nächsten Lauf.</summary>
    public const int MaxCandidates = 500;

    /// <summary>Höchstzahl der offenen Mails, die ein Lauf erneut sendet.</summary>
    public const int MaxRetries = 100;

    public async Task<Result<OfferFollowUpRunDto>> Handle(RunOfferFollowUp command, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(OfferPermissions.Administrator) && !currentUser.HasPermission(OfferMailPermissions.RunFollowUp))
        {
            return Result.Fail<OfferFollowUpRunDto>(ForbiddenError.MissingPermission(OfferPermissions.Administrator));
        }

        var items = new List<OfferFollowUpRunItemDto>();
        await RetryPendingAsync(command.DryRun, items, cancellationToken);

        var isWorkday = OfferFollowUpRules.IsWorkday(command.Today);
        if (!isWorkday)
        {
            return Result.Ok(new OfferFollowUpRunDto(command.Today, command.DryRun, false, 0, 0, items));
        }

        var groups = await FollowUpGroupsAsync(cancellationToken);
        if (groups.Count == 0)
        {
            return Result.Ok(new OfferFollowUpRunDto(command.Today, command.DryRun, true, 0, 0, items));
        }

        var policy = new OfferFollowUpPolicy(CreatedAfterUtc(), settings.IncludeFlatRateOffers);
        var latestOfferDate = command.Today.AddDays(-groups.Values.Min(group => Math.Max(0, group.DaysBack)));
        var candidates = await followUps.ListCandidateIdsAsync(latestOfferDate, policy.CreatedAfter, MaxCandidates, cancellationToken);
        var homeCurrencyIsChf = await HomeCurrencyIsChfAsync(cancellationToken);

        var notYetDue = 0;
        foreach (var id in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offer = await offers.GetWithStagesAsync(id, cancellationToken);
            if (offer is null)
            {
                continue;
            }

            var plan = await planner.PlanAsync(offer, groups.GetValueOrDefault(offer.DepartmentId), command.Today, policy, homeCurrencyIsChf, cancellationToken);
            if (plan.Reason == OfferFollowUpSkipReason.NotYetDue)
            {
                notYetDue++;
            }
            else if (!plan.IsDue)
            {
                items.Add(Item(offer, OfferFollowUpOutcomes.Skipped, plan.Reason, plan.Message));
            }
            else if (command.DryRun)
            {
                var sequence = await offers.GetHighestFollowUpSequenceAsync(offer.Id, cancellationToken) + 1;
                items.Add(Item(offer, OfferFollowUpOutcomes.Planned, OfferFollowUpSkipReason.None, PlannedMessage(plan)) with
                {
                    CopyNumber = OfferNumbers.FollowUp(offer.Number, sequence),
                    DiscountPercent = plan.Group?.DiscountPercent,
                    Recipient = plan.Recipient,
                });
            }
            else
            {
                items.Add(await FollowUpAsync(offer, plan, command.Today, homeCurrencyIsChf, cancellationToken));
            }

            // Was gespeichert werden sollte, ist gespeichert: Der Kontext bleibt so über viele Offerten klein.
            transaction.Discard();
        }

        logger.LogInformation(
            "Nachfassen {Today}: {CandidateCount} geprüft, {FollowedUp} nachgefasst, {SendFailed} mit offenem Versand, {Failed} gescheitert, {Skipped} übergangen, Probelauf {DryRun}.",
            command.Today,
            candidates.Count,
            items.Count(item => item.Outcome is OfferFollowUpOutcomes.FollowedUp),
            items.Count(item => item.Outcome is OfferFollowUpOutcomes.SendFailed),
            items.Count(item => item.Outcome is OfferFollowUpOutcomes.Failed),
            items.Count(item => item.Outcome is OfferFollowUpOutcomes.Skipped),
            command.DryRun);

        return Result.Ok(new OfferFollowUpRunDto(command.Today, command.DryRun, true, candidates.Count, notYetDue, items));
    }

    /// <summary>Sendet offene Mails früherer Läufe erneut (im Probelauf: listet sie).</summary>
    private async Task RetryPendingAsync(bool dryRun, List<OfferFollowUpRunItemDto> items, CancellationToken ct)
    {
        var pending = await followUps.ListPendingAsync(settings.MaxAttempts, MaxRetries, ct);
        foreach (var entry in pending)
        {
            ct.ThrowIfCancellationRequested();
            if (dryRun)
            {
                items.Add(RetryItem(entry, OfferFollowUpOutcomes.RetryPlanned, "Die offene Nachfass-Mail würde erneut gesendet."));
                continue;
            }

            var sent = await dispatcher.SendAsync(entry, ct);
            await SaveOrDiscardAsync(entry.SourceOfferId, ct);
            items.Add(sent
                ? RetryItem(entry, OfferFollowUpOutcomes.Retried, "Die offene Nachfass-Mail ist gesendet.")
                : RetryItem(entry, OfferFollowUpOutcomes.RetryFailed, entry.LastError));
        }
    }

    /// <summary>Kopie, Rabatt und Eintrag speichern, dann senden und den Versuch speichern.</summary>
    private async Task<OfferFollowUpRunItemDto> FollowUpAsync(Offer offer, OfferFollowUpPlan plan, DateOnly today, bool homeCurrencyIsChf, CancellationToken ct)
    {
        OfferFollowUp entry;
        try
        {
            entry = await executor.ExecuteAsync(offer, plan, today, homeCurrencyIsChf, ct);
        }
        catch (Exception exception) when (exception is DomainException or InvalidOperationException or ArgumentException)
        {
            transaction.Discard();
            logger.LogWarning("Nachfassen: Offerte {OfferId} nicht nachgefasst ({ErrorType}).", offer.Id.Value, exception.GetType().Name);
            return Item(offer, OfferFollowUpOutcomes.Failed, OfferFollowUpSkipReason.None, "Nicht nachgefasst: " + exception.Message);
        }

        var saved = await transaction.SaveAsync(ct);
        if (saved.IsFailed)
        {
            transaction.Discard();
            logger.LogWarning("Nachfassen: Offerte {OfferId} nicht gespeichert (Konflikt).", offer.Id.Value);
            return Item(offer, OfferFollowUpOutcomes.Failed, OfferFollowUpSkipReason.None, "Nicht nachgefasst: " + OfferMailErrors.Messages(saved.Errors));
        }

        var sent = await dispatcher.SendAsync(entry, ct);
        await SaveOrDiscardAsync(offer.Id, ct);
        var item = Item(offer, sent ? OfferFollowUpOutcomes.FollowedUp : OfferFollowUpOutcomes.SendFailed, OfferFollowUpSkipReason.None, string.Empty) with
        {
            CopyOfferId = entry.CopyOfferId.Value,
            CopyNumber = entry.CopyNumber,
            DiscountPercent = entry.DiscountPercent,
            Recipient = entry.Recipient,
            FollowUpId = entry.Id.Value,
        };
        return item with
        {
            Message = sent
                ? $"Nachgefasst als {entry.CopyNumber}; die Mail ist gesendet."
                : $"Nachgefasst als {entry.CopyNumber}; der Versand wird wiederholt: {entry.LastError}",
        };
    }

    private async Task SaveOrDiscardAsync(OfferId offerId, CancellationToken ct)
    {
        var saved = await transaction.SaveAsync(ct);
        if (saved.IsFailed)
        {
            transaction.Discard();
            logger.LogWarning("Nachfassen: Versand zur Offerte {OfferId} nicht festgehalten (Konflikt).", offerId.Value);
        }
    }

    /// <summary>Je Bereich die Nachfass-Gruppe; gibt es mehrere (Altdaten, A-032), gilt die erste nach Sortierung.</summary>
    private async Task<Dictionary<Guid, MailText>> FollowUpGroupsAsync(CancellationToken ct)
    {
        var all = await mailTexts.ListAsync(ct);
        return all
            .Where(mailText => mailText.Usage == MailTextUsage.QuotationFollowUp && mailText.DepartmentId is { } department && department != Guid.Empty)
            .GroupBy(mailText => mailText.DepartmentId!.Value)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(mailText => mailText.SortOrder).ThenBy(mailText => mailText.Name, StringComparer.Ordinal).ThenBy(mailText => mailText.Id.Value).First());
    }

    /// <summary>Das Stichdatum als Zeitpunkt: Beginn des Tags in Schweizer Zeit.</summary>
    private DateTimeOffset CreatedAfterUtc()
    {
        var local = settings.CreatedAfter.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var offset = clock.SwissTimeZone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset);
    }

    private async Task<bool> HomeCurrencyIsChfAsync(CancellationToken ct)
    {
        var home = await currencies.GetHomeCurrencyAsync(ct);
        return OfferPricingMapping.IsChf(home.IsSuccess ? home.Value?.IsoCode : null);
    }

    private static string PlannedMessage(OfferFollowUpPlan plan) =>
        plan.Discount?.Target switch
        {
            OfferFollowUpDiscountTarget.FlatTotal => "Würde nachgefasst; Rabatt auf den Pauschalbetrag.",
            OfferFollowUpDiscountTarget.HeaderDiscount => "Würde nachgefasst; der Gesamtrabatt steigt.",
            _ => "Würde nachgefasst; der Rabatt der berechtigten Zeilen steigt.",
        };

    private static OfferFollowUpRunItemDto Item(Offer offer, string outcome, OfferFollowUpSkipReason reason, string message) =>
        new(
            offer.Id.Value,
            offer.Number,
            outcome,
            reason == OfferFollowUpSkipReason.None ? string.Empty : OfferFollowUpOutcomes.ReasonCode(reason),
            message,
            null,
            null,
            null,
            null,
            null);

    private static OfferFollowUpRunItemDto RetryItem(OfferFollowUp entry, string outcome, string message) =>
        new(
            entry.SourceOfferId.Value,
            entry.SourceNumber,
            outcome,
            string.Empty,
            message,
            entry.CopyOfferId.Value,
            entry.CopyNumber,
            entry.DiscountPercent,
            entry.Recipient,
            entry.Id.Value);
}
