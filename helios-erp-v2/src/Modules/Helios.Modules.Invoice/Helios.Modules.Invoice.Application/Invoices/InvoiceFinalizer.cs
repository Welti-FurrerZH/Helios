using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Rental;
using Helios.Modules.Invoice.Application.Ledger;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// «Abschliessen» (Entwurf 5.5): vergibt die Rechnungsnummer, schreibt Referenz und Momentaufnahmen
/// fest und setzt Status 45, in einem Schritt. Danach ist die Rechnung unveränderlich. Wiederholbar:
/// Auf eine bereits definitive Rechnung angewendet, wiederholt der Befehl nur die Nachmeldungen.
/// Recht: <c>invoice.invoices.edit</c>.
/// </summary>
public sealed record FinalizeInvoice(Guid Id, uint ExpectedVersion) : ICommand<InvoiceFinalizedDto>;

/// <summary>Schliesst einen Entwurf ab; von der Maske «Rechnung» und von der Serienfakturierung benutzt.</summary>
public interface IInvoiceFinalizer
{
    /// <param name="id">Die Rechnung.</param>
    /// <param name="expectedVersion">Versionsmarke des gelesenen Entwurfs; <c>null</c> = ohne Prüfung (Lauf der Serie).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<InvoiceFinalizedDto>> FinalizeAsync(Guid id, uint? expectedVersion, CancellationToken cancellationToken);
}

public sealed class FinalizeInvoiceHandler(IInvoiceFinalizer finalizer) : ICommandHandler<FinalizeInvoice, InvoiceFinalizedDto>
{
    public Task<Result<InvoiceFinalizedDto>> Handle(FinalizeInvoice command, CancellationToken cancellationToken) =>
        finalizer.FinalizeAsync(command.Id, command.ExpectedVersion, cancellationToken);
}

/// <inheritdoc cref="IInvoiceFinalizer" />
public sealed class InvoiceFinalizer(
    IInvoiceRepository repository,
    IInvoiceFinalizeTransaction transaction,
    IInvoiceNumberAllocator numbers,
    IInvoiceAccessGuard guard,
    IInvoiceDossierDirectory dossiers,
    IInvoiceAddressBook addresses,
    IInvoiceFinance finance,
    IInvoiceOrganisation organisation,
    IInvoiceOrderGateway orders,
    IInvoiceRentSource rent,
    InvoiceComposer composer,
    InvoiceSettings settings,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<InvoiceFinalizer> logger,
    IInvoicePdfArchive? pdfArchive = null,
    IInvoiceFeedbackSource? feedback = null,
    IInvoiceReadStore? readStore = null,
    IInvoiceSaveGuard? saveGuard = null) : IInvoiceFinalizer
{
    /// <summary>Typgruppe der Zahlungskonditionen.</summary>
    public const int PaymentTermTypeGroup = 1273;

    public const string OrderFollowUpWarning =
        "Der Auftrag konnte nicht nachgeführt werden; der Abgleich holt es nach.";

    public const string RentFollowUpWarning =
        "Das Mietkonto konnte nicht nachgeführt werden; der Abgleich holt es nach.";

    /// <summary>
    /// Reg. C-092 (Nachprüfung ST, offen 1 und 3): Eine freigegebene Mietperiode liegt im Mietkonto noch vor «fakturiert
    /// bis» (eine spätere Periode ist weiter verrechnet, oder das «bis» der Übernahme weicht ab) und wird darum nicht von
    /// selbst wieder angeboten.
    /// </summary>
    public const string RentReleaseGapWarning =
        "Mindestens eine freigegebene Mietperiode liegt im Mietkonto noch vor «fakturiert bis» und wird nicht von selbst wieder angeboten; bitte von Hand verrechnen.";

    public const string ArchiveWarning = "Das PDF der Rechnung konnte nicht abgelegt werden.";

    /// <summary>
    /// Land der Firma (4.11, Annahme des Entwurfs: die Firma führt kein Land, sie sitzt in der Schweiz).
    /// Land des Zahlungsempfängers und Rückfall für das Land des Zahlungspflichtigen (Abstimmung mit Paket R3).
    /// </summary>
    public const string CompanyCountryIsoCode = "CH";

    public async Task<Result<InvoiceFinalizedDto>> FinalizeAsync(Guid id, uint? expectedVersion, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var invoice = await repository.GetWithLinesAsync(InvoiceDocumentId.From(id), cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return Result.Fail(InvoiceSupport.InvoiceNotFound(id));
        }

        // Wiederholung auf einer definitiven Rechnung: nur die Schritte 3 bis 5 (5.5). Was eine definitive
        // Storno-Gutschrift inzwischen freigegeben hat, meldet sie nicht erneut (Prüfung Ablauf B3).
        if (invoice.IsFinal && invoice.Number is { } existingNumber && !invoice.IsLegacy)
        {
            var repeated = await FollowUpAsync(invoice, isRepeat: true, cancellationToken).ConfigureAwait(false);
            return Result.Ok(new InvoiceFinalizedDto(invoice.Id.Value, existingNumber, invoice.Version, repeated));
        }

        // Schritt 1: Status, Versionsmarke, Sperren (R-70, R-71, R-74).
        if (!invoice.IsDraft)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.NotEditable, InvoiceMessages.NotEditable));
        }

        if (expectedVersion is { } expected && expected != invoice.Version)
        {
            return Result.Fail(InvoiceSupport.InvoiceChanged());
        }

        var editable = await guard.EnsureEditableAsync(invoice, cancellationToken).ConfigureAwait(false);
        if (editable.IsFailed)
        {
            return editable;
        }

        // Neu rechnen aus den gespeicherten Positionen; Rechnungsdatum = heute (R-75).
        var today = clock.Today;
        var composedResult = await composer.ComposeAsync(
            InvoiceMapping.ToHeaderInput(invoice),
            [.. invoice.Lines.Select(line => InvoiceMapping.ToLineDto(line.ToData(), null, string.Empty))],
            [.. invoice.AdvanceDeductions.Select(entry => new InvoiceAdvanceInput(entry.AdvanceInvoiceId.Value, entry.Amount))],
            InvoiceBaseline.Of(invoice) with { PreviousDiscountPercent = null },
            new InvoiceComposeOptions(AssignSequence: true, InvoiceDate: today, KeepStoredExchangeRate: true),
            cancellationToken).ConfigureAwait(false);
        if (composedResult.IsFailed)
        {
            return Result.Fail(composedResult.Errors);
        }

        var composed = composedResult.Value;
        var obstacles = Obstacles(composed);
        if (obstacles.Count > 0)
        {
            return Result.Fail(obstacles);
        }

        // R-74, berichtigt (Prüfung Ablauf B6): Die besetzten Auftragspositionen bestehen noch und gehören zur Rechnung.
        var held = await InvoiceLinks.EnsurePositionsHeldAsync(orders, invoice, cancellationToken).ConfigureAwait(false);
        if (held.IsFailed)
        {
            return held;
        }

        var headerData = composed.Header with { IsSeries = invoice.IsSeries, SeriesRunId = invoice.SeriesRunId };
        var snapshots = await SnapshotsAsync(invoice, composed, headerData, cancellationToken).ConfigureAwait(false);
        if (snapshots.IsFailed)
        {
            return Result.Fail(snapshots.Errors);
        }

        var (debtor, payment, slip) = snapshots.Value;

        // Nachprüfung der Rechnungsübernahme (offen 1): Ein übernommener Entwurf (IsLegacy, Status 35) lässt sich
        // abschliessen, ohne je im Nachbau gespeichert zu werden; die Sperre gegen Doppelfaktura (R-86) prüfte bisher
        // nur das Speichern (InvoiceDraftWriter). Zwei übernommene Entwürfe derselben Periode wären so beide verbucht
        // worden. Entwürfe des Nachbaus sind beim Speichern unter der Sperre geprüft und halten ihre Perioden seither.
        IReadOnlyList<(InvoiceLineData Line, InvoiceLinePeriodData Period)> legacyRentPeriods =
            invoice.IsLegacy && saveGuard is not null ? InvoiceLinks.RentPeriods(headerData.Kind, composed.Lines) : [];

        // Schritt 2: eine Transaktion im eigenen Kontext. Scheitert sie, ist keine Nummer verbraucht (R-60; F-18).
        var now = clock.UtcNow;
        var userId = currentUser.Id?.Value ?? Guid.Empty;
        var finalized = await transaction.ExecuteAsync(
            async token =>
            {
                // Wie InvoiceDraftWriter Schritt 3: Sperre je Auftrag und Mietkonto-Position bis zum Ende der
                // Transaktion, dann die Prüfung gegen die gespeicherten Rechnungen; scheitert sie, kein Abschluss.
                if (legacyRentPeriods.Count > 0)
                {
                    await saveGuard!.LockOrdersAsync(InvoiceLinks.RentLockIds(legacyRentPeriods), token).ConfigureAwait(false);
                    var free = await InvoiceLinks.EnsureRentPeriodsFreeAsync(saveGuard, invoice.Id.Value, legacyRentPeriods, token).ConfigureAwait(false);
                    if (free.IsFailed)
                    {
                        return Result.Fail<long>(free.Errors);
                    }
                }

                var number = await numbers.NextAsync(token).ConfigureAwait(false);
                var reference = Reference(slip, number, debtor.CustomerNumber);
                if (reference.IsFailed)
                {
                    return Result.Fail<long>(reference.Errors);
                }

                // Abstimmung mit Paket R3: Der künftige Zahlteil muss sich drucken lassen. Scheitert die
                // Prüfung, wird nichts abgeschlossen und die Nummer nicht verbraucht.
                var finalPayment = payment with { ReferenceType = slip.ReferenceType, Reference = reference.Value };
                var slipFindings = InvoicePaymentSlipCheck.Validate(headerData.Kind, headerData.PaymentSlipKind, debtor, finalPayment);
                if (slipFindings.Count > 0)
                {
                    return Result.Fail<long>(slipFindings);
                }

                try
                {
                    invoice.ReplaceDraft(headerData, composed.Lines, composed.Deductions, composed.Amounts);
                    invoice.Finalize(
                        number,
                        today,
                        slip.ReferenceType,
                        reference.Value,
                        debtor,
                        finalPayment,
                        composed.Amounts,
                        userId,
                        now,
                        settings.LedgerExportEnabled);
                    repository.Update(invoice);
                    return Result.Ok(number);
                }
                catch (DomainException exception)
                {
                    return Result.Fail<long>(BusinessRuleError.FromException(exception));
                }
            },
            cancellationToken).ConfigureAwait(false);
        if (finalized.IsFailed)
        {
            return Result.Fail(finalized.Errors);
        }

        // Schritte 3 bis 5: Nachmeldungen (Vertrag S-2). Scheitern sie, bleibt die Rechnung definitiv.
        var warnings = await FollowUpAsync(invoice, isRepeat: false, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new InvoiceFinalizedDto(invoice.Id.Value, finalized.Value, invoice.Version, warnings));
    }

    /// <summary>
    /// Schritte 3 bis 5 (wiederholbar): Auftragspositionen und Auftragskopf auf 45 (R-75); Ist-Zeilen der
    /// Rückmeldung je Etappe und Funktion bestätigen (45); bei einer Storno-Gutschrift die Positionen
    /// und Ist-Zeilen der stornierten Rechnung freigeben (Reg. C-065), ebenso ihre Mietperioden im Mietkonto
    /// (Reg. C-092); fakturierte Mietperioden melden; PDF ablegen. Fehler und Ausnahmen der Ports sind
    /// Warnungen; der Abgleich 5.10 holt sie nach.
    /// </summary>
    /// <param name="invoice">Die definitive Rechnung.</param>
    /// <param name="isRepeat">
    /// Wiederholung auf einer schon definitiven Rechnung: Was eine definitive Storno-Gutschrift
    /// inzwischen freigegeben hat (Auftragspositionen, Ist-Zeilen, Mietperioden), wird nicht erneut als
    /// fakturiert gemeldet (Prüfung Ablauf B3, Reg. C-092).
    /// </param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    internal async Task<IReadOnlyList<string>> FollowUpAsync(InvoiceDocument invoice, bool isRepeat, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();
        var invoiceId = invoice.Id.Value;

        var credits = InvoiceCredits.None;
        var creditsKnown = true;
        if (isRepeat)
        {
            try
            {
                credits = await InvoiceCredits.OfAsync(repository, readStore, invoice, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Ohne Kenntnis der Gutschriften keine Nachmeldung: Sie könnte Storniertes erneut sperren.
                logger.LogWarning("Rechnung {InvoiceId}: Die Gutschriften liessen sich nicht lesen ({ErrorType}).", invoiceId, exception.GetType().FullName);
                creditsKnown = false;
                warnings.Add(OrderFollowUpWarning);
            }
        }

        IReadOnlyCollection<Guid> reserved = [.. invoice.ReservedOrderPositionIds.Where(id => !credits.PositionIds.Contains(id))];
        if (creditsKnown && reserved.Count > 0)
        {
            await StepAsync(
                () => orders.MarkInvoicedAsync(reserved, invoiceId, InvoiceStatus.Final, cancellationToken),
                invoiceId,
                "Die Nachmeldung an den Auftrag",
                OrderFollowUpWarning,
                warnings).ConfigureAwait(false);
        }

        // betraege B1: Ist-Zeilen der Positionen aus der Rückmeldung auf 45 (wiederholbar).
        IReadOnlyCollection<HoursKey> hourKeys = [.. InvoiceLinks.HoursKeys(invoice.Lines).Where(key => !credits.HourKeys.Contains(key))];
        if (creditsKnown && hourKeys.Count > 0 && feedback is { IsAvailable: true } hours)
        {
            await StepAsync(
                async () =>
                {
                    var plan = await InvoiceLinks.ResolveAsync(hours, invoiceId, hourKeys, cancellationToken).ConfigureAwait(false);
                    return plan.Functions.Count == 0
                        ? Result.Ok()
                        : await hours.MarkInvoicedAsync(invoiceId, plan.Functions, InvoiceStatus.Final, cancellationToken).ConfigureAwait(false);
                },
                invoiceId,
                "Die Nachmeldung an die Rückmeldung",
                OrderFollowUpWarning,
                warnings).ConfigureAwait(false);
        }

        var credited = CreditedPositionIds(invoice);
        if (credited.Count > 0)
        {
            await StepAsync(
                () => orders.ReleaseCreditedAsync(invoice.SourceInvoiceId!.Value, credited, cancellationToken),
                invoiceId,
                "Die Freigabe der Auftragspositionen der Gutschrift",
                OrderFollowUpWarning,
                warnings).ConfigureAwait(false);
        }

        // Reg. C-065: Die Storno-Gutschrift gibt auch die Ist-Zeilen der stornierten Rechnung frei.
        var creditedHours = InvoiceLinks.CreditedHourKeys(invoice);
        if (creditedHours.Count > 0 && feedback is { IsAvailable: true } source)
        {
            var sourceId = invoice.SourceInvoiceId!.Value;
            await StepAsync(
                async () =>
                {
                    var plan = await InvoiceLinks.ResolveAsync(source, sourceId, creditedHours, cancellationToken).ConfigureAwait(false);
                    return plan.Functions.Count == 0
                        ? Result.Ok()
                        : await source.ReleaseAsync(sourceId, plan.Functions, cancellationToken).ConfigureAwait(false);
                },
                invoiceId,
                "Die Freigabe der Ist-Zeilen der Gutschrift",
                OrderFollowUpWarning,
                warnings).ConfigureAwait(false);
        }

        // Reg. C-092: Die Storno-Gutschrift gibt die Mietperioden der stornierten Rechnung im Mietkonto frei
        // («fakturiert bis» zurück, Abschlussrechnung wieder offen). Die Sperre (R-86) zählt sie schon nicht mehr.
        // Berichtigt (Nachprüfung ST, offen 1 bis 3): gemeldet werden alle freien Perioden der betroffenen Positionen
        // mit ihrer stornierten Rechnung (RentReleasePlan), nur aus unveränderten Abschriften; was danach noch vor
        // «fakturiert bis» liegt, wird nicht von selbst angeboten und gibt eine Warnung.
        if (rent.IsAvailable && InvoiceLinks.FreesRentPeriods(invoice) && InvoiceLinks.RentPeriodKeys(invoice).Count > 0)
        {
            await StepAsync(
                async () =>
                {
                    var released = await RentReleasePlan.ForAsync(repository, saveGuard, invoice, cancellationToken).ConfigureAwait(false);
                    if (released.Count == 0)
                    {
                        return Result.Ok();
                    }

                    var outcome = await rent.ReleaseCreditedAsync(invoice.SourceInvoiceId!.Value, released, cancellationToken).ConfigureAwait(false);
                    if (outcome.IsSuccess && outcome.Value.StillBilledCount > 0)
                    {
                        warnings.Add(RentReleaseGapWarning);
                    }

                    return outcome.ToResult();
                },
                invoiceId,
                "Die Freigabe der Mietperioden der Gutschrift",
                RentFollowUpWarning,
                warnings).ConfigureAwait(false);
        }

        // R-87; eine Wiederholung meldet nicht erneut, was eine Storno-Gutschrift freigegeben hat (Reg. C-092).
        // Ohne Kenntnis der Gutschriften keine Nachmeldung: Sie setzte «fakturiert bis» wieder vor.
        var periods = InvoicedRentPeriods(invoice, credits);
        if (periods.Count > 0 && !creditsKnown)
        {
            warnings.Add(RentFollowUpWarning);
        }
        else if (periods.Count > 0)
        {
            await StepAsync(
                () => rent.ConfirmInvoicedAsync(invoiceId, periods, cancellationToken),
                invoiceId,
                "Die Nachmeldung an das Mietkonto",
                RentFollowUpWarning,
                warnings).ConfigureAwait(false);
        }

        if (pdfArchive is not null)
        {
            try
            {
                var archived = await pdfArchive.EnsureArchivedAsync(invoiceId, cancellationToken).ConfigureAwait(false);
                if (archived.IsFailed)
                {
                    warnings.Add(ArchiveWarning);
                }
                else
                {
                    warnings.AddRange(archived.Value.Warnings);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning("Rechnung {InvoiceId}: Die Ablage des PDF ist gescheitert ({ErrorType}).", invoiceId, exception.GetType().FullName);
                warnings.Add(ArchiveWarning);
            }
        }

        return [.. warnings.Distinct()];
    }

    /// <summary>
    /// Ein Schritt der Nachmeldung (Prüfung Ablauf B5): Ein Fehler und jede Ausnahme ausser dem Abbruch
    /// werden protokolliert und zur Warnung; die Rechnung ist schon definitiv.
    /// </summary>
    private async Task StepAsync(Func<Task<Result>> step, Guid invoiceId, string what, string warning, List<string> warnings)
    {
        try
        {
            var result = await step().ConfigureAwait(false);
            if (result.IsSuccess)
            {
                return;
            }

            logger.LogWarning("Rechnung {InvoiceId}: {Step} ist gescheitert.", invoiceId, what);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Rechnung {InvoiceId}: {Step} ist gescheitert ({ErrorType}).", invoiceId, what, exception.GetType().FullName);
        }

        warnings.Add(warning);
    }

    /// <summary>R-87: die fakturierten Mietperioden der Rechnung für die Nachmeldung an das Mietkonto (wiederholbar).</summary>
    internal static IReadOnlyCollection<InvoicedRentPeriod> InvoicedRentPeriods(InvoiceDocument invoice) =>
        InvoicedRentPeriods(invoice, InvoiceCredits.None);

    /// <summary>
    /// R-87 ohne die Perioden, die eine definitive Storno-Gutschrift freigegeben hat (Reg. C-092,
    /// <see cref="InvoiceCredits.RentPeriods"/>): Eine Wiederholung der Nachmeldung (Abschliessen einer definitiven
    /// Rechnung, Abgleich 5.10) setzte «fakturiert bis» sonst wieder auf die stornierte Periode und schlösse die
    /// Position erneut.
    /// </summary>
    internal static IReadOnlyCollection<InvoicedRentPeriod> InvoicedRentPeriods(InvoiceDocument invoice, InvoiceCredits credits) =>
        [
            .. invoice.Lines
                .Where(line => line.Origin == InvoiceLineOrigin.RentAccount)
                .SelectMany(line => line.Periods)
                .Where(period => period.RentAccountLineId is not null
                    && !credits.RentPeriods.Contains(new RentPeriodKey(period.RentAccountLineId.Value, period.DateFrom, period.DateTo)))
                .Select(period => new InvoicedRentPeriod(
                    period.RentAccountLineId!.Value,
                    period.Quantity,
                    period.Period,
                    period.DateFrom,
                    period.DateTo,
                    period.IsFinalInvoice)),
        ];

    /// <summary>
    /// Reg. C-065 (vorläufig): Eine definitive Storno-Gutschrift macht genau die Auftragspositionen
    /// der stornierten Rechnung wieder fakturierbar, die sie nennt.
    /// </summary>
    internal static IReadOnlyCollection<Guid> CreditedPositionIds(InvoiceDocument invoice) =>
        invoice.Kind == InvoiceKind.CreditNote && invoice.IsFinal && invoice.SourceInvoiceId is not null
            ?
            [
                .. invoice.Lines
                    .Where(line => line.Origin == InvoiceLineOrigin.Copy && line.OrderPositionId is not null)
                    .Select(line => line.OrderPositionId!.Value)
                    .Distinct(),
            ]
            : [];

    /// <summary>R-74: mindestens eine Position; jede mit Konto, MwSt.-Code und Satz (R-43); bekannte Artikel.</summary>
    private static List<IError> Obstacles(ComposedInvoice composed)
    {
        var errors = new List<IError>();
        if (composed.Lines.Count == 0)
        {
            errors.Add(InvoiceSupport.Rule(InvoiceRuleNames.NoLines, InvoiceMessages.NoLines));
            return errors;
        }

        if (composed.UnknownItemIds.Count > 0)
        {
            errors.Add(InvoiceSupport.Rule(InvoiceRuleNames.ItemUnknown, InvoiceMessages.ItemUnknown));
        }

        if (composed.Lines.Any(line => string.IsNullOrWhiteSpace(line.LedgerAccountNumber)))
        {
            errors.Add(InvoiceSupport.Rule(InvoiceRuleNames.LineWithoutAccount, InvoiceMessages.LineWithoutAccount));
        }

        if (composed.Lines.Any(line => line.VatCodeId is null) || composed.Amounts.LinesWithoutVatCode > 0)
        {
            errors.Add(InvoiceSupport.Rule(InvoiceRuleNames.LineWithoutVatCode, InvoiceMessages.LineWithoutVatCode));
        }

        if (composed.Lines.Any(line => line.VatCodeId is not null && line.VatRatePercent is null) || composed.Amounts.GroupsWithoutRate > 0)
        {
            errors.Add(InvoiceSupport.Rule(InvoiceRuleNames.LineWithoutVatRate, InvoiceMessages.LineWithoutVatRate));
        }

        return errors;
    }

    /// <summary>Angaben für die Zahlungsreferenz; die Referenz selbst entsteht mit der Nummer in der Transaktion.</summary>
    internal sealed record SlipPlan(PaymentReferenceType ReferenceType, string? EsrCustomerId, string? ScorCustomerId, string? Prefix, bool OmitCustomer);

    /// <summary>R-62, R-64: die Referenz zur vergebenen Nummer; ohne Zahlteil leer.</summary>
    internal static Result<string> Reference(SlipPlan plan, long number, int customerNumber)
    {
        switch (plan.ReferenceType)
        {
            case PaymentReferenceType.Qrr:
                var qrr = PaymentReference.BuildQrr(plan.EsrCustomerId, number, customerNumber, plan.Prefix, plan.OmitCustomer);
                return qrr.IsSuccess
                    ? Result.Ok(qrr.Value)
                    : Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.PaymentReferenceInvalid, qrr.Error));
            case PaymentReferenceType.Scor:
                try
                {
                    return Result.Ok(PaymentReference.BuildScor(plan.ScorCustomerId, number));
                }
                catch (ArgumentException exception)
                {
                    return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.PaymentReferenceInvalid, exception.Message));
                }

            default:
                return Result.Ok(string.Empty);
        }
    }

    /// <summary>
    /// Momentaufnahmen (3.6): was Druck und Übergabe unverändert brauchen. Liest Kunde, Adressen,
    /// Dossiers, Bereich, Bank, Firma und den Text der Zahlungskondition über die Ports.
    /// </summary>
    private async Task<Result<(InvoiceDebtorSnapshot Debtor, InvoicePaymentSnapshot Payment, SlipPlan Slip)>> SnapshotsAsync(
        InvoiceDocument invoice,
        ComposedInvoice composed,
        InvoiceHeaderData header,
        CancellationToken cancellationToken)
    {
        var customer = composed.Customer;
        if (customer is null)
        {
            return Result.Fail(InvoiceSupport.CustomerNotFound(header.CustomerId));
        }

        if (!addresses.IsAvailable)
        {
            return Result.Fail(IntegrationErrors.Unavailable("invoice_address_book"));
        }

        var addressId = header.InvoiceAddressId ?? InvoiceSupport.NonEmpty(customer.AddressId);
        var foundAddresses = await addresses.GetManyAsync(InvoiceSupport.Ids([addressId, customer.AddressId]), cancellationToken).ConfigureAwait(false);
        var address = foundAddresses.FirstOrDefault(entry => entry.Id == addressId);
        var customerAddress = foundAddresses.FirstOrDefault(entry => entry.Id == customer.AddressId);
        if (address is null && string.IsNullOrWhiteSpace(header.AddressText))
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.SnapshotIncomplete, InvoiceMessages.AddressUnavailable));
        }

        var contact = address?.Contacts.FirstOrDefault(entry => entry.Id == header.InvoiceContactId);

        var foundDossiers = await dossiers.GetManyAsync(InvoiceSupport.Ids([header.DossierId, header.TargetDossierId]), cancellationToken)
            .ConfigureAwait(false);
        var dossier = foundDossiers.FirstOrDefault(entry => entry.Id == header.DossierId);
        var target = foundDossiers.FirstOrDefault(entry => entry.Id == header.TargetDossierId);
        if (dossier?.Number is not { } dossierNumber)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.SnapshotIncomplete, InvoiceMessages.DossierNumberMissing));
        }

        // R-72: Bei internem Kunden ist das Belastungs-Dossier Pflicht.
        if (customer.IsInternal && target is null)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.TargetDossierRequired, InvoiceMessages.TargetDossierRequired));
        }

        // R-71, R-74: Auch ein gesetztes Belastungs-Dossier muss vorhanden, nicht gelöscht, aktiv und offen sein.
        if (header.TargetDossierId is not null && InvoiceLocks.Dossier(target, InvoiceMessages.TargetDossierInvalid) is { } targetLock)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.TargetDossierInvalid, targetLock.Message));
        }

        var bank = await finance.GetBankPaymentProfileAsync(header.BankId, cancellationToken).ConfigureAwait(false);
        if (bank is null || bank.IsDeleted)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.BankInvalid, InvoiceMessages.BankUnknown));
        }

        var departments = await organisation.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false);
        var department = departments.FirstOrDefault(entry => entry.Id == header.DepartmentId);
        var branch = department?.Branches.FirstOrDefault(entry => entry.Id == header.BranchId);
        var company = await organisation.GetCompanyProfileAsync(cancellationToken).ConfigureAwait(false);
        var terms = await organisation.GetTypeTextsAsync(PaymentTermTypeGroup, header.Language, cancellationToken).ConfigureAwait(false);

        // R-65: ein Betrag für Maske, Druck und Zahlteil, in der Währung der Rechnung.
        var payable = composed.IsForeignCurrency ? composed.Amounts.PayableAmountForeign : composed.Amounts.PayableAmount;
        var currencyIso = composed.CurrencyIsoCode.Trim().ToUpperInvariant();

        // R-61, R-63: Zahlteil nur bei «QR», Rechnungsart «Rechnung», Zahlbetrag > 0, CHF oder EUR und einem
        // Konto; QR-IBAN der Bank, ersatzweise der Firma (nur CHF, zahlteil/B3) → QRR; sonst IBAN → SCOR.
        // Dieselbe Auswahl zeigt der Druck des Entwurfs und der übernommenen Rechnung (zahlteil/B6).
        var account = PaymentSlipData.ChooseAccount(
            header.Kind,
            header.PaymentSlipKind,
            payable,
            currencyIso,
            bank.QrIban,
            bank.Iban,
            bank.CurrencyIsoCode,
            company?.QrIban);
        var hasSlip = account.HasSlip;
        if (hasSlip && company is null)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.SnapshotIncomplete, InvoiceMessages.CompanyUnavailable));
        }

        var referenceType = account.ReferenceType;
        var slip = new SlipPlan(
            referenceType,
            // R-62: Führt die Firma eine Postkonto-Nummer, beginnt die Referenz mit 000000. Ebenso, wenn der
            // Zahlteil über die QR-IBAN der Firma läuft: Die ESR-Kundennummer der Bank gehört nicht zu diesem
            // Konto (zahlteil/B3).
            company?.PostAccountNumber is not null || account.IsCompanyQrIban
                ? null
                : bank.EsrCustomerId?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            bank.ReferenceCustomerId,
            company?.PaymentReferencePrefix,
            company?.OmitCustomerInPaymentReference ?? false);

        var blockLines = address is null
            ? []
            : address.BlockLines.Where(line => !string.IsNullOrWhiteSpace(line)).Select(line => line.Trim()).ToList();
        var person = contact is null ? string.Empty : $"{contact.Salutation} {contact.Name}".Trim();
        if (person.Length > 0 && !blockLines.Contains(person, StringComparer.OrdinalIgnoreCase))
        {
            blockLines.Insert(Math.Min(1, blockLines.Count), person);
        }

        // Strukturierte Adresse «S» (zahlteil/B4): die Hausnummer im eigenen Feld, wie im Original seit
        // dem 30.11.2025, aus den Feldern der Adresse (Nachzug N1).
        var (street, houseNumber) = StreetOf(address);

        var debtor = new InvoiceDebtorSnapshot
        {
            CustomerNumber = customer.Number,
            CustomerName = customer.Name,
            CustomerAddressNumber = customerAddress?.Number ?? 0,
            InvoiceAddressNumber = address?.Number ?? 0,
            InvoiceContactNumber = contact?.Number ?? 0,
            AddressLines = blockLines,
            Street = street,
            HouseNumber = houseNumber,
            PostalCode = address?.Zip ?? string.Empty,
            City = address?.City ?? string.Empty,
            // Abstimmung mit Paket R3: Führt die Rechnungsadresse kein Land, gilt das Land der Firma
            // (sonst lehnt der Zahlteil den Zahlungspflichtigen ab).
            CountryIsoCode = FirstNonEmpty(address?.CountryIsoCode, CompanyCountryIsoCode).ToUpperInvariant(),
            AccountProposalNumber = customer.AccountProposalNumber,
            DossierNumber = dossierNumber,
            TargetDossierNumber = target?.Number,
            DepartmentNumber = department?.Number ?? 0,
            BranchNumber = branch?.Number,
            CurrencyIsoCode = currencyIso,
            IsBaseCurrency = !composed.IsForeignCurrency,
        };

        // Nachzug N1 (Bericht E-uebernahme, uebernahme/B2): «CreatedBy» der Übergabe ist der Ersteller des
        // Entwurfs (Journal «angelegt», Original intCreatedBy), «ModifiedBy» der abschliessende Benutzer;
        // dazu das Dossier des Referenzauftrags. Bisher stand der abschliessende Benutzer als Ersteller.
        IReadOnlyList<InvoiceJournalEntry> journal =
            [.. await repository.ListJournalAsync(invoice.Id, cancellationToken).ConfigureAwait(false), .. invoice.Journal];
        var parties = await InvoiceLedgerParties.ResolveAsync(
            invoice,
            journal,
            currentUser.Id?.Value,
            orders,
            dossiers,
            organisation,
            cancellationToken).ConfigureAwait(false);
        debtor = WithCreatorFallback(parties, journal).ApplyTo(debtor);

        var payment = new InvoicePaymentSnapshot
        {
            CreditorName = company?.Name ?? string.Empty,
            CreditorStreet = company?.Street ?? string.Empty,
            CreditorHouseNumber = company?.HouseNumber ?? string.Empty,
            CreditorPostalCode = company?.PostalCode ?? string.Empty,
            CreditorCity = company?.City ?? string.Empty,
            // 4.11: Die Firma führt kein Land; der Zahlungsempfänger sitzt in der Schweiz (Annahme des Entwurfs).
            CreditorCountryIsoCode = CompanyCountryIsoCode,
            BankName = bank.Name,
            Account = account.Account,
            ReferenceType = referenceType,
            Reference = string.Empty,
            PayableAmount = payable,
            CurrencyIsoCode = currencyIso,
            PaymentTermText = terms.GetValueOrDefault(header.PaymentTermNumber) ?? string.Empty,
        };

        return Result.Ok((debtor, payment, slip));
    }

    /// <summary>
    /// Ersteller der Übergabe ohne Journal «angelegt» (Nachbesserung N1, Nachprüfung offen 2): Ein
    /// übernommener Entwurf (Status 35, <see cref="InvoiceDocument.ImportLegacy"/>) hat keinen Eintrag; dann
    /// gilt der abschliessende Benutzer als Ersteller, wie vor dem Nachzug N1. Sonst setzte die Übergabe
    /// <c>CreatedBy = 0</c>. Ein bekannter Ersteller ohne Abacus-Nummer bleibt leer.
    /// </summary>
    internal static InvoiceLedgerParties WithCreatorFallback(InvoiceLedgerParties parties, IEnumerable<InvoiceJournalEntry> journal)
    {
        ArgumentNullException.ThrowIfNull(parties);
        return parties.CreatorLedgerNumber is null && InvoiceLedgerParties.CreatorOf(journal) is null
            ? parties with { CreatorLedgerNumber = parties.FinalizerLedgerNumber }
            : parties;
    }

    /// <summary>
    /// Strasse und Hausnummer des Zahlungspflichtigen (zahlteil/B4): die getrennten Felder der Adresse,
    /// unverändert. Übergang: Nur wenn beide leer sind (Altdaten mit einer Zeile, Anbieter ohne die
    /// Felder), wird die Hausnummer aus «Strasse Hausnummer» abgetrennt.
    /// </summary>
    /// <remarks>
    /// Berichtigt (Nachbesserung N1, Nachprüfung offen 3): Das Adressmodul erlaubt eine Hausnummer bis 30
    /// Zeichen, der Zahlteil 16. Eine längere steht wie beim Abtrennen in der Strasse; sonst lehnte das
    /// Abschliessen mit <c>payment_slip_invalid</c> ab.
    /// </remarks>
    internal static (string Street, string HouseNumber) StreetOf(InvoiceAddress? address)
    {
        if (address is null)
        {
            return (string.Empty, string.Empty);
        }

        var street = (address.Street ?? string.Empty).Trim();
        var houseNumber = (address.HouseNumber ?? string.Empty).Trim();
        if (street.Length == 0 && houseNumber.Length == 0)
        {
            return PaymentSlipData.SplitStreetAndNumber(address.StreetAndNumber);
        }

        return houseNumber.Length > PaymentSlipData.MaxSplitHouseNumberLength
            ? ($"{street} {houseNumber}".Trim(), string.Empty)
            : (street, houseNumber);
    }

    private static string FirstNonEmpty(params string?[] values) =>
        values.Select(value => (value ?? string.Empty).Trim()).FirstOrDefault(value => value.Length > 0) ?? string.Empty;
}
