using System.Globalization;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// «Speichern» (Entwurf 5.4): legt einen Entwurf an (<paramref name="Id"/> leer) oder ersetzt Kopf,
/// Positionen und Akonto-Abzüge eines Entwurfs. Beträge rechnet der Server; Beträge aus der Anfrage
/// werden nie übernommen. Eine definitive Rechnung wird abgelehnt (R-70). Recht:
/// <c>invoice.invoices.edit</c>.
/// </summary>
/// <param name="Id">Die Rechnung; leer bei einer neuen.</param>
/// <param name="ExpectedVersion">Versionsmarke des gelesenen Entwurfs; Pflicht bei einem bestehenden.</param>
/// <param name="ConfirmAdvanceBilling">
/// Reg. C-093: Der Benutzer hat bestätigt, dass Mietperioden mit einem «bis» mehr als 12 Monate nach heute
/// verrechnet werden; gilt nur für diesen Aufruf.
/// </param>
public sealed record SaveInvoiceDraft(
    Guid? Id,
    uint? ExpectedVersion,
    InvoiceHeaderInput Header,
    IReadOnlyList<InvoiceLineInput> Lines,
    IReadOnlyList<InvoiceAdvanceInput> Advances,
    bool ConfirmAdvanceBilling = false) : ICommand<InvoiceSavedDto>;

/// <summary>Auftrag an den Speicherdienst; von der Maske «Rechnung» und von der Serienfakturierung benutzt.</summary>
/// <param name="Id">Die Rechnung; leer bei einer neuen.</param>
/// <param name="ExpectedVersion">Versionsmarke; bei einem bestehenden Entwurf Pflicht, ausser im Lauf der Serie.</param>
public sealed record InvoiceDraftRequest(
    Guid? Id,
    uint? ExpectedVersion,
    InvoiceHeaderInput Header,
    IReadOnlyList<InvoiceLineInput> Lines,
    IReadOnlyList<InvoiceAdvanceInput> Advances)
{
    /// <summary>
    /// Lauf der Serienfakturierung: Die Rechnung wird als Serienrechnung geführt; ist
    /// <see cref="Id"/> gesetzt und noch nicht gespeichert, entsteht sie mit dieser Id.
    /// </summary>
    public Guid? SeriesRunId { get; init; }

    /// <summary>
    /// Reg. C-093, nur Einzelrechnung: neue oder geänderte Mietperioden mit einem «bis» mehr als 12 Monate nach
    /// heute sind bestätigt. Die Serie prüft ihre Perioden im Lauf (<c>AdvanceBilling.CheckRentPeriods</c>).
    /// </summary>
    public bool ConfirmAdvanceBilling { get; init; }
}

/// <summary>Speichert einen Entwurf nach Entwurf 5.4 (Reihenfolge nach Vertrag S-1).</summary>
public interface IInvoiceDraftWriter
{
    /// <summary>
    /// Schritt 1: prüfen (auch alle Regeln des Aggregats), über die Ports lesen, rechnen. Schritt 2:
    /// Auftragspositionen und Ist-Zeilen der Rückmeldung besetzen und freigeben (R-73). Schritt 3:
    /// Kopf, Positionen, Perioden, MwSt.-Summen und Akonto-Abzüge schreiben. Scheitert Schritt 2 oder 3,
    /// gleicht der Dienst Auftrag und Rückmeldung wieder mit dem gespeicherten Stand ab (bei einer neuen
    /// Rechnung: nichts besetzt); der Adapter schreibt Listen über 200 Ids in Paketen einzeln fest.
    /// </summary>
    Task<Result<InvoiceSavedDto>> SaveAsync(InvoiceDraftRequest request, CancellationToken cancellationToken);
}

public sealed class SaveInvoiceDraftHandler(IInvoiceDraftWriter writer) : ICommandHandler<SaveInvoiceDraft, InvoiceSavedDto>
{
    public Task<Result<InvoiceSavedDto>> Handle(SaveInvoiceDraft command, CancellationToken cancellationToken) =>
        writer.SaveAsync(
            new InvoiceDraftRequest(
                InvoiceSupport.NonEmpty(command.Id),
                command.ExpectedVersion,
                command.Header ?? new InvoiceHeaderInput(),
                command.Lines ?? [],
                command.Advances ?? [])
            {
                ConfirmAdvanceBilling = command.ConfirmAdvanceBilling,
            },
            cancellationToken);
}

/// <inheritdoc cref="IInvoiceDraftWriter" />
public sealed class InvoiceDraftWriter(
    IInvoiceRepository repository,
    IInvoiceFinalizeTransaction transaction,
    IInvoiceDossierDirectory dossiers,
    IInvoiceFinance finance,
    IInvoiceOrganisation organisation,
    IInvoiceOrderGateway orders,
    InvoiceComposer composer,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IInvoiceFeedbackSource? feedback = null,
    ILogger<InvoiceDraftWriter>? logger = null,
    IInvoiceSaveGuard? saveGuard = null) : IInvoiceDraftWriter
{
    public async Task<Result<InvoiceSavedDto>> SaveAsync(InvoiceDraftRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        // Schritt 1: Status und Versionsmarke (R-70; F-10: der Schutz liegt auf dem Server).
        InvoiceDocument? existing = null;
        if (request.Id is { } id)
        {
            existing = await repository.GetWithLinesAsync(InvoiceDocumentId.From(id), cancellationToken).ConfigureAwait(false);
            if (existing is null && request.SeriesRunId is null)
            {
                return Result.Fail(InvoiceSupport.InvoiceNotFound(id));
            }
        }

        if (existing is not null)
        {
            if (!existing.IsDraft)
            {
                return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.NotEditable, InvoiceMessages.NotEditable));
            }

            var versionMatches = request.ExpectedVersion is { } expected ? expected == existing.Version : request.SeriesRunId is not null;
            if (!versionMatches)
            {
                return Result.Fail(InvoiceSupport.InvoiceChanged());
            }
        }

        var header = request.Header;
        var required = Required(header);
        if (required.IsFailed)
        {
            return required;
        }

        // R-77: Das Valutadatum ändert nur, wer es darf (Kennzeichen der Firma oder des Benutzers). Beim
        // Anlegen gilt die Vorgabe als unverändert: leer (R-08) oder heute (gesperrtes Feld W-6, R-76).
        // Berichtigt: Bisher prüfte nur das Ändern eines bestehenden Entwurfs.
        if (ChangesValueDate(existing, header, clock.Today) && organisation.IsAvailable
            && !await InvoiceValueDate.CanEditAsync(organisation, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.ValueDateLocked, InvoiceMessages.ValueDateLocked));
        }

        // R-71, R-79: Gutschrifts-Dossier vorhanden, nicht gelöscht, aktiv und offen.
        var dossier = await dossiers.GetAsync(header.DossierId!.Value, cancellationToken).ConfigureAwait(false);
        if (InvoiceLocks.Dossier(dossier, InvoiceMessages.DossierInvalid) is { } dossierLock)
        {
            return Result.Fail(InvoiceLocks.ToError(dossierLock));
        }

        // 3.8: Wer nicht Administrator ist, erfasst nur im Bereich seines Benutzers (Original: nur im
        // Client gesperrt); eine Rechnung aus dem Dossier trägt den Bereich des Dossiers (R-01).
        if (dossier is not null && header.DepartmentId != dossier.DepartmentId)
        {
            var ownDepartment = await InvoiceProposalSupport.EnsureOwnDepartmentAsync(currentUser, organisation, header.DepartmentId!.Value, cancellationToken)
                .ConfigureAwait(false);
            if (ownDepartment.IsFailed)
            {
                return ownDepartment;
            }
        }

        // Ohne Finanzen keine Währung, kein Satz, keine Bank: Speichern wird abgelehnt (6.1, P-R6).
        var bank = await finance.GetBankPaymentProfileAsync(header.BankId!.Value, cancellationToken).ConfigureAwait(false);
        if (!finance.IsAvailable)
        {
            return Result.Fail(IntegrationErrors.Unavailable("invoice_finance"));
        }

        if (bank is null || bank.IsDeleted)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.BankInvalid, InvoiceMessages.BankUnknown));
        }

        // R-06: Wählbar sind Banken mit leerer oder gleicher Währung.
        if (bank.CurrencyId is { } bankCurrency && bankCurrency != header.CurrencyId)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.BankInvalid, InvoiceMessages.BankCurrency));
        }

        // R-76: Quelle einer Gutschrift ist eine abgeschlossene Rechnung mit Nummer.
        InvoiceDocument? source = null;
        if (header.Kind == InvoiceKind.CreditNote && InvoiceSupport.NonEmpty(header.SourceInvoiceId) is { } sourceId)
        {
            source = await repository.GetByIdAsync(InvoiceDocumentId.From(sourceId), cancellationToken).ConfigureAwait(false);
            if (source is null || !InvoiceProposalSupport.CanBeCredited(source))
            {
                return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.CreditNoteSource, InvoiceMessages.CreditNoteSource));
            }
        }
        else
        {
            header = header with { SourceInvoiceId = null };
        }

        var composedResult = await composer.ComposeAsync(
            header,
            request.Lines,
            request.Advances,
            existing is null ? InvoiceBaseline.None : InvoiceBaseline.Of(existing) with { PreviousDiscountPercent = null },
            new InvoiceComposeOptions(AssignSequence: true),
            cancellationToken).ConfigureAwait(false);
        if (composedResult.IsFailed)
        {
            return Result.Fail(composedResult.Errors);
        }

        var composed = composedResult.Value;
        var customerCheck = await CustomerAsync(composed, header, dossiers, cancellationToken).ConfigureAwait(false);
        if (customerCheck.IsFailed)
        {
            return Result.Fail(customerCheck.Errors);
        }

        if (composed.UnknownItemIds.Count > 0 || composed.Lines.Any(line => line.ItemId == Guid.Empty))
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.ItemUnknown, InvoiceMessages.ItemUnknown));
        }

        var invoiceId = existing?.Id ?? (request.Id is { } wanted ? InvoiceDocumentId.From(wanted) : InvoiceDocumentId.New());
        var headerData = composed.Header with
        {
            TargetDossierId = customerCheck.Value,
            IsSeries = existing?.IsSeries ?? request.SeriesRunId is not null,
            SeriesRunId = existing?.SeriesRunId ?? InvoiceSupport.NonEmpty(request.SeriesRunId),
        };

        // Berichtigt (Prüfung Ablauf B1): Alle Regeln des Aggregats (Wertebereiche, Längen, Abzüge) gelten
        // vor dem ersten fremden Schreibaufruf, an einem nicht verfolgten Probe-Aggregat. Sonst blieben
        // Auftragspositionen an einer Rechnung besetzt, die nie gespeichert wird.
        try
        {
            InvoiceDocument.CreateDraft(invoiceId, headerData).ReplaceDraft(headerData, composed.Lines, composed.Deductions, composed.Amounts);
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        // Enthaltene Auftragspositionen; eine Gutschrift besetzt keine (R-76).
        IReadOnlyCollection<Guid> reserve =
        [
            .. composed.Lines
                .Where(line => line.OrderPositionId is not null && line.Origin != InvoiceLineOrigin.Copy)
                .Select(line => line.OrderPositionId!.Value)
                .Distinct(),
        ];

        // Etappen und Positionen gehören zum Gutschrifts-Dossier (berichtigt: bisher nicht geprüft).
        var scope = await InvoiceLinks.EnsureScopeAsync(orders, header.DossierId!.Value, composed.Lines, reserve, cancellationToken).ConfigureAwait(false);
        if (scope.IsFailed)
        {
            return scope;
        }

        // Lesen vor dem ersten Schreiben: Funktionen der Zeilen aus der Rückmeldung (betraege B1).
        var knowsState = request.Id is not null;
        var hourKeys = InvoiceLinks.HoursKeys(composed.Lines);
        var hours = feedback is { IsAvailable: true } && (hourKeys.Count > 0 || knowsState)
            ? await InvoiceLinks.ResolveAsync(feedback, invoiceId.Value, hourKeys, cancellationToken).ConfigureAwait(false)
            : null;

        // Berichtigt (Nachprüfung A-ablauf, offen 5): Stunden, die eine andere Rechnung hält, werden
        // abgelehnt wie eine fremd besetzte Auftragsposition, statt als «nicht zuordenbar» (Artikel der
        // Funktion geändert) ohne Meldung ein zweites Mal verrechnet zu werden.
        if (hours is not null)
        {
            var taken = await InvoiceLinks.TakenAsync(feedback!, invoiceId.Value, hours, cancellationToken).ConfigureAwait(false);
            if (taken.Count > 0)
            {
                return Result.Fail(InvoiceLinks.HoursTaken(composed.Lines, taken));
            }
        }

        // Berichtigt (Nachzug N1, serie/B8): Mietperioden einer anderen Rechnung entstehen nicht doppelt,
        // auch bei einer Einzelrechnung (bisher prüfte nur die Serie, R-86). Zuerst ohne Sperre, damit
        // kein fremder Schreibaufruf geschieht; unter der Sperre in Schritt 3 noch einmal.
        var rentPeriods = InvoiceLinks.RentPeriods(headerData.Kind, composed.Lines);

        // Reg. C-093 (Vorausfakturierung bis 12 Monate): Die Maske «Rechnung» übernimmt angekreuzte Etappen aus
        // billable-lines, wo die Grenze schon gilt; geprüft wird hier, was der Client sonst schicken könnte.
        // Unveränderte gespeicherte Perioden (auch übernommene Entwürfe bis 2042) bleiben ungeprüft.
        if (request.SeriesRunId is null)
        {
            var advance = AdvanceBilling.CheckNewRentPeriods(
                existing is null ? [] : InvoiceLinks.RentPeriodKeys(existing),
                rentPeriods.Select(entry => new RentPeriodKey(entry.Period.RentAccountLineId!.Value, entry.Period.DateFrom, entry.Period.DateTo)),
                clock.Today,
                request.ConfirmAdvanceBilling);
            if (advance.IsFailed)
            {
                return advance;
            }
        }
        if (saveGuard is not null && rentPeriods.Count > 0)
        {
            var free = await InvoiceLinks.EnsureRentPeriodsFreeAsync(saveGuard, invoiceId.Value, rentPeriods, cancellationToken).ConfigureAwait(false);
            if (free.IsFailed)
            {
                return free;
            }
        }

        // Schritt 2 (Vertrag S-1: vor dem fremden Schreibaufruf liegt keine eigene Änderung offen):
        // enthaltene Auftragspositionen besetzen, entfallene freigeben (R-73). Freigegeben wird nach dem
        // Stand des Auftrags (alle Positionen im Status 35 an dieser Rechnung), nicht nur nach den
        // gespeicherten Zeilen (usp_INVO_SaveInvoice.sql:430-439). Der Aufruf nennt immer alle
        // enthaltenen Positionen; er ist wiederholbar und heilt einen früheren Abbruch (S-6).
        var synced = await InvoiceLinks.SyncPositionsAsync(
            orders,
            invoiceId.Value,
            reserve,
            existing?.ReservedOrderPositionIds ?? [],
            readState: knowsState && orders.IsAvailable,
            cancellationToken).ConfigureAwait(false);
        if (synced.IsFailed)
        {
            // Berichtigt (Nachprüfung A-ablauf, offen 1): Der Adapter schreibt jedes Paket zu 200 Ids
            // sofort fest. Scheitert ein späteres (z. B. position_taken), sind die früheren schon besetzt;
            // der Auftrag folgt wieder dem gespeicherten Stand, bei einer neuen Rechnung wird alles frei.
            await HealAsync(invoiceId, ordersTouched: true, hoursTouched: false, cancellationToken).ConfigureAwait(false);
            return Result.Fail(synced.Errors);
        }

        var ordersTouched = reserve.Count > 0 || knowsState;

        // Ist-Zeilen der Rückmeldung je Etappe und Funktion (usp_INVO_SaveInvoice.sql:858-883).
        if (hours is not null)
        {
            var marked = await InvoiceLinks.SyncHoursAsync(feedback!, invoiceId.Value, hours, InvoiceStatus.Draft, cancellationToken).ConfigureAwait(false);
            if (marked.IsFailed)
            {
                await HealAsync(invoiceId, ordersTouched, hoursTouched: true, cancellationToken).ConfigureAwait(false);
                return Result.Fail(marked.Errors);
            }

            // Das Besetzen lässt Ist-Zeilen einer anderen Rechnung, wie sie sind, ohne Fehler. Hat eine
            // gleichzeitig gespeicherte Rechnung sie seit dem Lesen aufgenommen, hängt eine Funktion des
            // Plans danach nicht an dieser Rechnung (offen 5, gleichzeitiger Fall).
            var held = await InvoiceLinks.EnsureHoursHeldAsync(feedback!, invoiceId.Value, hours, composed.Lines, cancellationToken).ConfigureAwait(false);
            if (held.IsFailed)
            {
                await HealAsync(invoiceId, ordersTouched, hoursTouched: true, cancellationToken).ConfigureAwait(false);
                return held;
            }
        }

        // Schritt 3: eigene Änderungen, in einer Klammer gespeichert, damit die neue Versionsmarke bekannt ist.
        var now = clock.UtcNow;
        var userId = currentUser.Id?.Value;
        var saved = await transaction.ExecuteAsync(
            async token =>
            {
                // Nachzug N1 (serie/B8): Zwei Läufe oder ein Lauf und eine Einzelrechnung bestehen die Prüfung
                // oben im selben Augenblick. Die Sperre je Auftrag reiht sie bis zum Ende dieser Transaktion;
                // der zweite sieht danach die Perioden des ersten und wird abgelehnt (Schritt 2 wird geheilt).
                if (saveGuard is not null && rentPeriods.Count > 0)
                {
                    await saveGuard.LockOrdersAsync(InvoiceLinks.RentLockIds(rentPeriods), token).ConfigureAwait(false);
                    var stillFree = await InvoiceLinks.EnsureRentPeriodsFreeAsync(saveGuard, invoiceId.Value, rentPeriods, token).ConfigureAwait(false);
                    if (stillFree.IsFailed)
                    {
                        return Result.Fail<InvoiceDocument>(stillFree.Errors);
                    }
                }

                try
                {
                    var invoice = existing;
                    if (invoice is null)
                    {
                        invoice = InvoiceDocument.CreateDraft(invoiceId, headerData);
                        invoice.ReplaceDraft(headerData, composed.Lines, composed.Deductions, composed.Amounts);
                        invoice.AddJournal(
                            InvoiceJournalKind.Created,
                            now,
                            userId,
                            headerData.Kind == InvoiceKind.CreditNote ? "Gutschrift angelegt." : "Rechnung angelegt.");
                        await repository.AddAsync(invoice, token).ConfigureAwait(false);

                        // 5.6: Journal «Gutschrift angelegt» an der Quelle; sonst bleibt die definitive Rechnung unberührt.
                        source?.AddJournal(InvoiceJournalKind.CreditNoteCreated, now, userId, "Gutschrift angelegt.");
                    }
                    else
                    {
                        invoice.ReplaceDraft(headerData, composed.Lines, composed.Deductions, composed.Amounts);
                        repository.Update(invoice);
                    }

                    return Result.Ok(invoice);
                }
                catch (DomainException exception)
                {
                    return Result.Fail<InvoiceDocument>(BusinessRuleError.FromException(exception));
                }
            },
            cancellationToken).ConfigureAwait(false);

        if (saved.IsFailed)
        {
            // Berichtigt (Prüfung Ablauf B1, B2): Schritt 2 ist schon festgeschrieben. Auftrag und
            // Rückmeldung folgen wieder dem gespeicherten Stand (bei einer neuen Rechnung: nichts),
            // statt bis zum nächsten Abgleich an einer nie gespeicherten Fassung zu hängen.
            await HealAsync(invoiceId, ordersTouched, hoursTouched: hours is not null, cancellationToken).ConfigureAwait(false);
            return Result.Fail(saved.Errors);
        }

        return Result.Ok(new InvoiceSavedDto(saved.Value.Id.Value, saved.Value.Version));
    }

    /// <summary>R-77: Ändert die Anfrage das Valutadatum gegenüber dem gespeicherten Stand bzw. der Vorgabe beim Anlegen?</summary>
    internal static bool ChangesValueDate(InvoiceDocument? existing, InvoiceHeaderInput header, DateOnly today)
    {
        if (existing is not null)
        {
            return existing.ValueDate != header.ValueDate;
        }

        // Berichtigt (Nachzug N1, B-rechnen offen 1): Beim Anlegen gilt auch das Tagesdatum als Vorgabe.
        // Das gesperrte Feld des Dialogs «Neu» übergibt es (IM:195-199, XI:74), ebenso die Gutschrift aus
        // einer Rechnung (R-76). Bisher wurde eine Rechnung oder Gutschrift ohne Auftrag (W-6) ohne
        // Kennzeichen mit invoice.invoice.value_date_locked abgelehnt.
        // Berichtigt (Nachbesserung N1, Nachprüfung offen 4): auch der Vortag. Ein Vorschlag von vor
        // Mitternacht, nach Mitternacht gespeichert, trägt das Datum seines Tages; das Feld ist gesperrt
        // und liess sich nicht berichtigen. Das Original speichert das angezeigte Datum.
        return header.ValueDate is { } valueDate && valueDate != today && valueDate != today.AddDays(-1);
    }

    /// <summary>
    /// Nach einem gescheiterten Schritt 3: Auftrag und Rückmeldung mit dem gespeicherten Stand abgleichen.
    /// Ohne gespeicherten Stand (neue Rechnung) wird alles freigegeben, was an der Id hängt; eine
    /// inzwischen definitive Rechnung führt ihre eigene Nachmeldung. Fehler werden nur protokolliert:
    /// Der Abgleich 5.10 holt nach, was hier nicht gelingt.
    /// </summary>
    private async Task HealAsync(InvoiceDocumentId invoiceId, bool ordersTouched, bool hoursTouched, CancellationToken cancellationToken)
    {
        if (!ordersTouched && !hoursTouched)
        {
            return;
        }

        try
        {
            var stored = await repository.GetWithLinesAsync(invoiceId, cancellationToken).ConfigureAwait(false);
            var healed = Result.Ok();
            if (stored is null)
            {
                if (ordersTouched)
                {
                    healed = await orders.ReleaseAsync(invoiceId.Value, cancellationToken).ConfigureAwait(false);
                }

                if (healed.IsSuccess && hoursTouched && feedback is { IsAvailable: true })
                {
                    healed = await feedback.ReleaseAsync(invoiceId.Value, null, cancellationToken).ConfigureAwait(false);
                }
            }
            else if (stored.IsDraft)
            {
                healed = await InvoiceLinks.SyncDraftAsync(orders, feedback, stored, cancellationToken).ConfigureAwait(false);
            }

            if (healed.IsFailed)
            {
                logger?.LogWarning("Rechnung {InvoiceId}: Der Auftrag liess sich nach dem gescheiterten Speichern nicht abgleichen.", invoiceId.Value);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(
                "Rechnung {InvoiceId}: Der Abgleich nach dem gescheiterten Speichern ist gescheitert ({ErrorType}).",
                invoiceId.Value,
                exception.GetType().FullName);
        }
    }

    /// <summary>R-71: Pflichtfelder Dossier, Kunde, Sachbearbeiter, Zahlungskondition, Währung, Bank, MwSt.</summary>
    private static Result Required(InvoiceHeaderInput header)
    {
        if (InvoiceSupport.NonEmpty(header.DossierId) is null)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.DossierInvalid, InvoiceMessages.DossierInvalid));
        }

        if (InvoiceSupport.NonEmpty(header.DepartmentId) is null)
        {
            return Result.Fail(InvoiceSupport.Required("department", InvoiceMessages.DepartmentRequired));
        }

        if (InvoiceSupport.NonEmpty(header.CustomerId) is null)
        {
            return Result.Fail(InvoiceSupport.Required("customer", InvoiceMessages.CustomerRequired));
        }

        if (InvoiceSupport.NonEmpty(header.ResponsibleUserId) is null)
        {
            return Result.Fail(InvoiceSupport.Required("responsible_user", InvoiceMessages.ResponsibleRequired));
        }

        if (header.PaymentTermNumber <= 0)
        {
            return Result.Fail(InvoiceSupport.Required("payment_term", InvoiceMessages.PaymentTermRequired));
        }

        if (InvoiceSupport.NonEmpty(header.CurrencyId) is null)
        {
            return Result.Fail(InvoiceSupport.Required("currency", InvoiceMessages.CurrencyRequired));
        }

        if (InvoiceSupport.NonEmpty(header.BankId) is null)
        {
            return Result.Fail(InvoiceSupport.Required("bank", InvoiceMessages.BankRequired));
        }

        return InvoiceSupport.NonEmpty(header.VatCodeId) is null
            ? Result.Fail(InvoiceSupport.Required("vat_code", InvoiceMessages.VatCodeRequired))
            : Result.Ok();
    }

    /// <summary>
    /// R-71, R-72: Kunde vorhanden und nicht gesperrt; bei internem Kunden ist das Belastungs-Dossier
    /// Pflicht und gültig, sonst bleibt es leer. Liefert das Belastungs-Dossier, das gespeichert wird.
    /// </summary>
    private static async Task<Result<Guid?>> CustomerAsync(
        ComposedInvoice composed,
        InvoiceHeaderInput header,
        IInvoiceDossierDirectory dossiers,
        CancellationToken cancellationToken)
    {
        var customer = composed.Customer;
        if (customer is null || customer.IsDeleted)
        {
            return Result.Fail(InvoiceSupport.CustomerNotFound(header.CustomerId ?? Guid.Empty));
        }

        if (customer.IsBlocked)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.CustomerBlocked, InvoiceMessages.CustomerBlocked));
        }

        if (!customer.IsInternal)
        {
            return Result.Ok<Guid?>(null);
        }

        if (InvoiceSupport.NonEmpty(header.TargetDossierId) is not { } targetId)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.TargetDossierRequired, InvoiceMessages.TargetDossierRequired));
        }

        var target = await dossiers.GetAsync(targetId, cancellationToken).ConfigureAwait(false);
        return InvoiceLocks.Dossier(target, InvoiceMessages.TargetDossierInvalid) is { } targetLock
            ? Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.TargetDossierInvalid, targetLock.Message))
            : Result.Ok<Guid?>(targetId);
    }
}

/// <summary>Etappe und Artikel einer Position aus der Rückmeldung: Schlüssel, über den die Rechnung die Funktion der Ist-Zeilen findet.</summary>
internal sealed record HoursKey(Guid TaskId, Guid ItemId);

/// <summary>
/// Die Funktionen der Positionen aus der Rückmeldung und die Etappen, deren Position sich keiner
/// Funktion mehr zuordnen liess (Artikel der Funktion geändert): Auf diesen Etappen gibt die Rechnung
/// nichts frei, damit keine verrechnete Stunde unbemerkt wieder fakturierbar wird.
/// </summary>
internal sealed record HoursPlan(IReadOnlyCollection<FeedbackFunction> Functions, IReadOnlySet<Guid> UnresolvedTaskIds)
{
    public static HoursPlan Empty { get; } = new([], new HashSet<Guid>());

    /// <summary>Die Positionen (Etappe und Artikel), die sich keiner freien oder eigenen Funktion zuordnen liessen.</summary>
    public IReadOnlySet<HoursKey> UnresolvedKeys { get; init; } = new HashSet<HoursKey>();

    /// <summary>Je Funktion des Plans die Position (Etappe und Artikel), zu der sie gehört.</summary>
    public IReadOnlyDictionary<FeedbackFunction, HoursKey> KeyByFunction { get; init; } = new Dictionary<FeedbackFunction, HoursKey>();
}

/// <summary>
/// Was eine definitive Storno-Gutschrift (Reg. C-065) an einer Rechnung freigegeben hat: Auftragspositionen
/// und Positionen aus der Rückmeldung, dazu die Mietperioden (Reg. C-092, <see cref="RentPeriods"/>). Diese
/// meldet eine Wiederholung der Nachmeldung nicht erneut.
/// </summary>
internal sealed record InvoiceCredits(IReadOnlySet<Guid> PositionIds, IReadOnlySet<HoursKey> HourKeys)
{
    public static InvoiceCredits None { get; } = new(new HashSet<Guid>(), new HashSet<HoursKey>());

    /// <summary>
    /// Reg. C-092: die Mietperioden der Rechnung, die eine definitive Storno-Gutschrift freigegeben hat
    /// (<see cref="InvoiceLinks.CreditedRentPeriods"/>). Eine Wiederholung der Nachmeldung an das Mietkonto
    /// (R-87) meldet sie nicht erneut als fakturiert.
    /// </summary>
    public IReadOnlySet<RentPeriodKey> RentPeriods { get; init; } = new HashSet<RentPeriodKey>();

    /// <summary>
    /// Die Freigaben aller definitiven Storno-Gutschriften in dieser Liste, je stornierte Rechnung. Die Mietperioden
    /// (<see cref="RentPeriods"/>) brauchen die stornierte Rechnung in der Liste (Vergleich mit ihren Positionen,
    /// Nachprüfung ST, offen 2); fehlt sie, gibt die Gutschrift hier keine Mietperiode frei.
    /// </summary>
    public static IReadOnlyDictionary<Guid, InvoiceCredits> BySource(IEnumerable<InvoiceDocument> invoices)
    {
        ArgumentNullException.ThrowIfNull(invoices);
        var documents = invoices.ToList();
        var byId = documents.GroupBy(invoice => invoice.Id.Value).ToDictionary(group => group.Key, group => group.First());
        var positions = new Dictionary<Guid, HashSet<Guid>>();
        var hours = new Dictionary<Guid, HashSet<HoursKey>>();
        var rent = new Dictionary<Guid, HashSet<RentPeriodKey>>();
        foreach (var creditNote in documents)
        {
            if (!IsFinalCreditNote(creditNote))
            {
                continue;
            }

            var sourceId = creditNote.SourceInvoiceId!.Value;
            if (!positions.TryGetValue(sourceId, out var sourcePositions))
            {
                sourcePositions = [];
                positions[sourceId] = sourcePositions;
                hours[sourceId] = [];
                rent[sourceId] = [];
            }

            sourcePositions.UnionWith(InvoiceFinalizer.CreditedPositionIds(creditNote));
            hours[sourceId].UnionWith(InvoiceLinks.CreditedHourKeys(creditNote));
            rent[sourceId].UnionWith(InvoiceLinks.CreditedRentPeriods(creditNote, byId.GetValueOrDefault(sourceId)));
        }

        return positions.ToDictionary(
            entry => entry.Key,
            entry => new InvoiceCredits(entry.Value, hours[entry.Key]) { RentPeriods = rent[entry.Key] });
    }

    /// <summary>
    /// R-86 mit Reg. C-092 im Speicher, für Aufrufer, die die Rechnungen schon geladen haben (Serienfakturierung):
    /// die Mietperioden, die diese Rechnungen halten. Das sind die Perioden mit Mietkonto-Position auf Rechnungen
    /// der Art «Rechnung», ohne die, die eine definitive Storno-Gutschrift unter <paramref name="documents"/>
    /// mit einer unveränderten Abschrift freigibt (<see cref="InvoiceLinks.CreditedRentPeriods"/>); Gutschriften selbst
    /// halten keine (ihre Abschrift trägt die Perioden ihrer Rechnung). Gleiche Regel
    /// wie die Abfrage der Sperre (<c>InvoiceSaveGuard.BilledPeriodsQuery</c>); ob übernommene Rechnungen zählen,
    /// entscheidet der Aufrufer mit der Auswahl der Rechnungen.
    /// </summary>
    /// <param name="documents">Die geladenen Rechnungen samt den Gutschriften dazu.</param>
    public static IReadOnlyList<RentPeriodKey> HeldRentPeriods(IReadOnlyCollection<InvoiceDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var credits = BySource(documents);
        return
        [
            .. documents
                .Where(invoice => invoice.Kind == InvoiceKind.Invoice)
                .SelectMany(invoice =>
                {
                    var freed = credits.GetValueOrDefault(invoice.Id.Value)?.RentPeriods;
                    return InvoiceLinks.RentPeriodKeys(invoice).Where(key => freed is null || !freed.Contains(key));
                }),
        ];
    }

    /// <summary>
    /// Die Freigaben der definitiven Storno-Gutschriften zu dieser Rechnung, gleich wie alt. Gesucht wird
    /// über die Aufträge ihrer Positionen (eine Gutschrift trägt die Aufträge der Rechnung) und über ihr
    /// Dossier; ohne Lesesicht gibt es keine Freigabe.
    /// </summary>
    public static async Task<InvoiceCredits> OfAsync(
        IInvoiceRepository repository,
        IInvoiceReadStore? readStore,
        InvoiceDocument source,
        CancellationToken cancellationToken)
    {
        if (readStore is null || source.Kind == InvoiceKind.CreditNote)
        {
            return None;
        }

        var candidates = new HashSet<Guid>();
        void Collect(IEnumerable<InvoiceSummaryRow> rows) =>
            candidates.UnionWith(rows
                .Where(row => row.Kind == InvoiceKind.CreditNote && row.Status == InvoiceStatus.Final && row.Id != source.Id.Value)
                .Select(row => row.Id));

        Collect(await readStore.ListByDossierAsync(source.DossierId, cancellationToken).ConfigureAwait(false));
        foreach (var orderId in source.Lines.Where(line => line.OrderId is not null).Select(line => line.OrderId!.Value).Distinct())
        {
            Collect(await readStore.ListByOrderAsync(orderId, cancellationToken).ConfigureAwait(false));
        }

        if (candidates.Count == 0)
        {
            return None;
        }

        var creditNotes = new List<InvoiceDocument>();
        foreach (var chunk in InvoiceSupport.Chunks(candidates))
        {
            creditNotes.AddRange(await repository.ListWithLinesAsync([.. chunk.Select(InvoiceDocumentId.From)], cancellationToken).ConfigureAwait(false));
        }

        return BySource([.. creditNotes.Where(note => note.SourceInvoiceId == source.Id.Value), source]).GetValueOrDefault(source.Id.Value) ?? None;
    }

    private static bool IsFinalCreditNote(InvoiceDocument invoice) =>
        invoice.Kind == InvoiceKind.CreditNote && invoice.IsFinal && invoice.SourceInvoiceId is not null;
}

/// <summary>
/// Rückwirkung der Rechnung auf Auftragspositionen und Ist-Zeilen der Rückmeldung, gemeinsam für
/// Speichern, Abschliessen, Löschen und Abgleich (Entwurf 5.4, 5.5, 5.10; R-73).
/// </summary>
internal static class InvoiceLinks
{
    /// <summary>Regelname: Etappen oder Positionen der Rechnung gehören nicht zu ihrem Gutschrifts-Dossier.</summary>
    public const string ScopeRule = "invoice.invoice.order_scope_invalid";

    public const string ScopeMessage =
        "Mindestens eine Etappe oder Auftragsposition gehört nicht (mehr) zum Gutschrifts-Dossier der Rechnung. Bitte die Rechnung neu laden.";

    /// <summary>Regelname: Besetzte Auftragspositionen gehören beim Abschliessen nicht mehr zur Rechnung.</summary>
    public const string PositionsChangedRule = "invoice.invoice.order_positions_changed";

    /// <summary>Regelname: Die rückgemeldeten Stunden einer Position hält eine andere Rechnung (wie <c>order.invoicing.position_taken</c>).</summary>
    public const string HoursTakenRule = "invoice.invoice.feedback_hours_taken";

    /// <summary>Metadatum: die betroffenen Positionen der Rechnung (Reihenfolge R-90), damit die Maske ihre Zeilen markiert.</summary>
    public const string LineSequencesMetadataKey = "lineSequences";

    /// <summary>Metadatum: die betroffenen Auftragspositionen (Ids).</summary>
    public const string PositionIdsMetadataKey = "orderPositionIds";

    /// <summary>Die Positionen aus der Rückmeldung (nicht die Abschrift einer Gutschrift) als Schlüssel Etappe und Artikel.</summary>
    public static IReadOnlyCollection<HoursKey> HoursKeys(IEnumerable<InvoiceLineData> lines) =>
        [
            .. lines
                .Where(line => line.Origin == InvoiceLineOrigin.Feedback && line.OrderTaskId is { } task && task != Guid.Empty && line.ItemId != Guid.Empty)
                .Select(line => new HoursKey(line.OrderTaskId!.Value, line.ItemId))
                .Distinct(),
        ];

    /// <inheritdoc cref="HoursKeys(IEnumerable{InvoiceLineData})"/>
    public static IReadOnlyCollection<HoursKey> HoursKeys(IEnumerable<InvoiceLine> lines) =>
        [
            .. lines
                .Where(line => line.Origin == InvoiceLineOrigin.Feedback && line.OrderTaskId is { } task && task != Guid.Empty && line.ItemId != Guid.Empty)
                .Select(line => new HoursKey(line.OrderTaskId!.Value, line.ItemId))
                .Distinct(),
        ];

    /// <summary>
    /// Reg. C-065: die Positionen einer definitiven Storno-Gutschrift mit Etappe; ihre Ist-Zeilen an der
    /// stornierten Rechnung werden freigegeben (welche davon aus der Rückmeldung stammen, entscheidet die
    /// Zuordnung der Funktion an der stornierten Rechnung).
    /// </summary>
    public static IReadOnlyCollection<HoursKey> CreditedHourKeys(InvoiceDocument creditNote) =>
        creditNote.Kind == InvoiceKind.CreditNote && creditNote.IsFinal && creditNote.SourceInvoiceId is not null
            ?
            [
                .. creditNote.Lines
                    .Where(line => line.Origin == InvoiceLineOrigin.Copy && line.OrderTaskId is { } task && task != Guid.Empty && line.ItemId != Guid.Empty)
                    .Select(line => new HoursKey(line.OrderTaskId!.Value, line.ItemId))
                    .Distinct(),
            ]
            : [];

    /// <summary>
    /// Reg. C-092 (Entscheid 08.12.2026): die Mietperioden, die eine definitive Storno-Gutschrift freigibt, als
    /// Schlüssel (Mietkonto-Position, «von», «bis»). Frei wird die Periode der stornierten Rechnung
    /// <paramref name="source"/> mit demselben Schlüssel. Die Abschrift kopiert die Perioden ihrer Zeile
    /// (<see cref="InvoiceProposalSupport.CreditNoteOf"/>); eine Teil-Gutschrift (Zeilen entfernt) gibt nur ihre Perioden
    /// frei. Gleiches Muster wie Reg. C-065 für die Auftragspositionen (<see cref="InvoiceFinalizer.CreditedPositionIds"/>),
    /// aber ohne Blick auf die Herkunft der Zeile: Massgebend ist die Periode, wie in der Abfrage der Sperre
    /// (<c>InvoiceSaveGuard.BilledPeriodsQuery</c>).
    /// </summary>
    /// <remarks>
    /// Berichtigt (Nachprüfung ST, offen 2; Frage an den Auftraggeber, Ergänzung C-092): Frei wird eine Periode nur, wenn
    /// die Zeile der Gutschrift eine unveränderte Abschrift der Zeile der Rechnung ist, die die Periode trägt
    /// (<see cref="IsUnchangedCopy"/>). Eine Kulanz- oder Preisgutschrift über «Gutschrift aus Rechnung» mit geänderter
    /// Menge, geändertem Preis oder Rabatt, aber gleichen Perioden ist kein Storno; sie gab bisher die ganze Periode frei,
    /// und der nächste Serienlauf verrechnete sie ein zweites Mal. Übernommene Gutschriften geben nichts frei, wie im
    /// Original (es zählt jede nicht gelöschte Periode).
    /// </remarks>
    /// <param name="creditNote">Die Gutschrift.</param>
    /// <param name="source">Die stornierte Rechnung mit ihren Positionen; <c>null</c> oder eine andere: keine Freigabe.</param>
    public static IReadOnlyCollection<RentPeriodKey> CreditedRentPeriods(InvoiceDocument creditNote, InvoiceDocument? source)
    {
        ArgumentNullException.ThrowIfNull(creditNote);
        if (!FreesRentPeriods(creditNote) || source is null || source.Id.Value != creditNote.SourceInvoiceId || source.Kind != InvoiceKind.Invoice)
        {
            return [];
        }

        var origins = source.Lines
            .SelectMany(line => line.Periods
                .Where(period => period.RentAccountLineId is { } rentLine && rentLine != Guid.Empty)
                .Select(period => (Key: new RentPeriodKey(period.RentAccountLineId!.Value, period.DateFrom, period.DateTo), Line: line)))
            .ToList();
        return
        [
            .. creditNote.Lines
                .SelectMany(copy => copy.Periods
                    .Where(period => period.RentAccountLineId is { } rentLine && rentLine != Guid.Empty)
                    .Select(period => (Key: new RentPeriodKey(period.RentAccountLineId!.Value, period.DateFrom, period.DateTo), Copy: copy)))
                .Where(entry => origins.Exists(origin => origin.Key == entry.Key && IsUnchangedCopy(creditNote, entry.Copy, source, origin.Line)))
                .Select(entry => entry.Key)
                .Distinct(),
        ];
    }

    /// <summary>
    /// Reg. C-092: Diese Gutschrift kann Mietperioden freigeben: Art «Gutschrift», definitiv, mit stornierter Rechnung und
    /// im Nachbau gebucht (übernommene Gutschriften geben nichts frei, wie im Original).
    /// </summary>
    public static bool FreesRentPeriods(InvoiceDocument creditNote) =>
        creditNote.Kind == InvoiceKind.CreditNote && creditNote.IsFinal && creditNote.SourceInvoiceId is not null && !creditNote.IsLegacy;

    /// <summary>
    /// Nachprüfung ST, offen 2: Die Zeile <paramref name="copy"/> der Gutschrift schreibt die Zeile <paramref name="origin"/>
    /// der Rechnung unverändert ab: gleiche Menge, gleicher Faktor, gleicher Preis, gleicher Positionsrabatt, und die
    /// Gesamtrabatte der Gutschrift sind die der Rechnung (wie <c>CreditNoteCopy</c> beim Rechnen). Dieselbe Regel in der
    /// Abfrage der Sperre (<c>InvoiceSaveGuard.IsReleased</c>).
    /// </summary>
    public static bool IsUnchangedCopy(InvoiceDocument creditNote, InvoiceLine copy, InvoiceDocument source, InvoiceLine origin)
    {
        ArgumentNullException.ThrowIfNull(creditNote);
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(origin);
        return copy.Quantity == origin.Quantity
            && copy.Factor == origin.Factor
            && copy.UnitPrice == origin.UnitPrice
            && copy.DiscountPercent == origin.DiscountPercent
            && creditNote.DiscountPercent == source.DiscountPercent
            && creditNote.Discount2Percent == source.Discount2Percent
            && creditNote.Discount3Percent == source.Discount3Percent
            && creditNote.Discount4Percent == source.Discount4Percent;
    }

    /// <summary>Die Perioden mit Mietkonto-Position einer Rechnung als Schlüssel, ohne Doppel.</summary>
    public static IReadOnlyList<RentPeriodKey> RentPeriodKeys(InvoiceDocument invoice) =>
        [
            .. invoice.Lines
                .SelectMany(line => line.Periods)
                .Where(period => period.RentAccountLineId is { } rentLine && rentLine != Guid.Empty)
                .Select(period => new RentPeriodKey(period.RentAccountLineId!.Value, period.DateFrom, period.DateTo))
                .Distinct(),
        ];

    /// <summary>
    /// Ordnet Etappe und Artikel den Funktionen der Ist-Zeilen zu, die frei sind oder schon an der
    /// Rechnung hängen (gleiche Zuordnung wie beim Vorschlag, R-20).
    /// </summary>
    public static async Task<HoursPlan> ResolveAsync(
        IInvoiceFeedbackSource feedback,
        Guid invoiceId,
        IReadOnlyCollection<HoursKey> keys,
        CancellationToken cancellationToken)
    {
        if (keys.Count == 0)
        {
            return HoursPlan.Empty;
        }

        var items = await feedback.ListFunctionItemsAsync([.. keys.Select(key => key.TaskId).Distinct()], invoiceId, cancellationToken).ConfigureAwait(false);
        var wanted = keys.ToHashSet();
        var matched = items.Where(item => wanted.Contains(new HoursKey(item.TaskId, item.ItemId))).ToList();
        IReadOnlyCollection<FeedbackFunction> functions = [.. matched.Select(item => new FeedbackFunction(item.TaskId, item.FunctionId)).Distinct()];
        var keyByFunction = new Dictionary<FeedbackFunction, HoursKey>();
        foreach (var item in matched)
        {
            keyByFunction.TryAdd(new FeedbackFunction(item.TaskId, item.FunctionId), new HoursKey(item.TaskId, item.ItemId));
        }

        var found = items.Select(item => new HoursKey(item.TaskId, item.ItemId)).ToHashSet();
        var unresolvedKeys = keys.Where(key => !found.Contains(key)).ToHashSet();
        var unresolved = unresolvedKeys.Select(key => key.TaskId).ToHashSet();
        return new HoursPlan(functions, unresolved) { UnresolvedKeys = unresolvedKeys, KeyByFunction = keyByFunction };
    }

    /// <summary>
    /// Berichtigt (Nachprüfung A-ablauf, offen 5): die Positionen aus der Rückmeldung, die sich keiner
    /// freien oder eigenen Funktion zuordnen liessen, deren Ist-Zeilen aber an einer anderen Rechnung
    /// hängen («fremd belegt»). Eine Position, deren Funktion inzwischen einen anderen Artikel trägt,
    /// gehört nicht dazu; sie bleibt geduldet wie bisher.
    /// </summary>
    public static async Task<IReadOnlySet<HoursKey>> TakenAsync(
        IInvoiceFeedbackSource feedback,
        Guid invoiceId,
        HoursPlan plan,
        CancellationToken cancellationToken)
    {
        if (plan.UnresolvedKeys.Count == 0)
        {
            return new HashSet<HoursKey>();
        }

        var items = await feedback
            .ListTakenFunctionItemsAsync([.. plan.UnresolvedKeys.Select(key => key.TaskId).Distinct()], invoiceId, cancellationToken)
            .ConfigureAwait(false);
        var taken = items.Select(item => new HoursKey(item.TaskId, item.ItemId)).ToHashSet();
        return plan.UnresolvedKeys.Where(taken.Contains).ToHashSet();
    }

    /// <summary>
    /// Nach dem Besetzen: Jede Funktion des Plans hängt an der Rechnung. Sonst hat eine gleichzeitig
    /// gespeicherte Rechnung ihre Ist-Zeilen seit dem Lesen aufgenommen; abgelehnt wie
    /// <see cref="HoursTaken"/>.
    /// </summary>
    public static async Task<Result> EnsureHoursHeldAsync(
        IInvoiceFeedbackSource feedback,
        Guid invoiceId,
        HoursPlan plan,
        IReadOnlyList<InvoiceLineData> lines,
        CancellationToken cancellationToken)
    {
        if (plan.Functions.Count == 0)
        {
            return Result.Ok();
        }

        var current = await feedback.ListInvoicedFunctionsAsync(invoiceId, cancellationToken).ConfigureAwait(false);
        if (current.IsFailed)
        {
            return Result.Fail(current.Errors);
        }

        var held = current.Value.ToHashSet();
        var lost = plan.Functions.Where(function => !held.Contains(function)).ToList();
        if (lost.Count == 0)
        {
            return Result.Ok();
        }

        IReadOnlySet<HoursKey> keys = lost
            .Select(function => plan.KeyByFunction.TryGetValue(function, out var key) ? key : null)
            .OfType<HoursKey>()
            .ToHashSet();
        return Result.Fail(HoursTaken(lines, keys));
    }

    /// <summary>Fehler <see cref="HoursTakenRule"/>: nennt die Positionen der Rechnung, deren Stunden eine andere Rechnung hält.</summary>
    public static BusinessRuleError HoursTaken(IReadOnlyList<InvoiceLineData> lines, IReadOnlySet<HoursKey> keys)
    {
        IReadOnlyList<int> sequences =
        [
            .. lines
                .Where(line => line.Origin == InvoiceLineOrigin.Feedback && line.OrderTaskId is { } task && keys.Contains(new HoursKey(task, line.ItemId)))
                .Select(line => line.Sequence)
                .Distinct()
                .Order(),
        ];
        var message = sequences.Count == 1
            ? $"{LinesLabel(sequences)}: Die rückgemeldeten Stunden sind bereits in einer anderen Rechnung erfasst. Bitte diese Position aus der Rechnung entfernen."
            : $"{LinesLabel(sequences)}: Die rückgemeldeten Stunden sind bereits in einer anderen Rechnung erfasst. Bitte diese Positionen aus der Rechnung entfernen.";
        return LineRule(HoursTakenRule, message, sequences, []);
    }

    /// <summary>Regelname: Eine Mietperiode steht schon auf einer anderen Rechnung (R-86; serie/B8, Nachzug N1).</summary>
    public const string RentPeriodBilledRule = "invoice.invoice.rent_period_billed";

    /// <summary>
    /// Die Mietperioden mit Mietkonto-Position, die diese Rechnung verrechnet: nur bei der Rechnungsart
    /// «Rechnung» und nicht die Abschrift einer Gutschrift (R-76), die die Perioden ihrer Rechnung trägt.
    /// </summary>
    public static IReadOnlyList<(InvoiceLineData Line, InvoiceLinePeriodData Period)> RentPeriods(InvoiceKind kind, IReadOnlyList<InvoiceLineData> lines) =>
        kind != InvoiceKind.Invoice
            ? []
            :
            [
                .. lines
                    .Where(line => line.Origin != InvoiceLineOrigin.Copy)
                    .SelectMany(line => line.Periods
                        .Where(period => period.RentAccountLineId is { } rentLine && rentLine != Guid.Empty)
                        .Select(period => (Line: line, Period: period))),
            ];

    /// <summary>
    /// Die Werte der Sperre: je Periode der Auftrag (der Periode, sonst der Zeile) und die Mietkonto-Position.
    /// Berichtigt (Nachbesserung N1, Nachprüfung offen 6): Geprüft wird je Mietkonto-Position; zwei Anfragen
    /// auf dieselbe Position mit verschieden gefüllter Auftrags-Id sperrten bisher verschieden und reihten
    /// sich nicht.
    /// </summary>
    public static IReadOnlyCollection<Guid> RentLockIds(IReadOnlyList<(InvoiceLineData Line, InvoiceLinePeriodData Period)> periods) =>
        [
            .. periods
                .SelectMany(entry => new[]
                {
                    InvoiceSupport.NonEmpty(entry.Period.OrderId) ?? InvoiceSupport.NonEmpty(entry.Line.OrderId),
                    InvoiceSupport.NonEmpty(entry.Period.RentAccountLineId),
                })
                .OfType<Guid>()
                .Distinct(),
        ];

    /// <summary>
    /// R-86 beim Speichern: Keine der Perioden überschneidet sich mit einer Periode derselben Mietkonto-Position
    /// auf einer anderen nicht gelöschten Rechnung (Tage einschliesslich, wie <c>SeriesRules.IsBilled</c>).
    /// Sonst ein Fehler <see cref="RentPeriodBilledRule"/>, der die Positionen der Rechnung nennt.
    /// </summary>
    public static async Task<Result> EnsureRentPeriodsFreeAsync(
        IInvoiceSaveGuard guard,
        Guid invoiceId,
        IReadOnlyList<(InvoiceLineData Line, InvoiceLinePeriodData Period)> periods,
        CancellationToken cancellationToken)
    {
        if (periods.Count == 0)
        {
            return Result.Ok();
        }

        var billed = await guard
            .ListBilledRentPeriodsAsync([.. periods.Select(entry => entry.Period.RentAccountLineId!.Value).Distinct()], invoiceId, cancellationToken)
            .ConfigureAwait(false);
        var clashes = periods
            .Select(entry => (entry.Line, entry.Period, Billed: billed.FirstOrDefault(row =>
                row.InvoiceId != invoiceId
                && row.RentAccountLineId == entry.Period.RentAccountLineId
                && row.DateFrom <= entry.Period.DateTo
                && entry.Period.DateFrom <= row.DateTo)))
            .Where(entry => entry.Billed is not null)
            .ToList();
        if (clashes.Count == 0)
        {
            return Result.Ok();
        }

        IReadOnlyList<int> sequences = [.. clashes.Select(entry => entry.Line.Sequence).Distinct().Order()];
        var first = clashes[0];
        var where = first.Billed!.Number is { } number
            ? string.Create(CultureInfo.InvariantCulture, $"auf der Rechnung {number}")
            : "auf einem Rechnungsentwurf";
        var period = string.Create(CultureInfo.InvariantCulture, $"{first.Period.DateFrom:dd.MM.yyyy}–{first.Period.DateTo:dd.MM.yyyy}");
        var message = sequences.Count <= 1
            ? $"{LinesLabel(sequences)}: Die Mietperiode {period} ist bereits {where} verrechnet. Bitte diese Position entfernen oder die Periode anpassen."
            : $"{LinesLabel(sequences)}: Mietperioden (z. B. {period}) sind bereits {where} verrechnet. Bitte diese Positionen entfernen oder die Perioden anpassen.";
        return Result.Fail(LineRule(RentPeriodBilledRule, message, sequences, []));
    }

    /// <summary>«Position 3», «Positionen 3, 5» bzw. ohne Nummer «Eine Position».</summary>
    internal static string LinesLabel(IReadOnlyList<int> sequences) =>
        sequences.Count switch
        {
            0 => "Eine Position",
            1 => string.Create(CultureInfo.InvariantCulture, $"Position {sequences[0]}"),
            _ => "Positionen " + string.Join(", ", sequences.Select(sequence => sequence.ToString(CultureInfo.InvariantCulture))),
        };

    /// <summary>Regelfehler mit den Positionen der Rechnung und den Auftragspositionen als Metadaten (für die Maske).</summary>
    private static BusinessRuleError LineRule(string rule, string message, IReadOnlyList<int> sequences, IReadOnlyCollection<Guid> positionIds)
    {
        var error = InvoiceSupport.Rule(rule, message);
        error.WithMetadata(LineSequencesMetadataKey, sequences.ToArray());
        if (positionIds.Count > 0)
        {
            error.WithMetadata(PositionIdsMetadataKey, positionIds.ToArray());
        }

        return error;
    }

    /// <summary>
    /// Ein Entwurf: Ist-Zeilen, die nach dem Stand der Rückmeldung an ihm hängen, die er aber nicht mehr
    /// nennt, verlieren den Bezug (ausser auf Etappen mit nicht zuordenbarer Position); die genannten
    /// erhalten ihn (<paramref name="status"/>).
    /// </summary>
    public static Task<Result> SyncHoursAsync(
        IInvoiceFeedbackSource feedback,
        Guid invoiceId,
        HoursPlan plan,
        int status,
        CancellationToken cancellationToken) =>
        SyncHoursAsync(feedback, invoiceId, plan, status, releaseModifiedBefore: null, cancellationToken);

    /// <summary>
    /// Wie <see cref="SyncHoursAsync(IInvoiceFeedbackSource, Guid, HoursPlan, int, CancellationToken)"/>;
    /// mit <paramref name="releaseModifiedBefore"/> gibt der Aufruf nur Funktionen frei, deren Ist-Zeilen
    /// seither nicht geändert wurden (Schonfrist des Abgleichs 5.10 c, Nachprüfung A-ablauf offen 2).
    /// </summary>
    public static async Task<Result> SyncHoursAsync(
        IInvoiceFeedbackSource feedback,
        Guid invoiceId,
        HoursPlan plan,
        int status,
        DateTimeOffset? releaseModifiedBefore,
        CancellationToken cancellationToken)
    {
        var current = releaseModifiedBefore is { } cutoff
            ? await feedback.ListInvoicedFunctionsAsync(invoiceId, cutoff, cancellationToken).ConfigureAwait(false)
            : await feedback.ListInvoicedFunctionsAsync(invoiceId, cancellationToken).ConfigureAwait(false);
        if (current.IsFailed)
        {
            return Result.Fail(current.Errors);
        }

        var wanted = plan.Functions.ToHashSet();
        IReadOnlyCollection<FeedbackFunction> release =
            [.. current.Value.Where(entry => !wanted.Contains(entry) && !plan.UnresolvedTaskIds.Contains(entry.TaskId)).Distinct()];
        if (release.Count > 0)
        {
            var released = await feedback.ReleaseAsync(invoiceId, release, cancellationToken).ConfigureAwait(false);
            if (released.IsFailed)
            {
                return released;
            }
        }

        return plan.Functions.Count > 0
            ? await feedback.MarkInvoicedAsync(invoiceId, plan.Functions, status, cancellationToken).ConfigureAwait(false)
            : Result.Ok();
    }

    /// <summary>
    /// R-73: <paramref name="reserve"/> besetzen; freigeben, was nicht mehr dazugehört: die Positionen
    /// im Status 35, die nach dem Stand des Auftrags an der Rechnung hängen (mit
    /// <paramref name="readState"/>), und <paramref name="alsoRelease"/>.
    /// </summary>
    public static async Task<Result> SyncPositionsAsync(
        IInvoiceOrderGateway orders,
        Guid invoiceId,
        IReadOnlyCollection<Guid> reserve,
        IReadOnlyCollection<Guid> alsoRelease,
        bool readState,
        CancellationToken cancellationToken)
    {
        IEnumerable<Guid> held = [];
        if (readState)
        {
            var links = await orders.ListInvoicePositionsAsync(invoiceId, cancellationToken).ConfigureAwait(false);
            if (links.IsFailed)
            {
                return Result.Fail(links.Errors);
            }

            held = links.Value.Where(link => link.Status == InvoiceStatus.Draft).Select(link => link.PositionId);
        }

        var keep = reserve.ToHashSet();
        IReadOnlyCollection<Guid> release = [.. held.Concat(alsoRelease).Where(id => !keep.Contains(id)).Distinct()];
        return reserve.Count == 0 && release.Count == 0
            ? Result.Ok()
            : await orders.SyncAsync(invoiceId, reserve, release, InvoiceStatus.Draft, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Schritt 2 von 5.4 für einen gespeicherten Entwurf wiederholen (Abgleich 5.10 c und nach einem
    /// gescheiterten Speichern): seine Positionen besetzen, die übrigen im Status 35 freigeben; ebenso
    /// die Ist-Zeilen der Rückmeldung.
    /// </summary>
    public static async Task<Result> SyncDraftAsync(
        IInvoiceOrderGateway orders,
        IInvoiceFeedbackSource? feedback,
        InvoiceDocument draft,
        CancellationToken cancellationToken)
    {
        if (orders.IsAvailable)
        {
            var positions = await SyncPositionsAsync(orders, draft.Id.Value, draft.ReservedOrderPositionIds, [], readState: true, cancellationToken).ConfigureAwait(false);
            if (positions.IsFailed)
            {
                return positions;
            }
        }

        if (feedback is not { IsAvailable: true })
        {
            return Result.Ok();
        }

        var plan = await ResolveAsync(feedback, draft.Id.Value, HoursKeys(draft.Lines), cancellationToken).ConfigureAwait(false);
        return await SyncHoursAsync(feedback, draft.Id.Value, plan, InvoiceStatus.Draft, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Eine definitive Rechnung: Positionen im Status 35, die nach dem Stand des Auftrags an ihr hängen,
    /// aber in keiner ihrer Zeilen stehen (Rest eines gescheiterten Speicherns), freigeben. Liefert, ob
    /// ein Aufruf nötig war.
    /// </summary>
    public static async Task<Result<bool>> ReleaseStrayAsync(IInvoiceOrderGateway orders, InvoiceDocument invoice, CancellationToken cancellationToken)
    {
        var links = await orders.ListInvoicePositionsAsync(invoice.Id.Value, cancellationToken).ConfigureAwait(false);
        if (links.IsFailed)
        {
            return Result.Fail<bool>(links.Errors);
        }

        var keep = invoice.ReservedOrderPositionIds.ToHashSet();
        IReadOnlyCollection<Guid> stray = [.. links.Value.Where(link => link.Status == InvoiceStatus.Draft && !keep.Contains(link.PositionId)).Select(link => link.PositionId)];
        if (stray.Count == 0)
        {
            return Result.Ok(false);
        }

        var released = await orders.SyncAsync(invoice.Id.Value, [], stray, InvoiceStatus.Draft, cancellationToken).ConfigureAwait(false);
        return released.IsFailed ? Result.Fail<bool>(released.Errors) : Result.Ok(true);
    }

    /// <summary>Speichern: Etappen und Positionen (ausser Abschriften) gehören zum Gutschrifts-Dossier.</summary>
    public static async Task<Result> EnsureScopeAsync(
        IInvoiceOrderGateway orders,
        Guid dossierId,
        IReadOnlyList<InvoiceLineData> lines,
        IReadOnlyCollection<Guid> reserve,
        CancellationToken cancellationToken)
    {
        IReadOnlyCollection<Guid> taskIds =
        [
            .. lines
                .Where(line => line.Origin != InvoiceLineOrigin.Copy && line.OrderTaskId is { } task && task != Guid.Empty)
                .Select(line => line.OrderTaskId!.Value)
                .Distinct(),
        ];
        if (!orders.IsAvailable || (taskIds.Count == 0 && reserve.Count == 0))
        {
            return Result.Ok();
        }

        var scope = await orders.CheckScopeAsync(dossierId, taskIds, reserve, cancellationToken).ConfigureAwait(false);
        if (scope.IsFailed)
        {
            return Result.Fail(scope.Errors);
        }

        if (scope.Value.IsInside)
        {
            return Result.Ok();
        }

        // Nachprüfung A-ablauf, offen 4: Die Meldung nennt die Positionen der Rechnung; neu laden hilft
        // nicht, wenn die Etappe oder Position im Auftrag gelöscht ist.
        var foreignTasks = scope.Value.ForeignTaskIds.ToHashSet();
        var foreignPositions = scope.Value.ForeignPositionIds.ToHashSet();
        IReadOnlyList<int> sequences =
        [
            .. lines
                .Where(line => line.Origin != InvoiceLineOrigin.Copy
                    && ((line.OrderTaskId is { } task && foreignTasks.Contains(task)) || (line.OrderPositionId is { } position && foreignPositions.Contains(position))))
                .Select(line => line.Sequence)
                .Distinct()
                .Order(),
        ];
        var message = sequences.Count switch
        {
            0 => ScopeMessage,
            1 => $"{LinesLabel(sequences)}: Die Etappe oder Auftragsposition ist im Auftrag gelöscht oder gehört nicht (mehr) zum Gutschrifts-Dossier der Rechnung. Bitte diese Position entfernen oder das Dossier prüfen.",
            _ => $"{LinesLabel(sequences)}: Die Etappen oder Auftragspositionen sind im Auftrag gelöscht oder gehören nicht (mehr) zum Gutschrifts-Dossier der Rechnung. Bitte diese Positionen entfernen oder das Dossier prüfen.",
        };
        return Result.Fail(LineRule(ScopeRule, message, sequences, [.. foreignPositions]));
    }

    /// <summary>
    /// R-74, berichtigt (Prüfung Ablauf B6): Jede Auftragsposition, die der Entwurf besetzt hält, besteht
    /// noch und hängt an ihm (Status 35 bis 45). Sonst wird nicht abgeschlossen, statt eine im Auftrag
    /// gelöschte oder inzwischen fremde Position zu verrechnen.
    /// </summary>
    public static async Task<Result> EnsurePositionsHeldAsync(IInvoiceOrderGateway orders, InvoiceDocument invoice, CancellationToken cancellationToken)
    {
        var reserved = invoice.ReservedOrderPositionIds;
        if (reserved.Count == 0 || !orders.IsAvailable)
        {
            return Result.Ok();
        }

        var links = await orders.ListInvoicePositionsAsync(invoice.Id.Value, cancellationToken).ConfigureAwait(false);
        if (links.IsFailed)
        {
            return Result.Fail(links.Errors);
        }

        var held = links.Value
            .Where(link => link.Status is >= InvoiceStatus.Draft and <= InvoiceStatus.Final)
            .Select(link => link.PositionId)
            .ToHashSet();
        IReadOnlyList<Guid> missing = [.. reserved.Where(id => !held.Contains(id))];
        if (missing.Count == 0)
        {
            return Result.Ok();
        }

        // Nachprüfung A-ablauf, offen 4: Die Meldung nennt die Positionen der Rechnung und gibt die
        // Auftragspositionen als Metadaten mit; eine gelöschte Auftragsposition lässt sich nur entfernen.
        var wanted = missing.ToHashSet();
        IReadOnlyList<int> sequences =
        [
            .. invoice.Lines
                .Where(line => line.OrderPositionId is { } position && wanted.Contains(position))
                .Select(line => line.Sequence)
                .Distinct()
                .Order(),
        ];
        return Result.Fail(LineRule(PositionsChangedRule, PositionsChangedMessage(sequences), sequences, missing));
    }

    /// <summary>Meldung zu <see cref="PositionsChangedRule"/> mit den Positionen der Rechnung.</summary>
    public static string PositionsChangedMessage(IReadOnlyList<int> sequences)
    {
        ArgumentNullException.ThrowIfNull(sequences);
        return sequences.Count <= 1
            ? $"{LinesLabel(sequences)}: Die Auftragsposition ist im Auftrag gelöscht oder hängt nicht mehr an dieser Rechnung. "
                + "Bitte die Rechnung speichern; ist die Auftragsposition gelöscht oder einer anderen Rechnung zugeordnet, diese Position aus der Rechnung entfernen."
            : $"{LinesLabel(sequences)}: Die Auftragspositionen sind im Auftrag gelöscht oder hängen nicht mehr an dieser Rechnung. "
                + "Bitte die Rechnung speichern; ist eine Auftragsposition gelöscht oder einer anderen Rechnung zugeordnet, die Position aus der Rechnung entfernen.";
    }
}
