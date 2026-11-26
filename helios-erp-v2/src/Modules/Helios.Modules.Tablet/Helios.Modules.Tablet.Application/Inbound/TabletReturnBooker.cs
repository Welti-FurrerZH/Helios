using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Inbound;

/// <summary>
/// Verbucht eine aufgenommene Rückdatei (Entwurf 5.5 Schritte 5 bis 7; XR-21 bis XR-33): Etappe suchen,
/// Schlüssel auflösen, Buchung rechnen (<see cref="ReturnPlanner"/>), einmal den Befehl des Auftrags
/// (<see cref="ITabletOrderWriter.ApplyReturnAsync"/>), dann Anhänge zur Etappe, «ersetzt», Stand der
/// Etappe, Ereignis und Datei ins Archiv.
/// </summary>
/// <remarks>
/// <para>Wiederholbar (V6): Bricht es nach dem Befehl des Auftrags ab, bucht der nächste Versuch
/// dieselbe Buchung noch einmal; der Befehl ändert dann nichts. Ein Anhang kommt je Etappe, Art und
/// Hash nur einmal zur Etappe.</para>
/// <para>Fehler werden festgehalten (Versuch plus 1, Ereignis 7; nach <c>MaxInboundAttempts</c> Datei in den
/// Fehlerordner) und sofort nur im Modul Tablet gespeichert. Scheitert der Befehl des Auftrags, ist das
/// Ergebnis ein Fehler: Der Befehl, der diese Klasse ruft, speichert dann nichts weiter, und der Dienst
/// beendet den Schritt, damit halb geänderte Daten des Auftrags im Scope nie gespeichert werden.</para>
/// </remarks>
public sealed class TabletReturnBooker(
    TabletOptions options,
    ITabletOrderSource orders,
    ITabletOrderWriter writer,
    TabletReturnLookupResolver resolver,
    ITabletInboundRepository inbound,
    ITabletAttachmentRepository attachments,
    ITabletAttachmentNames attachmentNames,
    ITabletEventRepository events,
    ITabletTaskTransferRepository transfers,
    TabletInboundFiles files,
    TabletInboundRunLog runs,
    ITabletUnitOfWork unitOfWork,
    IDateTimeProvider clock)
{
    /// <summary>Kurzname des ersten fehlenden Ports oder <c>null</c>, wenn alle angeschlossen sind.</summary>
    public string? MissingPort =>
        !orders.IsAvailable ? UnavailableTabletOrderSource.PortName
        : !writer.IsAvailable ? UnavailableTabletOrderWriter.PortName
        : resolver.MissingPort;

    /// <summary>Verbucht eine Rückdatei (siehe Klasse).</summary>
    /// <param name="message">Die Rückdatei, verfolgt, mit Positionen und Infos.</param>
    /// <param name="run">Lauf der Ereignisse.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public async Task<Result<ReturnBookingDto>> BookAsync(TabletInboundMessage message, TabletRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(run);

        if (MissingPort is { } port)
        {
            // Nicht der Fehler der Datei: kein Versuch gezählt.
            return Result.Fail<ReturnBookingDto>(IntegrationErrors.Unavailable(port));
        }

        if (!message.CanRetry)
        {
            return Result.Ok(Dto(message, booked: false, "Die Rückdatei ist bereits verbucht oder ersetzt.", null, 0));
        }

        try
        {
            return await BookCoreAsync(message, run, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Unerwartet (z. B. ein Port wirft): als Versuch zählen, damit eine Datei den Dienst nie dauernd aufhält.
            var error = TabletErrors.Rule(TabletInboundRules.ReturnBookingFailed, $"Die Verbuchung ist gescheitert ({exception.GetType().Name}).");
            await RecordFailureAsync(message, run, error.Message, TabletInboundRules.ReturnBookingFailed, cancellationToken);
            return Result.Fail<ReturnBookingDto>(error);
        }
    }

    private async Task<Result<ReturnBookingDto>> BookCoreAsync(TabletInboundMessage message, TabletRun run, CancellationToken cancellationToken)
    {
        if (!ExternalOrderId.TryParse(message.ExternalOrderId, out var orderNumber, out var taskNumber))
        {
            return await RecordFailureAsync(message, run, "Die Kennung der Etappe ist ungültig.", TabletRules.ReturnUnreadable, cancellationToken);
        }

        // XR-21: Ist eine jüngere Rückdatei derselben Etappe schon verbucht, gilt sie.
        var siblings = (await inbound.ListByExternalOrderIdAsync(message.ExternalOrderId, cancellationToken))
            .Where(other => other.Id != message.Id)
            .ToList();
        if (siblings.Any(other => IsBooked(other.State) && other.ReceivedAt > message.ReceivedAt))
        {
            return await ReplaceAsync(message, cancellationToken);
        }

        var found = await orders.FindTaskAsync(orderNumber, taskNumber, cancellationToken);
        if (found.IsFailed)
        {
            return await RecordFailureAsync(message, run, "Die Etappe ist nicht lesbar: " + TabletInboundText.Describe(found.Errors), TabletInboundText.RuleOf(found.Errors), cancellationToken);
        }

        if (found.Value is not { } task)
        {
            // XR-33: nichts wird verbucht; wiederholbar, nach MaxInboundAttempts Fehlerordner.
            return await RecordFailureAsync(message, run, $"Die Etappe {message.ExternalOrderId} ist nicht zu finden.", TabletRules.ReturnUnknownTask, cancellationToken);
        }

        if (message.TaskId != task.TaskId)
        {
            message.AssignTask(task.TaskId);
            inbound.Update(message);
        }

        var content = TabletInboundMapping.ToReturn(message);
        var lookups = await resolver.ResolveAsync(ReturnPlanner.CollectKeys(content), cancellationToken);
        if (lookups.IsFailed)
        {
            return await RecordFailureAsync(message, run, "Die Schlüssel der Rückdatei sind nicht auflösbar: " + TabletInboundText.Describe(lookups.Errors), TabletInboundText.RuleOf(lookups.Errors), cancellationToken);
        }

        var plan = ReturnPlanner.Plan(content, TabletInboundMapping.ForBooking(task), lookups.Value);

        // C-075: RaiseStatusOnReturn ist «nein» – die Etappe bleibt «disponiert»; die Rückmeldung trägt 30.
        var booking = TabletBooking.FromPlan(plan, options.RaiseStatusOnReturn);

        Result<TabletBookingResult> booked;
        try
        {
            booked = await writer.ApplyReturnAsync(booking, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var error = TabletErrors.Rule(TabletInboundRules.ReturnBookingFailed, $"Die Verbuchung im Auftrag ist gescheitert ({exception.GetType().Name}).");
            await RecordFailureAsync(message, run, error.Message, TabletInboundRules.ReturnBookingFailed, cancellationToken);
            return Result.Fail<ReturnBookingDto>(error);
        }

        if (booked.IsFailed)
        {
            // Bauauftrag Welle 8: z. B. gesperrte Ist-Zeile – Fehler der Verbuchung, sichtbar, nichts überschrieben.
            var rule = TabletInboundText.RuleOf(booked.Errors) ?? TabletInboundRules.ReturnBookingFailed;
            await RecordFailureAsync(message, run, "Der Auftrag lehnt die Verbuchung ab: " + TabletInboundText.Describe(booked.Errors), rule, cancellationToken);
            return Result.Fail<ReturnBookingDto>(booked.Errors);
        }

        return await CompleteAsync(message, run, task, plan, booked.Value, siblings, cancellationToken);
    }

    private async Task<Result<ReturnBookingDto>> CompleteAsync(
        TabletInboundMessage message,
        TabletRun run,
        TabletTaskState task,
        TabletReturnPlan plan,
        TabletBookingResult result,
        IReadOnlyList<TabletInboundMessageSummary> siblings,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow.UtcDateTime;
        foreach (var outcome in plan.Positions)
        {
            message.SetPositionState(outcome.Sequence, outcome.State, outcome.Rule);
        }

        var unknownType = await AssignAttachmentsAsync(message, task, cancellationToken);
        string[] attachmentWarnings = unknownType ? [TabletRules.ReturnAttachmentUnknownType] : [];
        var warnings = plan.Warnings
            .Concat(result.Warnings)
            .Concat(attachmentWarnings)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        message.MarkBooked(now, warnings);
        inbound.Update(message);

        // XR-21: Die jüngste gilt; frühere Rückdateien derselben Etappe sind ersetzt.
        var released = new List<TabletInboundMessage>();
        foreach (var older in siblings.Where(other => other.ReceivedAt <= message.ReceivedAt
            && other.State is TabletInboundStates.Read or TabletInboundStates.Failed or TabletInboundStates.Booked or TabletInboundStates.BookedWithWarnings))
        {
            var entity = await inbound.FindAsync(older.Id, cancellationToken);
            if (entity is null)
            {
                continue;
            }

            var fileMayBeWaiting = entity.State == TabletInboundStates.Read
                || (entity.State == TabletInboundStates.Failed && entity.Attempts < options.MaxInboundAttempts);
            entity.MarkReplaced();
            inbound.Update(entity);
            if (fileMayBeWaiting)
            {
                released.Add(entity);
            }
        }

        var transfer = await transfers.FindByTaskAsync(task.TaskId, cancellationToken);
        if (transfer is not null)
        {
            transfer.RecordReturn(message.Id, now);
            transfers.Update(transfer);
        }
        else if (await transfers.FindByExternalOrderIdAsync(message.ExternalOrderId, cancellationToken) is null)
        {
            // Etappe, die noch XS:Dispo gesendet hat (XR-17): Stand neu. Gehört die Kennung schon einer
            // anderen (gelöschten) Etappe, bleibt der Stand weg, statt an der Eindeutigkeit zu scheitern.
            transfer = TabletTaskTransfer.Create(Guid.CreateVersion7(), task.TaskId, task.OrderNumber, task.TaskNumber);
            transfer.RecordReturn(message.Id, now);
            await transfers.AddAsync(transfer, cancellationToken);
        }

        var allWarnings = TabletInboundText.Split(message.Warnings);
        var withWarnings = message.State == TabletInboundStates.BookedWithWarnings;
        var text = withWarnings
            ? $"{message.ExternalOrderId}: Rückmeldung verbucht mit Warnungen ({string.Join(", ", allWarnings)})."
            : $"{message.ExternalOrderId}: Rückmeldung verbucht ({result.ChangedRows} Änderungen).";
        await events.AddAsync(
            TabletTransferEvent.Record(
                Guid.CreateVersion7(),
                run.Id,
                task.TaskId,
                message.ExternalOrderId,
                now,
                withWarnings ? TabletTransferEventKinds.ReturnWithWarnings : TabletTransferEventKinds.ReturnBooked,
                text,
                allWarnings.FirstOrDefault()),
            cancellationToken);
        FinishIfRunning(run);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Nach dem Speichern: Scheitert das Verschieben, holt der nächste Schritt es als Duplikat nach.
        await files.ArchiveAsync(message, cancellationToken);
        foreach (var entity in released)
        {
            await files.ArchiveAsync(entity, cancellationToken);
        }

        return Result.Ok(Dto(message, booked: true, text, allWarnings.FirstOrDefault(), result.ChangedRows));
    }

    /// <summary>
    /// Anhänge zur Etappe (XR-29, XR-30): Was die Etappe mit derselben Art und demselben Hash schon hat
    /// (wiederholte Rückdatei), bleibt nur bei seiner Rückdatei. Ein Dokument mit dem vorläufigen Namen des
    /// Einlesens erhält jetzt den Namen mit Kunde und Datum der Etappe (<see cref="ReturnPlanner.DocumentFileName"/>).
    /// Rückgabe: ein Anhang hat einen unbekannten Typ.
    /// </summary>
    private async Task<bool> AssignAttachmentsAsync(TabletInboundMessage message, TabletTaskState task, CancellationToken cancellationToken)
    {
        var list = await attachments.ListByMessageAsync(message.Id, cancellationToken);
        foreach (var summary in list)
        {
            var assign = summary.TaskId != task.TaskId;
            if (assign && await attachments.ExistsAsync(task.TaskId, summary.Kind, summary.Sha256, cancellationToken))
            {
                continue;
            }

            var name = DocumentName(summary, task, message.ExternalOrderId);
            if (!assign && name is null)
            {
                continue;
            }

            var attachment = await attachments.FindAsync(summary.Id, cancellationToken);
            if (attachment is null)
            {
                continue;
            }

            if (name is not null)
            {
                attachmentNames.Rename(attachment, name);
            }

            if (assign)
            {
                attachment.AssignTask(task.TaskId);
            }

            attachments.Update(attachment);
        }

        return list.Any(summary => string.Equals(summary.MediaType, AttachmentSniffer.UnknownMediaType, StringComparison.Ordinal));
    }

    /// <summary>
    /// XR-30: der endgültige Name eines Dokuments, das beim Einlesen den vorläufigen Namen
    /// «&lt;ORDER_ID&gt;-Anhang» erhielt (ohne Endung in <c>DESCRIPTION1</c>); sonst <c>null</c> (Name bleibt).
    /// </summary>
    internal static string? DocumentName(TabletAttachmentSummary summary, TabletTaskState task, string orderId)
    {
        if (summary.Kind != TabletAttachmentKinds.Document)
        {
            return null;
        }

        var extension = Path.GetExtension(summary.FileName);
        var provisional = TabletFileNames.SafeAttachmentName(null, ReceiveReturnFilesHandler.ProvisionalDocumentBase(orderId), extension);
        if (extension.Length == 0 || !string.Equals(summary.FileName, provisional, StringComparison.Ordinal))
        {
            return null;
        }

        var name = ReturnPlanner.DocumentFileName(task, orderId, null, extension);
        return string.Equals(name, summary.FileName, StringComparison.Ordinal) ? null : name;
    }

    private async Task<Result<ReturnBookingDto>> ReplaceAsync(TabletInboundMessage message, CancellationToken cancellationToken)
    {
        var fileMayBeWaiting = message.State == TabletInboundStates.Read || message.Attempts < options.MaxInboundAttempts;
        message.MarkReplaced();
        inbound.Update(message);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (fileMayBeWaiting)
        {
            await files.ArchiveAsync(message, cancellationToken);
        }

        return Result.Ok(Dto(message, booked: false, "Eine jüngere Rückdatei derselben Etappe ist bereits verbucht.", null, 0));
    }

    /// <summary>
    /// Hält einen gescheiterten Versuch fest (5.5: Versuch plus 1, Zustand 4, Ereignis 7) und speichert
    /// sofort, nur im Modul Tablet. Nach <c>MaxInboundAttempts</c> wandert die Datei in den Fehlerordner.
    /// </summary>
    private async Task<Result<ReturnBookingDto>> RecordFailureAsync(TabletInboundMessage message, TabletRun run, string text, string? rule, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow.UtcDateTime;
        message.MarkFailed(text);
        inbound.Update(message);

        var exhausted = message.Attempts >= options.MaxInboundAttempts;
        var eventText = exhausted
            ? $"{message.ExternalOrderId}: {text} Nach {message.Attempts} Versuchen in den Fehlerordner."
            : $"{message.ExternalOrderId}: {text} Versuch {message.Attempts} von {options.MaxInboundAttempts}.";
        await events.AddAsync(
            TabletTransferEvent.Record(Guid.CreateVersion7(), run.Id, message.TaskId, message.ExternalOrderId, now, TabletTransferEventKinds.Error, eventText, rule),
            cancellationToken);
        runs.MarkErrors(run);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (exhausted)
        {
            await files.MoveToErrorAsync(message, cancellationToken);
        }

        return Result.Ok(Dto(message, booked: false, text, rule, 0));
    }

    /// <summary>Ein Lauf, den erst die Verbuchung angelegt hat (Tag ohne neue Dateien), bleibt nicht «läuft».</summary>
    private void FinishIfRunning(TabletRun run)
    {
        if (run.IsRunning)
        {
            runs.Finish(run, run.Remarks.Length > 0 ? run.Remarks : "Einlesen: Rückmeldungen verbucht.", withErrors: false);
        }
    }

    private static bool IsBooked(int state) => state is TabletInboundStates.Booked or TabletInboundStates.BookedWithWarnings;

    internal static ReturnBookingDto Dto(TabletInboundMessage message, bool booked, string text, string? rule, int changedRows) => new(
        message.Id,
        message.ExternalOrderId,
        message.TaskId,
        message.State,
        message.Attempts,
        booked,
        text,
        rule,
        TabletInboundText.Split(message.Warnings),
        changedRows);
}
