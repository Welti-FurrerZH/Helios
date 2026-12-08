using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Rental;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// Abgleich zwischen Rechnung und Auftrag (Entwurf 5.10; Vertrag S-2, S-5, S-6): (a) wiederholt für
/// jede definitive Rechnung der letzten 30 Tage die Nachmeldung des Abschliessens an Auftrag,
/// Rückmeldung und Mietkonto (5.5 Schritte 3 und 4; bei einer Storno-Gutschrift samt der Freigabe ihrer
/// Mietperioden, Reg. C-092) und gibt Reste gescheiterter Speicherversuche frei,
/// (b) gibt Auftragspositionen und Ist-Zeilen frei, die auf eine Rechnung zeigen, die es nicht (mehr) gibt
/// (ohne Bezüge der Ist-Zeilen im Port: Ist-Zeilen gelöschter Entwürfe der letzten 30 Tage), (c) gleicht
/// je Entwurf die enthaltenen Auftragspositionen und Ist-Zeilen mit dem Auftrag ab. Recht:
/// <c>system.administrator</c>.
/// </summary>
public sealed record ReconcileInvoiceLinks : ICommand<ReconcileInvoiceLinksResult>;

public sealed class ReconcileInvoiceLinksHandler(
    IInvoiceRepository repository,
    IInvoiceReadStore readStore,
    IInvoiceOrderGateway orders,
    IInvoiceRentSource rent,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IInvoiceFeedbackSource? feedback = null,
    ILogger<ReconcileInvoiceLinksHandler>? logger = null,
    IInvoiceSaveGuard? saveGuard = null) : ICommandHandler<ReconcileInvoiceLinks, ReconcileInvoiceLinksResult>
{
    /// <summary>Zeitraum, für den die Nachmeldung wiederholt wird.</summary>
    public static readonly TimeSpan FollowUpWindow = TimeSpan.FromDays(30);

    /// <summary>
    /// Schonfrist für (b) (Prüfung Ablauf B7) und (c) (Nachprüfung A-ablauf, offen 2): Ein Bezug zählt
    /// erst als verwaist bzw. entfallen, wenn seine Position oder Ist-Zeile so lange nicht geändert wurde.
    /// Ein Entwurf, der gerade gespeichert wird, hat seine Positionen schon besetzt, ist selbst aber noch
    /// nicht (in der neuen Fassung) gespeichert.
    /// </summary>
    public static readonly TimeSpan OrphanGracePeriod = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gelöschte Entwürfe je Seite, deren Ist-Zeilen (b) prüft. Berichtigt (Nachbesserung N1, Nachprüfung
    /// offen 5): Ein Lauf liest alle Seiten des Zeitraums. Bisher las jeder Lauf dieselben ältesten 1000,
    /// und «der nächste Lauf holt den Rest» traf nicht zu.
    /// </summary>
    public const int DeletedDraftPageSize = 1000;

    public async Task<Result<ReconcileInvoiceLinksResult>> Handle(ReconcileInvoiceLinks command, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Administrator);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!orders.IsAvailable && !rent.IsAvailable)
        {
            return Result.Ok(new ReconcileInvoiceLinksResult(0, 0, 0));
        }

        var counter = new Counter();

        // (a) Nachmeldung der definitiven Rechnungen (5.5 Schritte 3 und 4). Die Gutschriften einer
        // Rechnung im Zeitraum liegen ebenfalls im Zeitraum (sie entstehen erst nach ihr).
        var finals = await repository.ListFinalizedSinceAsync(clock.UtcNow - FollowUpWindow, cancellationToken).ConfigureAwait(false);
        var creditsBySource = InvoiceCredits.BySource(finals);
        foreach (var invoice in finals)
        {
            var credits = creditsBySource.GetValueOrDefault(invoice.Id.Value) ?? InvoiceCredits.None;
            if (orders.IsAvailable)
            {
                await FollowUpAsync(invoice, credits, counter, cancellationToken).ConfigureAwait(false);
            }

            if (!rent.IsAvailable)
            {
                continue;
            }

            // R-87: Die Nachmeldung der fakturierten Mietperioden ist wiederholbar; ohne die Perioden, die eine
            // Storno-Gutschrift freigegeben hat (Reg. C-092, wie InvoiceFinalizer bei einer Wiederholung).
            var periods = InvoiceFinalizer.InvoicedRentPeriods(invoice, credits);
            if (periods.Count > 0)
            {
                await CountAsync(() => rent.ConfirmInvoicedAsync(invoice.Id.Value, periods, cancellationToken), invoice.Id.Value, counter).ConfigureAwait(false);
            }

            // Reg. C-092: Die Freigabe der Mietperioden einer Storno-Gutschrift ist ebenso wiederholbar; wie beim
            // Abschliessen mit allen freien Perioden der betroffenen Positionen (Nachprüfung ST, offen 1, RentReleasePlan).
            if (InvoiceLinks.FreesRentPeriods(invoice) && InvoiceLinks.RentPeriodKeys(invoice).Count > 0)
            {
                await ReleaseRentAsync(invoice, counter, cancellationToken).ConfigureAwait(false);
            }
        }

        if (!orders.IsAvailable)
        {
            return Result.Ok(counter.ToResult());
        }

        // (b) Bezüge im Status 35 ohne Entwurf, nach der Schonfrist.
        var graceCutoff = clock.UtcNow - OrphanGracePeriod;
        var drafts = await repository.ListDraftsAsync(cancellationToken).ConfigureAwait(false);
        var draftIds = drafts.Select(draft => draft.Id.Value).ToHashSet();
        var references = await orders.ListDraftInvoiceReferencesAsync(graceCutoff, cancellationToken).ConfigureAwait(false);

        // Berichtigt (Nachbesserung N1, Nachprüfung offen 1): Auch die Bezüge der Ist-Zeilen. Ein neuer
        // Entwurf nur mit Stunden, dessen Speichern und Heilen scheiterte, hat weder eine Auftragsposition
        // noch einen gelöschten Entwurf; seine Ist-Zeilen hingen sonst an einer Id ohne Rechnung.
        var hourReferences = feedback is { IsAvailable: true }
            ? await feedback.ListDraftInvoiceReferencesAsync(graceCutoff, cancellationToken).ConfigureAwait(false)
            : null;
        var orphans = references.Concat(hourReferences ?? []).Where(id => id != Guid.Empty && !draftIds.Contains(id)).Distinct().ToList();
        var existing = new Dictionary<Guid, InvoiceSummaryRow>();
        foreach (var chunk in InvoiceSupport.Chunks(orphans))
        {
            foreach (var row in await readStore.ListByIdsAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                existing[row.Id] = row;
            }
        }

        // Zeigt der Bezug auf eine definitive Rechnung ausserhalb des Zeitraums, wird nachgemeldet, nicht
        // freigegeben. Ihre Gutschriften können älter als der Zeitraum sein: Sie werden je Rechnung gesucht
        // (Prüfung Ablauf B3).
        var lateFinalIds = orphans.Where(id => existing.TryGetValue(id, out var row) && row.Status == InvoiceStatus.Final).ToList();
        if (lateFinalIds.Count > 0)
        {
            var known = finals.Select(invoice => invoice.Id.Value).ToHashSet();
            var late = await repository
                .ListWithLinesAsync([.. lateFinalIds.Where(id => !known.Contains(id)).Select(InvoiceDocumentId.From)], cancellationToken)
                .ConfigureAwait(false);
            foreach (var invoice in late)
            {
                InvoiceCredits credits;
                try
                {
                    credits = await InvoiceCredits.OfAsync(repository, readStore, invoice, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    Failed(invoice.Id.Value, "Die Gutschriften", exception, counter);
                    continue;
                }

                await FollowUpAsync(invoice, credits, counter, cancellationToken).ConfigureAwait(false);
            }
        }

        foreach (var orphan in orphans.Where(id => !existing.ContainsKey(id)))
        {
            if (await CountAsync(() => orders.ReleaseAsync(orphan, cancellationToken), orphan, counter, released: true).ConfigureAwait(false)
                && feedback is { IsAvailable: true })
            {
                await CountAsync(() => feedback.ReleaseAsync(orphan, null, cancellationToken), orphan, counter, released: true, countSuccess: false).ConfigureAwait(false);
            }
        }

        // Berichtigt (Nachzug N1, Nachprüfung A-ablauf offen 3 «neue Lücke»): Eine Rechnung nur mit
        // Stunden hat keine Auftragsposition; scheitert die Freigabe ihrer Ist-Zeilen nach dem Löschen, fand
        // (b) sie nicht. Darum auch die gelöschten Entwürfe des Zeitraums, an denen nach der Schonfrist noch
        // Ist-Zeilen hängen. Nur nötig, solange die Rückmeldung die Bezüge ihrer Ist-Zeilen nicht nennt
        // (oben); dann seitenweise über den ganzen Zeitraum (Nachbesserung N1, offen 5).
        if (feedback is { IsAvailable: true } hourSource && hourReferences is null)
        {
            var handled = orphans.ToHashSet();
            var scanned = new HashSet<Guid>();
            var deletedFrom = clock.UtcNow - FollowUpWindow;
            for (var skip = 0; ; skip += DeletedDraftPageSize)
            {
                var page = await repository
                    .ListDeletedDraftIdsAsync(deletedFrom, graceCutoff, skip, DeletedDraftPageSize, cancellationToken)
                    .ConfigureAwait(false);
                var fresh = page.Select(id => id.Value).Where(scanned.Add).ToList();
                foreach (var deletedId in fresh.Where(id => !handled.Contains(id) && !draftIds.Contains(id)))
                {
                    await ReleaseDeletedHoursAsync(hourSource, deletedId, counter, cancellationToken).ConfigureAwait(false);
                }

                // Eine kürzere Seite ist die letzte; eine ohne neue Id ebenso (Schutz vor einer Endlosschleife).
                if (page.Count < DeletedDraftPageSize || fresh.Count == 0)
                {
                    break;
                }
            }
        }

        // (c) Je Entwurf: Schritt 2 von 5.4 wiederholen, nach dem Stand des Auftrags (Prüfung Ablauf B2).
        foreach (var draft in drafts)
        {
            await DraftAsync(draft, counter, cancellationToken).ConfigureAwait(false);
        }

        return Result.Ok(counter.ToResult());
    }

    /// <summary>Nachmeldung einer definitiven Rechnung (5.5 Schritte 3 und 4); jeder fremde Aufruf zählt einzeln.</summary>
    private async Task FollowUpAsync(InvoiceDocument invoice, InvoiceCredits credits, Counter counter, CancellationToken cancellationToken)
    {
        var invoiceId = invoice.Id.Value;
        IReadOnlyCollection<Guid> positions = [.. invoice.ReservedOrderPositionIds.Where(id => !credits.PositionIds.Contains(id))];
        if (positions.Count > 0)
        {
            await CountAsync(() => orders.MarkInvoicedAsync(positions, invoiceId, InvoiceStatus.Final, cancellationToken), invoiceId, counter).ConfigureAwait(false);
        }

        // Reste eines gescheiterten Speicherns: Positionen im Status 35 an der Rechnung, die in keiner Zeile stehen (Prüfung Ablauf B2).
        try
        {
            var stray = await InvoiceLinks.ReleaseStrayAsync(orders, invoice, cancellationToken).ConfigureAwait(false);
            if (stray.IsFailed)
            {
                counter.Failed++;
            }
            else if (stray.Value)
            {
                counter.Released++;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failed(invoiceId, "Die Freigabe der Reste", exception, counter);
        }

        var release = InvoiceFinalizer.CreditedPositionIds(invoice);
        if (release.Count > 0)
        {
            await CountAsync(() => orders.ReleaseCreditedAsync(invoice.SourceInvoiceId!.Value, release, cancellationToken), invoiceId, counter).ConfigureAwait(false);
        }

        if (feedback is not { IsAvailable: true })
        {
            return;
        }

        // betraege B1: Ist-Zeilen der Rückmeldung bestätigen bzw. bei einer Storno-Gutschrift freigeben.
        IReadOnlyCollection<HoursKey> hourKeys = [.. InvoiceLinks.HoursKeys(invoice.Lines).Where(key => !credits.HourKeys.Contains(key))];
        if (hourKeys.Count > 0)
        {
            await CountAsync(
                async () =>
                {
                    var plan = await InvoiceLinks.ResolveAsync(feedback, invoiceId, hourKeys, cancellationToken).ConfigureAwait(false);
                    return plan.Functions.Count == 0
                        ? Result.Ok()
                        : await feedback.MarkInvoicedAsync(invoiceId, plan.Functions, InvoiceStatus.Final, cancellationToken).ConfigureAwait(false);
                },
                invoiceId,
                counter).ConfigureAwait(false);
        }

        var creditedHours = InvoiceLinks.CreditedHourKeys(invoice);
        if (creditedHours.Count > 0)
        {
            var sourceId = invoice.SourceInvoiceId!.Value;
            await CountAsync(
                async () =>
                {
                    var plan = await InvoiceLinks.ResolveAsync(feedback, sourceId, creditedHours, cancellationToken).ConfigureAwait(false);
                    return plan.Functions.Count == 0
                        ? Result.Ok()
                        : await feedback.ReleaseAsync(sourceId, plan.Functions, cancellationToken).ConfigureAwait(false);
                },
                invoiceId,
                counter).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// (b) Ein gelöschter Entwurf: Hängen nach der Schonfrist noch Ist-Zeilen an ihm, werden sie freigegeben
    /// (wie beim Löschen, <c>DeleteInvoiceHandler</c>). Ohne Ist-Zeilen kein Schreibaufruf.
    /// </summary>
    private async Task ReleaseDeletedHoursAsync(IInvoiceFeedbackSource source, Guid invoiceId, Counter counter, CancellationToken cancellationToken)
    {
        try
        {
            var held = await source.ListInvoicedFunctionsAsync(invoiceId, clock.UtcNow - OrphanGracePeriod, cancellationToken).ConfigureAwait(false);
            if (held.IsFailed)
            {
                counter.Failed++;
                return;
            }

            if (held.Value.Count > 0)
            {
                IReadOnlyCollection<FeedbackFunction> functions = [.. held.Value.Distinct()];
                await CountAsync(() => source.ReleaseAsync(invoiceId, functions, cancellationToken), invoiceId, counter, released: true).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failed(invoiceId, "Die Freigabe der Ist-Zeilen einer gelöschten Rechnung", exception, counter);
        }
    }

    /// <summary>
    /// Reg. C-092: wiederholt die Freigabe der Mietperioden einer definitiven Storno-Gutschrift (<see cref="RentReleasePlan"/>).
    /// Gibt die Gutschrift nichts frei (z. B. eine Kulanzgutschrift, Nachprüfung ST, offen 2), wird nichts gemeldet und nichts gezählt.
    /// </summary>
    private async Task ReleaseRentAsync(InvoiceDocument creditNote, Counter counter, CancellationToken cancellationToken)
    {
        IReadOnlyList<ReleasedRentPeriod> released;
        try
        {
            released = await RentReleasePlan.ForAsync(repository, saveGuard, creditNote, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failed(creditNote.Id.Value, "Die Freigabe der Mietperioden", exception, counter);
            return;
        }

        if (released.Count > 0)
        {
            await CountAsync(
                async () => (await rent.ReleaseCreditedAsync(creditNote.SourceInvoiceId!.Value, released, cancellationToken).ConfigureAwait(false)).ToResult(),
                creditNote.Id.Value,
                counter).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// (c) Ein Entwurf: seine Positionen besetzen, übrige im Status 35 freigeben; ebenso die Ist-Zeilen.
    /// Berichtigt (Nachprüfung A-ablauf, offen 2): Freigegeben wird nur, was seit der Schonfrist nicht
    /// geändert wurde. Wird der Entwurf eben gespeichert (Schritt 2 durch, Schritt 3 offen), gehören neu
    /// besetzte Positionen und Ist-Zeilen zu seiner neuen Fassung, die der Abgleich noch nicht kennt.
    /// </summary>
    private async Task DraftAsync(InvoiceDocument draft, Counter counter, CancellationToken cancellationToken)
    {
        var cutoff = clock.UtcNow - OrphanGracePeriod;
        try
        {
            var reserve = draft.ReservedOrderPositionIds;
            var links = await orders.ListInvoicePositionsAsync(draft.Id.Value, cancellationToken).ConfigureAwait(false);
            if (links.IsFailed)
            {
                counter.Failed++;
            }
            else
            {
                var keep = reserve.ToHashSet();
                IReadOnlyCollection<Guid> release =
                [
                    .. links.Value
                        .Where(link => link.Status == InvoiceStatus.Draft && !keep.Contains(link.PositionId) && link.IsUnchangedSince(cutoff))
                        .Select(link => link.PositionId),
                ];
                if (reserve.Count > 0 || release.Count > 0)
                {
                    var synced = await orders.SyncAsync(draft.Id.Value, reserve, release, InvoiceStatus.Draft, cancellationToken).ConfigureAwait(false);
                    if (synced.IsSuccess)
                    {
                        counter.Confirmed++;
                    }
                    else
                    {
                        counter.Failed++;
                    }
                }
            }

            if (feedback is { IsAvailable: true })
            {
                var plan = await InvoiceLinks.ResolveAsync(feedback, draft.Id.Value, InvoiceLinks.HoursKeys(draft.Lines), cancellationToken).ConfigureAwait(false);
                var hours = await InvoiceLinks.SyncHoursAsync(feedback, draft.Id.Value, plan, InvoiceStatus.Draft, releaseModifiedBefore: cutoff, cancellationToken).ConfigureAwait(false);
                if (hours.IsFailed)
                {
                    counter.Failed++;
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failed(draft.Id.Value, "Der Abgleich des Entwurfs", exception, counter);
        }
    }

    /// <summary>
    /// Ein fremder Aufruf (Prüfung Ablauf B5): Erfolg zählt als bestätigt (bzw. freigegeben), Fehler und
    /// Ausnahmen ausser dem Abbruch als gescheitert; der Lauf geht weiter.
    /// </summary>
    private async Task<bool> CountAsync(Func<Task<Result>> call, Guid invoiceId, Counter counter, bool released = false, bool countSuccess = true)
    {
        try
        {
            var result = await call().ConfigureAwait(false);
            if (result.IsSuccess)
            {
                if (countSuccess && released)
                {
                    counter.Released++;
                }
                else if (countSuccess)
                {
                    counter.Confirmed++;
                }

                return true;
            }

            counter.Failed++;
            return false;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Failed(invoiceId, "Ein Aufruf", exception, counter);
            return false;
        }
    }

    private void Failed(Guid invoiceId, string what, Exception exception, Counter counter)
    {
        counter.Failed++;
        logger?.LogWarning("Abgleich der Rechnung {InvoiceId}: {Step} ist gescheitert ({ErrorType}).", invoiceId, what, exception.GetType().FullName);
    }

    /// <summary>Zähler eines Laufs.</summary>
    private sealed class Counter
    {
        public int Confirmed { get; set; }

        public int Released { get; set; }

        public int Failed { get; set; }

        public ReconcileInvoiceLinksResult ToResult() => new(Confirmed, Released, Failed);
    }
}

/// <summary>
/// Täglicher Abgleich (5.10) für jeden Mandanten über <see cref="IBackgroundRunner"/> (Systembenutzer
/// <c>system:invoice-reconcile</c> mit dem Recht <c>system.administrator</c>). Der Host startet
/// <see cref="RunAsync"/> als Hintergrunddienst (<c>InvoiceReconcileHostedService</c> im Api-Projekt).
/// </summary>
public sealed class InvoiceReconcileWorker(IBackgroundRunner runner, ILogger<InvoiceReconcileWorker> logger)
{
    public const string JobName = "invoice-reconcile";

    /// <summary>Wartezeit nach dem Start des Hosts.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(5);

    /// <summary>Abstand zwischen zwei Läufen.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private static readonly string[] JobPermissions = [InvoicePermissions.Administrator];

    /// <summary>Ein Lauf über alle Mandanten; <c>false</c>, wenn er für mindestens einen Mandanten scheiterte.</summary>
    public async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await runner.RunForEachTenantAsync(
                JobName,
                JobPermissions,
                async (services, token) =>
                {
                    var result = await services.GetRequiredService<ISender>().Send(new ReconcileInvoiceLinks(), token).ConfigureAwait(false);
                    if (result.IsSuccess)
                    {
                        logger.LogInformation(
                            "Abgleich der Rechnungen: {Confirmed} bestätigt, {Released} freigegeben, {Failed} gescheitert.",
                            result.Value.Confirmed,
                            result.Value.Released,
                            result.Value.Failed);
                    }
                    else
                    {
                        logger.LogWarning("Abgleich der Rechnungen: Der Lauf wurde abgelehnt.");
                    }
                },
                cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (BackgroundJobFailedException exception)
        {
            logger.LogWarning(
                "Abgleich der Rechnungen: für {FailedCount} von {TenantCount} Mandanten gescheitert.",
                exception.Failures.Count,
                exception.TenantCount);
            return false;
        }
    }

    /// <summary>Läuft bis zum Abbruch: erster Lauf nach <see cref="StartDelay"/>, danach alle <see cref="Interval"/>.</summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartDelay, stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RunOnceAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Ein Fehler der Einrichtung (z. B. Liste der Mandanten nicht verfügbar) beendet den Dienst nicht.
                    logger.LogError("Abgleich der Rechnungen: Der Lauf ist gescheitert ({ErrorType}).", exception.GetType().FullName);
                }

                await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Host wird beendet.
        }
    }
}
