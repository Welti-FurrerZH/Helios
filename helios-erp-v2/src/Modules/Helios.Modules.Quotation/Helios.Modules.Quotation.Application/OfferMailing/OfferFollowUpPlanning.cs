using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Application.OfferMailing;

/// <summary>Was das Nachfassen mit einer Offerte vorhat.</summary>
/// <param name="Reason">Grund, sie zu übergehen; <see cref="OfferFollowUpSkipReason.None"/>, wenn sie nachgefasst wird.</param>
/// <param name="Message">Erklärung für die Anzeige.</param>
/// <param name="Group">Nachfass-Gruppe (Mailtext) des Bereichs.</param>
/// <param name="Block">Ihr erster Textblock.</param>
/// <param name="Recipient">E-Mail des Empfängers.</param>
/// <param name="Language">Sprache der Mail.</param>
/// <param name="Values">Werte der Platzhalter.</param>
/// <param name="Mail">Gefüllter Titel (ohne Nummer) und Text.</param>
/// <param name="Discount">Wirkung des Zusatzrabatts, an der Offerte selbst gerechnet (die Kopie hat dieselben Zeilen).</param>
public sealed record OfferFollowUpPlan(
    OfferFollowUpSkipReason Reason,
    string Message,
    MailText? Group,
    MailTextBlock? Block,
    string Recipient,
    string Language,
    OfferMailValues? Values,
    OfferMailText? Mail,
    OfferFollowUpDiscount? Discount)
{
    /// <summary>Die Offerte wird nachgefasst.</summary>
    public bool IsDue => Reason == OfferFollowUpSkipReason.None;

    public static OfferFollowUpPlan Skip(OfferFollowUpSkipReason reason, string message) =>
        new(reason, message, null, null, string.Empty, Offer.DefaultLanguage, null, null, null);
}

/// <summary>
/// Prüft eine Offerte für das Nachfassen und bereitet die Mail vor, ohne etwas zu ändern (auch für
/// den Probelauf). Fälligkeit nach <see cref="OfferFollowUpRules.Check"/>; Empfänger, Briefanrede,
/// Sachbearbeiter und Zahlungskondition über die Ports der Offerte (wie der Druck, Paket 4).
/// </summary>
/// <remarks>Die Bezeichnungen der Zahlungskonditionen werden je Sprache einmal je Lauf gelesen.</remarks>
public sealed class OfferFollowUpPlanner(
    IOfferAmountReader amounts,
    IOfferAddressBook addresses,
    IOfferPeople people,
    IOfferTypeTexts typeTexts,
    IOfferPositionRepository positions,
    OfferFollowUpSettings settings)
{
    private readonly Dictionary<string, IReadOnlyDictionary<int, string>> _paymentTerms = new(StringComparer.Ordinal);

    /// <summary>Prüft die Offerte und bereitet, wenn sie fällig ist, Mail und Zusatzrabatt vor.</summary>
    /// <param name="offer">Die Offerte.</param>
    /// <param name="group">Nachfass-Gruppe ihres Bereichs; <c>null</c> ohne.</param>
    /// <param name="today">Stichtag.</param>
    /// <param name="policy">Stichdatum und Umgang mit Pauschalofferten.</param>
    /// <param name="homeCurrencyIsChf">Hauswährung CHF (5 Rappen beim Pauschalbetrag).</param>
    /// <param name="ct">Abbruchsignal.</param>
    public async Task<OfferFollowUpPlan> PlanAsync(
        Offer offer,
        MailText? group,
        DateOnly today,
        OfferFollowUpPolicy policy,
        bool homeCurrencyIsChf,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(offer);
        ArgumentNullException.ThrowIfNull(policy);

        var blocks = group?.ActiveBlocks ?? [];
        var total = offer.IsFlatRate ? offer.FlatTotal : await TotalAsync(offer.Id, ct);
        var facts = new OfferFollowUpFacts(
            offer.StatusNumber,
            offer.IsDeleted,
            offer.IsOrdered,
            offer.CreatedAt,
            offer.OfferDate,
            group?.DaysBack,
            blocks.Count,
            offer.IsFlatRate,
            total,
            HasRecipientEmail: true);
        var reason = OfferFollowUpRules.Check(facts, today, policy);
        if (reason != OfferFollowUpSkipReason.None)
        {
            return OfferFollowUpPlan.Skip(reason, Describe(reason, group, offer, today));
        }

        // Ab hier gibt es Gruppe und Textblock (Check hat beides geprüft).
        var block = blocks[0];
        var language = OfferPrintFormat.Language(offer.Language);
        var recipient = await RecipientAsync(offer, language, ct);
        if (recipient is null || string.IsNullOrWhiteSpace(recipient.Email))
        {
            var message = OfferFollowUpOutcomes.Describe(OfferFollowUpSkipReason.NoRecipientEmail, settings)
                + (addresses.IsAvailable ? string.Empty : " Das Adressbuch ist noch nicht angeschlossen.");
            return OfferFollowUpPlan.Skip(OfferFollowUpSkipReason.NoRecipientEmail, message);
        }

        var lines = (await positions.ListByOfferAsync(offer.Id, ct)).Select(ToLine).ToList();
        var discount = OfferFollowUpRules.ApplyDiscount(
            new OfferFollowUpPricing(offer.IsFlatRate, offer.FlatTotal, offer.DiscountPercent, homeCurrencyIsChf),
            lines,
            group!.DiscountPercent);
        if (discount.Target == OfferFollowUpDiscountTarget.FlatTotal && discount.FlatTotal <= 0m)
        {
            return OfferFollowUpPlan.Skip(OfferFollowUpSkipReason.ZeroTotal, "Nach dem Zusatzrabatt bliebe kein Pauschalbetrag.");
        }

        var clerk = await ClerkAsync(offer.ClerkUserId, ct);
        var values = new OfferMailValues(
            recipient.LetterSalutation,
            clerk?.DisplayName ?? string.Empty,
            clerk is { HasContactDetails: true } ? clerk.Phone : string.Empty,
            clerk is { HasContactDetails: true } ? clerk.Email : string.Empty,
            await PaymentTermAsync(offer.PaymentTermNumber, language, ct),
            group.DiscountPercent);

        var content = block.ContentIn(LanguageCode.TryParse(language, out var code) ? code : LanguageCode.Default);
        if (RichText.IsEmpty(content.Body))
        {
            return OfferFollowUpPlan.Skip(OfferFollowUpSkipReason.MailTextInvalid, "Der Textblock der Nachfass-Mail hat keinen Text.");
        }

        var mail = OfferMailComposer.Fill(content.Title, content.Body, values, blankMissing: true);
        var unusable = mail.Unresolved.Concat(mail.Split).Distinct(StringComparer.Ordinal).ToList();
        if (unusable.Count > 0)
        {
            return OfferFollowUpPlan.Skip(
                OfferFollowUpSkipReason.MailTextInvalid,
                $"Der Textblock der Nachfass-Mail enthält Platzhalter, die nicht ersetzt werden können: {OfferMailComposer.Tokens(unusable)}.");
        }

        return new OfferFollowUpPlan(
            OfferFollowUpSkipReason.None,
            string.Empty,
            group,
            block,
            recipient.Email.Trim(),
            language,
            values,
            mail,
            discount);
    }

    private static OfferFollowUpLine ToLine(OfferPosition position) =>
        new(position.Id.Value, position.Kind, position.IsDiscountAllowed, position.DiscountPercent);

    private string Describe(OfferFollowUpSkipReason reason, MailText? group, Offer offer, DateOnly today) => reason switch
    {
        OfferFollowUpSkipReason.NotYetDue when group is not null =>
            $"Die Offerte ist erst ab {OfferPrintFormat.Date(OfferFollowUpRules.DueDate(offer.OfferDate, group.DaysBack))} fällig.",
        OfferFollowUpSkipReason.NoTextBlock when group is not null =>
            $"Der Mailtext «{group.Name}» des Bereichs hat keinen Textblock.",
        _ => OfferFollowUpOutcomes.Describe(reason, settings) + (reason == OfferFollowUpSkipReason.Weekend ? $" ({OfferPrintFormat.Date(today)})" : string.Empty),
    };

    private async Task<decimal> TotalAsync(OfferId id, CancellationToken ct)
    {
        var found = await amounts.GetAsync([id], ct);
        return found.TryGetValue(id, out var stored) ? stored.TotalExclVat : 0m;
    }

    private async Task<OfferPrintRecipient?> RecipientAsync(Offer offer, string language, CancellationToken ct)
    {
        if (offer.AddressId is not { } addressId || addressId == Guid.Empty)
        {
            return null;
        }

        var found = await addresses.GetAddressAsync(addressId, offer.ContactId, language, ct);
        return found.IsSuccess && found.Value is { } entry ? OfferRecipientFormat.ToRecipient(entry) : null;
    }

    private async Task<OfferPersonEntry?> ClerkAsync(Guid? clerkUserId, CancellationToken ct)
    {
        if (clerkUserId is not { } id || id == Guid.Empty)
        {
            return null;
        }

        var found = await people.FindManyAsync([id], ct);
        return found.IsSuccess ? found.Value.FirstOrDefault(person => person.UserId == id) : null;
    }

    private async Task<string> PaymentTermAsync(int number, string language, CancellationToken ct)
    {
        if (number == 0)
        {
            return string.Empty;
        }

        if (!_paymentTerms.TryGetValue(language, out var texts))
        {
            var found = await typeTexts.GetTextsAsync(OfferTypeGroups.PaymentTerm, language, ct);
            texts = found.IsSuccess ? found.Value : new Dictionary<int, string>();
            _paymentTerms[language] = texts;
        }

        return texts.TryGetValue(number, out var text) ? text : string.Empty;
    }
}

/// <summary>
/// Führt das Nachfassen einer fälligen Offerte aus (Entwurf 5.9): Kopie über
/// <see cref="IOfferCopier"/> (Nummer + «-n», Datum bleibt, Original und Kopie auf Status 2),
/// Zusatzrabatt an der Kopie, Neuberechnung, Eintrag im Ausgang und Journal an beiden. Speichert
/// nicht selbst; das tut der Lauf, bevor er sendet.
/// </summary>
public sealed class OfferFollowUpExecutor(
    IOfferCopier copier,
    IOfferRepository offers,
    IOfferPositionRepository positions,
    IOfferRecalculator recalculator,
    IOfferJournal journal,
    IOfferFollowUpRepository followUps,
    IOfferTemplateSource templates,
    OfferFollowUpSettings settings,
    OfferMailSettings mailSettings)
{
    /// <summary>Legt Kopie, Rabatt, Eintrag und Journal an und liefert den Eintrag.</summary>
    /// <exception cref="InvalidOperationException">Die Kopie liess sich nicht anlegen.</exception>
    public async Task<OfferFollowUp> ExecuteAsync(Offer offer, OfferFollowUpPlan plan, DateOnly today, bool homeCurrencyIsChf, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(offer);
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.IsDue || plan.Group is null || plan.Block is null || plan.Mail is null || plan.Values is null)
        {
            throw new InvalidOperationException("Die Offerte ist nicht zum Nachfassen vorbereitet.");
        }

        var rate = plan.Group.DiscountPercent;
        var copyId = await copier.CopyAsync(offer.Id, OfferCopyMode.FollowUp, ct);
        var copy = await offers.GetWithStagesAsync(copyId, ct)
            ?? throw new InvalidOperationException("Die Nachfass-Kopie ist nicht auffindbar.");

        var copyLines = await positions.ListByOfferAsync(copyId, ct);
        var discount = OfferFollowUpRules.ApplyDiscount(
            new OfferFollowUpPricing(copy.IsFlatRate, copy.FlatTotal, copy.DiscountPercent, homeCurrencyIsChf),
            copyLines.Select(line => new OfferFollowUpLine(line.Id.Value, line.Kind, line.IsDiscountAllowed, line.DiscountPercent)).ToList(),
            rate);
        switch (discount.Target)
        {
            case OfferFollowUpDiscountTarget.FlatTotal:
                var (flat, flatForeign) = OfferPricingMapping.FlatTotals(
                    discount.FlatTotal, copy.FlatTotalForeign, false, copy.CurrencyId, copy.ExchangeRate, homeCurrencyIsChf);
                copy.ChangePricing(copy.ToPricingData() with { FlatTotal = flat, FlatTotalForeign = flatForeign });
                break;
            case OfferFollowUpDiscountTarget.HeaderDiscount:
                copy.ChangePricing(copy.ToPricingData() with { DiscountPercent = discount.HeaderDiscountPercent });
                break;
            default:
                foreach (var line in copyLines)
                {
                    if (discount.LineDiscounts.TryGetValue(line.Id.Value, out var percent))
                    {
                        line.ChangeDiscountPercent(percent);
                        positions.Update(line);
                    }
                }

                break;
        }

        offers.Update(copy);
        await recalculator.RecalculateAsync(copyId, ct);

        var warnings = new List<string>();
        if (plan.Mail.EmptyValues.Count > 0)
        {
            warnings.Add($"Ohne Wert durch nichts ersetzt: {OfferMailComposer.Tokens(plan.Mail.EmptyValues)}.");
        }

        Guid? attachmentTemplateId = null;
        if (settings.AttachPdf)
        {
            attachmentTemplateId = await DefaultTemplateAsync(offer.DepartmentId, ct);
            if (attachmentTemplateId is null)
            {
                warnings.Add("Ohne PDF: Für den Bereich gibt es keine Druckvorlage.");
            }
        }

        var sender = OfferMailComposer.Sender(mailSettings, plan.Values.ClerkEmail);
        var entry = OfferFollowUp.Create(
            offer.Id,
            offer.Number,
            copy.Id,
            copy.Number,
            offer.DepartmentId,
            plan.Group.Id.Value,
            plan.Block.Id.Value,
            rate,
            today,
            plan.Language,
            new OfferFollowUpMail(
                sender.From,
                sender.ReplyTo,
                plan.Recipient,
                OfferMailComposer.FollowUpSubject(plan.Mail.Subject, copy.Number, plan.Language),
                plan.Mail.Body,
                attachmentTemplateId),
            string.Join(" ", warnings));
        await followUps.AddAsync(entry, ct);

        var rateText = OfferFollowUpRules.FormatRate(rate);
        await journal.RecordAsync(offer.Id, OfferEventKind.FollowedUp, $"Nachgefasst: Kopie {copy.Number} mit {rateText} % Zusatzrabatt", ct);
        await journal.RecordAsync(copy.Id, OfferEventKind.FollowedUp, $"Nachfass-Kopie von {offer.Number} mit {rateText} % Zusatzrabatt", ct);
        return entry;
    }

    /// <summary>Druckvorlage des Anhangs: die erste des Bereichs, sonst die erste für alle Bereiche (wie die Vorgabe im Druckdialog).</summary>
    private async Task<Guid?> DefaultTemplateAsync(Guid departmentId, CancellationToken ct)
    {
        var found = await templates.ListAsync(departmentId, ct);
        if (found.IsFailed || found.Value.Count == 0)
        {
            return null;
        }

        return (found.Value.FirstOrDefault(template => template.DepartmentId == departmentId) ?? found.Value[0]).Id;
    }
}
