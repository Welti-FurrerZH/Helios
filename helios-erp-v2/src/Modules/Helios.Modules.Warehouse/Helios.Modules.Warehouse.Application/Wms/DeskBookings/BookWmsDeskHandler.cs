using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Handbuchung der Kundenartikel (Entwurf «WMS-Kern» 4.12, Ablauf 5): (1) Rechte und Lagerkunde, (2) Wiederholung,
/// (3) Kundenartikel und Fächer lesen, Regeln je Zeile, (4) Buchungsart und Zeilen des Buchungsdienstes, (5) buchen –
/// ohne Lagerauftrag über <see cref="IWmsBookingEngine"/>, mit Lagerauftrag über Annehmen und Abschluss der Richtung –,
/// (6) beim Auslagern auf Auftrag als letzter Schritt die Nachmeldung. Gespeichert wird einmal im Befehl.
/// </summary>
/// <remarks>
/// Die Antwort mit Zeilenmeldungen ist ein gelungenes <c>Result</c>, und <c>UnitOfWorkBehavior</c> speichert dann. Lehnt
/// der Buchungsdienst ab, verwirft der Befehl deshalb alle ungespeicherten Änderungen des Lagers (Ablauf 5, Schritt 5d):
/// Sperre und Zustand 21 aus dem Annehmen fallen weg, die Etappe ist danach wie vorher. Nachprüfung W5: Die Sperre wird
/// in beiden Richtungen gelesen (5a), eine Wiederholung liefert das gespeicherte Ergebnis nur für denselben Lagerkunden
/// (2), und die Zeilen ohne Lieferung zählt die Warnung nach dem Abschluss an den verfolgten Zeilen der Richtung.
/// </remarks>
public sealed class BookWmsDeskHandler(
    IWmsBookingEngine engine,
    IWmsDeviceOrders deviceOrders,
    IWmsTaskDirectory taskDirectory,
    IWmsTaskReleaseHook releaseHook,
    IWmsClientDirectory clients,
    IWmsItemReader items,
    IWmsDeskLocations locations,
    IWmsOrderRepository orders,
    IWmsBookingRepository bookings,
    IStockBookingSession session,
    ICurrentUser currentUser,
    ILogger<BookWmsDeskHandler> logger)
    : ICommandHandler<BookWmsDesk, WmsBookingResult>
{
    /// <inheritdoc />
    public async Task<Result<WmsBookingResult>> Handle(BookWmsDesk request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // (1) WR-99: beide Rechte; der Lagerkunde muss sichtbar sein (WR-94).
        var allowed = WmsDeskAccess.EnsureEdit(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var client = await WmsDeskAccess.GetVisibleClientAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult();
        }

        // (2) WR-40: derselbe Vorgang noch einmal ändert nichts – auch nicht die Sperre einer Etappe. Das gespeicherte
        // Ergebnis (Meldungen, Seriennummern) gibt es nur für den Lagerkunden des Vorgangs.
        if (await engine.FindAsync(request.BookingId, cancellationToken).ConfigureAwait(false) is { } earlier)
        {
            var stored = await bookings.FindAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
            return stored?.ClientId?.Value == request.ClientId
                ? Result.Ok(earlier with { WasRepeated = true })
                : Result.Fail<WmsBookingResult>(WarehouseErrors.Rule(WmsBookingRuleNames.BookingIdUsed, "Die Id des Vorgangs gehört schon zu einer anderen Lagerbuchung."));
        }

        // (3) Kundenartikel, Fächer, Regeln je Zeile (WR-91, WR-92, WR-94).
        var lines = request.Lines.OrderBy(line => line.LineNumber).ToList();
        var issues = await CheckLinesAsync(request, client.Value, lines, cancellationToken).ConfigureAwait(false);
        if (issues.Count > 0)
        {
            return Result.Ok(Refused(request.BookingId, issues));
        }

        // (4) Buchungsart (WR-93) und Zeilen des Buchungsdienstes: je Seriennummer eine Zeile, je Mengenartikel eine.
        var kind = WmsDeskBookingPlan.KindFor(request.Mode, request.TaskId is not null)
            ?? throw new InvalidOperationException("Umlagern mit Etappe ist von den Regeln je Zeile abgelehnt.");
        var input = new WmsBookingInput(
            request.BookingId,
            request.ClientId,
            WmsDeskLinePlan.EngineLines(request.Mode, lines),
            WmsBookingEngine.OriginMask,
            RegisterMissingSerials: request.RegisterNewSerials && kind == WmsBookingKind.Store);
        var userId = currentUser.Id?.Value;

        // (5) Ohne Lagerauftrag.
        if (request.TaskId is not { } taskId)
        {
            var booked = await engine.BookAsync(kind, input, null, userId, cancellationToken).ConfigureAwait(false);
            return Finish(booked);
        }

        // (5) Mit Lagerauftrag: Abschluss der Richtung der Etappe (WR-93, WR-53, WR-54).
        if (userId is not { } bookerId)
        {
            return Result.Fail(new UnauthorizedError());
        }

        return await BookForTaskAsync(request, client.Value, taskId, bookerId, input, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<WmsBookingResult>> BookForTaskAsync(
        BookWmsDesk request,
        WmsClientInfo client,
        Guid taskId,
        Guid userId,
        WmsBookingInput input,
        CancellationToken cancellationToken)
    {
        var direction = WmsDeskLinePlan.DirectionOf(request.Mode)
            ?? throw new InvalidOperationException("Umlagern mit Etappe ist von den Regeln je Zeile abgelehnt.");

        // (5a) Vor jeder Änderung nur lesen.
        var task = await taskDirectory.GetTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (task is null || task.IsDeleted)
        {
            return Result.Ok(Refused(request.BookingId, [Whole(WmsRuleNames.TaskNotFound, "Die Etappe gibt es nicht oder sie hat keinen Lagerauftrag.")]));
        }

        var taskLabel = WmsDeskTexts.TaskLabel(task.OrderNumber, task.TaskNumber);
        if (task.ClientId != request.ClientId)
        {
            return Result.Ok(Refused(request.BookingId, [Whole(
                WmsDeskRuleNames.TaskWrongClient,
                $"Die Etappe {taskLabel} gehört nicht zum Lagerkunden {client.Name}.")]));
        }

        var openLines = (await taskDirectory.ListLinesAsync(taskId, direction, cancellationToken).ConfigureAwait(false))
            .Where(line => line.State < WmsProcessingState.Completed)
            .ToList();
        if (openLines.Count == 0)
        {
            return Result.Ok(Refused(request.BookingId, [Whole(
                WmsRuleNames.TaskCompleted,
                $"Die {WmsDeskTexts.DirectionText(direction)} der Etappe {taskLabel} ist abgeschlossen.")]));
        }

        if (openLines.Count > WmsDeskLimits.MaxTaskLines)
        {
            return Result.Ok(Refused(request.BookingId, [Whole(WmsDeskRuleNames.TaskTooLarge, WmsDeskTexts.TaskTooLarge(taskLabel))]));
        }

        // Die Sperre gilt für die ganze Etappe (eine Richtung zur Zeit, WR-51): Eine Sperre in der anderen Richtung
        // erkennt GetLockAsync für diese Richtung nicht; die Sicht der Etappe trägt sie unabhängig von der Richtung.
        var heldLock = await deviceOrders.GetLockAsync(taskId, direction, cancellationToken).ConfigureAwait(false);
        if (heldLock is null && task.LockedByUserId is { } holder && task.LockedDirection is { } lockedDirection && lockedDirection != direction)
        {
            var other = await deviceOrders.GetLockAsync(taskId, lockedDirection, cancellationToken).ConfigureAwait(false);
            if ((other?.UserId ?? holder) == userId)
            {
                return Result.Ok(Refused(request.BookingId, [Whole(
                    WmsDeskRuleNames.TaskLockedOtherDirection,
                    $"Sie bearbeiten die {WmsDeskTexts.DirectionText(lockedDirection)} der Etappe {taskLabel}: Schliessen Sie sie zuerst ab oder brechen Sie sie ab.")]));
            }

            heldLock = other ?? new WmsTaskLock(taskId, lockedDirection, holder, task.LockedByName ?? string.Empty, DateTimeOffset.MinValue);
        }

        if (heldLock is not null && heldLock.UserId != userId)
        {
            return Result.Ok(Refused(request.BookingId, [Locked(taskLabel, WmsDeviceOrders.LockedText(heldLock.UserName))]));
        }

        // (5b) Annehmen, wenn die Etappe nicht schon vom Buchenden gesperrt ist (verfolgt, nicht gespeichert). Sperrt ein
        // anderer Benutzer zwischen Lesen und Annehmen, antwortet der Befehl wie in 5a.
        if (heldLock is null)
        {
            var accepted = await deviceOrders.AcceptAsync(taskId, direction, userId, cancellationToken).ConfigureAwait(false);
            if (accepted.IsFailed)
            {
                session.DiscardUnsavedChanges();
                return RuleOf(accepted) == WmsRuleNames.TaskLocked
                    ? Result.Ok(Refused(request.BookingId, [Locked(taskLabel, LockedTextOf(accepted.Errors[0].Message))]))
                    : accepted.ToResult<WmsBookingResult>();
            }
        }

        // (5c) Abschluss der Richtung, ohne Überbuchen und ohne Fremdartikel.
        Result<WmsBookingResult> completed;
        try
        {
            completed = await deviceOrders
                .CompleteAsync(taskId, direction, input, false, false, userId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            session.DiscardUnsavedChanges();
            throw;
        }

        // (5d) Ablehnung: alles Ungespeicherte verwerfen, kein Haken, keine Nachmeldung.
        if (completed.IsFailed || !completed.Value.Applied)
        {
            session.DiscardUnsavedChanges();
            return completed;
        }

        // (5e) Scanliste derselben Etappe und Richtung verwerfen (Teil 3).
        await releaseHook.OnReleasedAsync(taskId, (int)direction, cancellationToken).ConfigureAwait(false);

        var withoutDelivery = await CountWithoutDeliveryAsync(taskId, direction, openLines, cancellationToken).ConfigureAwait(false);
        var result = completed.Value with
        {
            Issues = [.. completed.Value.Issues, ClosedDirection(direction, taskLabel, withoutDelivery)],
        };

        // (6) Nur beim Auslagern: Nachmeldung als letzter Schritt; scheitert sie, gilt die Buchung (WR-61).
        if (direction == WmsDirection.Issue)
        {
            await NotifyAsync(taskId, cancellationToken).ConfigureAwait(false);
        }

        return Result.Ok(result);
    }

    private async Task NotifyAsync(Guid taskId, CancellationToken cancellationToken)
    {
        try
        {
            var notified = await deviceOrders.NotifyTaskStatusAsync(taskId, cancellationToken).ConfigureAwait(false);
            if (notified.IsFailed)
            {
                logger.LogWarning(
                    "Nachmeldung der Etappe {TaskId} nach der Handbuchung gescheitert; der Abgleich holt sie nach.",
                    taskId);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                exception,
                "Nachmeldung der Etappe {TaskId} nach der Handbuchung gescheitert; der Abgleich holt sie nach.",
                taskId);
        }
    }

    private async Task<List<WmsBookingIssue>> CheckLinesAsync(
        BookWmsDesk request,
        WmsClientInfo client,
        IReadOnlyList<WmsDeskLineInput> lines,
        CancellationToken cancellationToken)
    {
        var summaries = await WmsItemLookup.FindAsync(items, lines.Select(line => line.ItemId), cancellationToken).ConfigureAwait(false);
        var context = await locations.LoadAsync(cancellationToken).ConfigureAwait(false);
        var locationIds = lines
            .SelectMany(line => new[] { line.SourceLocationId, line.TargetLocationId })
            .OfType<Guid>()
            .ToList();
        var facts = await locations.GetFactsAsync(context, locationIds, cancellationToken).ConfigureAwait(false);

        var issues = new List<WmsBookingIssue>();
        var firstLineOfKey = new Dictionary<(Guid Item, Guid? Source, Guid? Target), int>();
        foreach (var line in lines)
        {
            summaries.TryGetValue(line.ItemId, out var item);
            var itemOfClient = item is not null && item.ClientId == request.ClientId;
            var source = request.Mode is BookingMode.Remove or BookingMode.Move ? line.SourceLocationId : null;
            var target = request.Mode is BookingMode.Store or BookingMode.Move ? line.TargetLocationId : null;
            int? duplicateOf = null;
            if (!firstLineOfKey.TryAdd((line.ItemId, source, target), line.LineNumber))
            {
                duplicateOf = firstLineOfKey[(line.ItemId, source, target)];
            }

            issues.AddRange(WmsDeskLineRules.Validate(new WmsDeskLineFacts(
                line.LineNumber,
                request.Mode,
                itemOfClient,
                itemOfClient && item!.IsActive && !item.IsDeleted,
                item?.HasSerialNumbers ?? false,
                line.Quantity,
                line.SerialNumbers ?? [],
                source is { } sourceId ? facts.GetValueOrDefault(sourceId) : null,
                target is { } targetId ? facts.GetValueOrDefault(targetId) : null,
                line.Description,
                duplicateOf,
                request.TaskId is not null,
                item?.Number ?? string.Empty,
                client.Name)));
        }

        issues.AddRange(WmsDeskLineRules.DuplicateSerials(lines.Select(line => (line.LineNumber, line.SerialNumbers ?? (IReadOnlyList<string>)[]))));
        return issues.OrderBy(issue => issue.LineNumber).ToList();
    }

    private Result<WmsBookingResult> Finish(Result<WmsBookingResult> booked)
    {
        // Ohne Lagerauftrag hinterlässt der Buchungsdienst bei einer Ablehnung nichts (8.6); verworfen wird trotzdem,
        // damit die Antwort sicher ohne Änderung bleibt.
        if (booked.IsFailed || !booked.Value.Applied)
        {
            session.DiscardUnsavedChanges();
        }

        return booked;
    }

    /// <summary>
    /// Offene Zeilen der Richtung, die nach dem Abschluss keine Lieferung haben. Gezählt an den verfolgten Zeilen des
    /// Lagerauftrags (der Abschluss hat sie geändert, gespeichert ist noch nichts): Eine zweite Zeile desselben
    /// Kundenartikels ohne Zuteilung zählt mit (Nachprüfung W5; vorher galt jede Zeile eines gebuchten Artikels als geliefert).
    /// </summary>
    private async Task<int> CountWithoutDeliveryAsync(
        Guid taskId,
        WmsDirection direction,
        IReadOnlyList<WmsTaskLineView> openLines,
        CancellationToken cancellationToken)
    {
        var order = await orders.GetByTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return openLines.Count(line => line.DeliveredQuantity == 0m);
        }

        var open = openLines.Select(line => line.LineId).ToHashSet();
        return order.LinesOf(taskId, direction).Count(line => open.Contains(line.Id.Value) && line.DeliveredQuantity == 0m);
    }

    private static WmsBookingIssue ClosedDirection(WmsDirection direction, string taskLabel, int withoutDelivery)
    {
        return new WmsBookingIssue(
            0,
            WmsDeskRuleNames.TaskClosedDirection,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Die {WmsDeskTexts.DirectionText(direction)} der Etappe {taskLabel} ist abgeschlossen; {withoutDelivery} Zeilen ohne Lieferung."),
            true);
    }

    private static WmsBookingIssue Whole(string rule, string message) => new(0, rule, message, false);

    /// <summary>«Die Etappe ‹Nr›-M‹n› ist in Bearbeitung von ‹Name›.» (WR-51).</summary>
    private static WmsBookingIssue Locked(string taskLabel, string lockedText) =>
        Whole(WmsRuleNames.TaskLocked, $"Die Etappe {taskLabel} ist {lockedText}.");

    /// <summary>Der Text «in Bearbeitung von ‹Name›» aus der Meldung des Annehmens (WR-51).</summary>
    private static string LockedTextOf(string message) =>
        message.StartsWith("in Bearbeitung", StringComparison.Ordinal) ? message : WmsDeviceOrders.LockedText(string.Empty);

    /// <summary>Der Regelname des ersten Fehlers, sonst <c>null</c>.</summary>
    private static string? RuleOf(IResultBase result) =>
        result.Errors
            .Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null)
            .FirstOrDefault();

    private static WmsBookingResult Refused(Guid bookingId, IReadOnlyList<WmsBookingIssue> issues) =>
        new(bookingId, false, false, 0, 0m, issues, []);
}
