using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Wms.Orders;

/// <summary>Status im Auftrag, die das WMS setzt oder prüft.</summary>
public static class WmsTaskStatus
{
    /// <summary>Status 21 der Helios-Etappe nach abgeschlossener Auslagerung auf Auftrag (WR-61; «Lagerausgang gebucht»).</summary>
    public const int IssueBooked = 21;

    /// <summary>Status 30 einer Auftragsposition (zurückgemeldet; WR-59 schliesst darauf).</summary>
    public const int PositionReported = 30;
}

/// <summary>
/// Lageraufträge am Gerät und in der Handbuchung (<see cref="IWmsDeviceOrders"/>; WR-51 bis WR-54, WR-61). Ändert nur
/// verfolgte Entitäten des Lager-Kontexts; gespeichert wird im Befehl des Aufrufers.
/// </summary>
/// <remarks>
/// Berichtigt: Abschluss nur mit der eigenen Sperre (F-WK-14), Verteilung und Fremdartikel im Buchungsdienst (F-WK-16),
/// alle Zeilen der Richtung abgeschlossen (F-WK-15), Datumsfenster der Geräteliste kalendarisch (F-WK-29).
/// </remarks>
public sealed class WmsDeviceOrders(
    IWmsOrderReader reader,
    IWmsOrderRepository orders,
    WmsTaskDirectory directory,
    IWmsOrderGateway orderGateway,
    IWmsUserSettings userSettings,
    IWmsBookingEngine engine,
    IWmsTrackingReader tracking,
    IWmsTaskReleaseHook releaseHook,
    IWarehouseNames names,
    WmsSettings settings,
    IDateTimeProvider clock,
    ILogger<WmsDeviceOrders> logger)
    : IWmsDeviceOrders
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<WmsDeviceOrderRow>> ListAsync(WmsDirection direction, Guid userId, DateOnly today, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return [];
        }

        var group = (await userSettings.GetAsync(userId, cancellationToken).ConfigureAwait(false))?.OrderGroup?.Trim() ?? string.Empty;
        var window = WindowFor(today, group, settings.UnboundedOrderGroupSet());
        var open = new List<Guid>();
        if (group.Length > 0)
        {
            var clientIds = await reader.ListClientIdsByOrderGroupAsync(group, WmsOrderLimits.MaxClientsPerGroup, cancellationToken).ConfigureAwait(false);
            if (clientIds.Count > 0)
            {
                open.AddRange(await OpenInWindowAsync(direction, clientIds, window, cancellationToken).ConfigureAwait(false));
            }
        }

        var locked = await reader.ListLockedTaskIdsAsync(userId, WmsOrderLimits.MaxDeviceTasks, cancellationToken).ConfigureAwait(false);
        var parts = await reader.GetTaskPartsAsync(open.Concat(locked).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var views = await directory.ViewsAsync(parts, cancellationToken).ConfigureAwait(false);
        var listed = views.Where(view => IsListed(view, direction, userId, window)).ToList();

        // Gekürzt wird erst nach Fenster und Sortierung, eigene Sperren nie.
        var free = listed.Where(view => view.LockedByUserId != userId)
            .OrderBy(view => view.DateFrom)
            .ThenBy(view => view.OrderNumber)
            .ThenBy(view => view.TaskNumber)
            .Take(WmsOrderLimits.MaxDeviceTasks);
        return listed.Where(view => view.LockedByUserId == userId)
            .Concat(free)
            .OrderBy(view => view.DateFrom)
            .ThenBy(view => view.OrderNumber)
            .ThenBy(view => view.TaskNumber)
            .Select(view => new WmsDeviceOrderRow(
                view.TaskId,
                view.OrderId,
                view.OrderNumber,
                view.TaskNumber,
                view.ClientName,
                view.DateFrom,
                Remarks(view),
                view.LockedByUserId is not null && view.LockedDirection == direction,
                view.LockedByUserId))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<WmsTaskLines?> GetLinesAsync(Guid taskId, WmsDirection direction, string language, CancellationToken cancellationToken)
    {
        var part = (await reader.GetTaskPartsAsync([taskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (part is null)
        {
            return null;
        }

        var view = (await directory.ViewsAsync([part], cancellationToken).ConfigureAwait(false)).FirstOrDefault();

        // Einlagern: Soll-Zeilen nur mit Tracking der Einlagerung (usp_WMS_SD_ORDE_GetOrderDetailListMoveIn.sql:59-79).
        if (direction == WmsDirection.Receipt && !await tracking.HasInboundTrackingAsync(taskId, cancellationToken).ConfigureAwait(false))
        {
            return new WmsTaskLines(taskId, part.OrderId, part.ClientId, view?.OrderTitle ?? string.Empty, []);
        }

        var rows = await reader.ListLinesAsync(taskId, direction, cancellationToken).ConfigureAwait(false);
        var lines = await directory.LineViewsAsync(rows, withHints: direction == WmsDirection.Issue, cancellationToken).ConfigureAwait(false);
        return new WmsTaskLines(taskId, part.OrderId, part.ClientId, view?.OrderTitle ?? string.Empty, lines);
    }

    /// <inheritdoc />
    public async Task<WmsTaskLock?> GetLockAsync(Guid taskId, WmsDirection direction, CancellationToken cancellationToken)
    {
        var part = (await reader.GetTaskPartsAsync([taskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (part?.LockedByUserId is not { } holder || part.LockedDirection != direction)
        {
            return null;
        }

        return new WmsTaskLock(taskId, direction, holder, await UserNameAsync(holder, cancellationToken).ConfigureAwait(false), part.LockedAt ?? DateTimeOffset.MinValue);
    }

    /// <inheritdoc />
    public async Task<Result<WmsTaskLock>> AcceptAsync(Guid taskId, WmsDirection direction, Guid userId, CancellationToken cancellationToken)
    {
        var order = await orders.GetByTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail<WmsTaskLock>(TaskNotFound(taskId));
        }

        var task = order.GetTask(taskId);
        if (task.ClosedAt is not null)
        {
            return Result.Fail<WmsTaskLock>(WmsErrors.Rule(WmsRuleNames.TaskClosed, "Der Lagerauftrag ist abgeschlossen."));
        }

        var now = clock.UtcNow;
        try
        {
            order.Lock(taskId, userId, direction, now, isAdministrator: false);
        }
        catch (BusinessRuleViolationException exception) when (exception.Rule == WmsRuleNames.TaskLocked && task.LockedByUserId is { } holder)
        {
            var holderName = await UserNameAsync(holder, cancellationToken).ConfigureAwait(false);
            return Result.Fail<WmsTaskLock>(WmsErrors.Rule(WmsRuleNames.TaskLocked, LockedText(holderName)));
        }
        catch (DomainException exception)
        {
            return Result.Fail<WmsTaskLock>(WmsErrors.FromException(exception));
        }

        orders.Update(order);
        return Result.Ok(new WmsTaskLock(taskId, direction, userId, await UserNameAsync(userId, cancellationToken).ConfigureAwait(false), now));
    }

    /// <inheritdoc />
    public async Task<Result> ReleaseAsync(Guid taskId, WmsDirection direction, Guid userId, bool isAdministrator, CancellationToken cancellationToken)
    {
        var order = await orders.GetByTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail(TaskNotFound(taskId));
        }

        var task = order.GetTask(taskId);
        var held = task.LockedByUserId is not null && task.LockedDirection == direction;
        try
        {
            order.Release(taskId, userId, direction, isAdministrator);
        }
        catch (DomainException exception)
        {
            return Result.Fail(WmsErrors.FromException(exception));
        }

        if (held)
        {
            orders.Update(order);
            await releaseHook.OnReleasedAsync(taskId, (int)direction, cancellationToken).ConfigureAwait(false);
        }

        return Result.Ok();
    }

    /// <inheritdoc />
    public async Task<Result<WmsBookingResult>> CompleteAsync(
        Guid taskId,
        WmsDirection direction,
        WmsBookingInput input,
        bool allowOverbooking,
        bool allowAdditionalItems,
        Guid userId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        // WR-40: Ein wiederholter Abschluss (Gerät ohne Antwort) liefert das gespeicherte Ergebnis. Die Sperre ist nach dem
        // ersten Abschluss frei; ohne diese Prüfung käme sonst «nicht in Ihrer Bearbeitung» (Nachprüfung WB, W5).
        if (await engine.FindAsync(input.BookingId, cancellationToken).ConfigureAwait(false) is { } earlier)
        {
            return Result.Ok(earlier);
        }

        var order = await orders.GetByTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail<WmsBookingResult>(TaskNotFound(taskId));
        }

        // F-WK-14: nur mit der eigenen Sperre dieser Richtung.
        var task = order.GetTask(taskId);
        if (task.LockedByUserId != userId || task.LockedDirection != direction)
        {
            return Result.Fail<WmsBookingResult>(WmsErrors.Rule(
                WmsRuleNames.TaskNotLocked,
                "Die Etappe ist nicht in Ihrer Bearbeitung; bitte zuerst annehmen."));
        }

        if (order.ClientId.Value != input.ClientId)
        {
            return Result.Fail<WmsBookingResult>(WmsErrors.Rule(WmsRuleNames.LineWrongClient, "Die Buchung gehört nicht zum Lagerkunden des Auftrags."));
        }

        if (!orderGateway.IsAvailable)
        {
            return Result.Fail<WmsBookingResult>(IntegrationErrors.Unavailable(UnavailableWmsOrderGateway.PortName));
        }

        var info = (await orderGateway.GetTasksAsync([taskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (info is null || info.IsDeleted)
        {
            return Result.Fail<WmsBookingResult>(TaskNotFound(taskId));
        }

        var context = new WmsOrderBookingContext(order.OrderId, taskId, info.OrderNumber, info.TaskNumber, direction, allowOverbooking, allowAdditionalItems);
        var kind = direction == WmsDirection.Issue ? WmsBookingKind.IssueForOrder : WmsBookingKind.ReceiveForOrder;
        var result = await engine.BookAsync(kind, input, context, userId, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess && result.Value.Applied && !result.Value.WasRepeated && direction == WmsDirection.Issue)
        {
            // WR-61: bis die Nachmeldung gelingt, holt der Abgleich nach.
            order.MarkTaskStatusSync(taskId, SyncState.Pending);
            orders.Update(order);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<Result> NotifyTaskStatusAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var order = await orders.GetByTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail(TaskNotFound(taskId));
        }

        var result = await RaiseAsync(taskId, cancellationToken).ConfigureAwait(false);
        order.MarkTaskStatusSync(taskId, result.IsSuccess ? SyncState.Done : SyncState.Pending, result.IsSuccess ? null : Note(result));
        orders.Update(order);
        return result;
    }

    /// <summary>Hebt die Helios-Etappe über den Port auf 21 (nie gesenkt); Ausnahmen werden zum Fehler.</summary>
    internal async Task<Result> RaiseAsync(Guid taskId, CancellationToken cancellationToken)
    {
        if (!orderGateway.IsAvailable)
        {
            return Result.Fail(IntegrationErrors.Unavailable(UnavailableWmsOrderGateway.PortName));
        }

        try
        {
            return await orderGateway.RaiseTaskStatusAsync(taskId, WmsTaskStatus.IssueBooked, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Nachmeldung der Etappe {TaskId} an den Auftrag gescheitert; der Abgleich holt nach.", taskId);
            return Result.Fail(new Shared.Application.Errors.BusinessRuleError("Der Auftrag war nicht erreichbar."));
        }
    }

    /// <summary>Text «in Bearbeitung von ‹Name›» (WR-51).</summary>
    internal static string LockedText(string holderName) =>
        string.Create(CultureInfo.InvariantCulture, $"in Bearbeitung von {(holderName.Length > 0 ? holderName : "einem anderen Benutzer")}");

    /// <summary>Bemerkung der Geräteliste: Titel, Name der Etappe, Volumen, Anweisungen (WR-52).</summary>
    internal static string Remarks(WmsTaskView view) =>
        string.Join(", ", new[] { view.OrderTitle, view.TaskName, view.Volume, view.Instructions }
            .Select(text => (text ?? string.Empty).Trim())
            .Where(text => text.Length > 0));

    /// <summary>
    /// Datumsfenster der Geräteliste (WR-52): <see cref="DeviceListWindow.For"/>, aber immer ab heute. Auch für die
    /// Auftragsgruppen ohne Grenze («IET») begrenzt das Original nur das Ende (<c>usp_WMS_SD_ORDE_GetOrderList.sql:34</c>,
    /// <c>:45-47</c>, <c>:86</c>); überfällige Etappen erscheinen dort nicht.
    /// </summary>
    internal static DeviceListWindow WindowFor(DateOnly today, string orderGroup, IReadOnlySet<string> unbounded)
    {
        var window = DeviceListWindow.For(today, orderGroup, unbounded);
        return window.From is null ? window with { From = today } : window;
    }

    /// <summary>
    /// Freie, offene Etappen der Lagerkunden, deren Etappe im Auftrag nicht gelöscht, «in Disposition zeigen» und im
    /// Fenster ist (WR-52). Das WMS kennt das Datum nicht: Es liefert alle offenen Etappen mit ihrem Auftrag (bis
    /// <see cref="WmsOrderLimits.MaxOpenTasks"/>), der Auftrag filtert Datum und Anzeige je 200 Aufträge; gekürzt wird erst
    /// danach. Wie das Original filtert damit die Abfrage das Datum, nicht die Liste (<c>…GetOrderList.sql:80</c>, <c>:86</c>).
    /// </summary>
    internal async Task<IReadOnlyList<Guid>> OpenInWindowAsync(
        WmsDirection direction,
        IReadOnlyCollection<Guid> clientIds,
        DeviceListWindow window,
        CancellationToken cancellationToken)
    {
        if (!orderGateway.IsAvailable)
        {
            return [];
        }

        var open = await reader.ListOpenTasksAsync(direction, clientIds, WmsOrderLimits.MaxOpenTasks, cancellationToken).ConfigureAwait(false);
        if (open.Count >= WmsOrderLimits.MaxOpenTasks)
        {
            logger.LogWarning(
                "Geräteliste: mehr als {Limit} offene Etappen der Auftragsgruppe; ältere bleiben ungeprüft. Offene Lageraufträge abschliessen.",
                WmsOrderLimits.MaxOpenTasks);
        }

        if (open.Count == 0)
        {
            return [];
        }

        var openIds = open.Select(task => task.TaskId).ToHashSet();
        var from = window.From ?? DateOnly.MinValue;
        var to = window.To ?? DateOnly.MaxValue;
        var result = new List<Guid>();
        foreach (var chunk in open.Select(task => task.OrderId).Distinct().Chunk(WmsOrderLimits.MaxPortIds))
        {
            var inWindow = await orderGateway.ListTaskIdsAsync(chunk, from, to, shownInSchedulingOnly: true, cancellationToken).ConfigureAwait(false);
            result.AddRange(inWindow.Where(openIds.Contains));
            if (result.Count >= WmsOrderLimits.MaxTasksPerPeriod)
            {
                break;
            }
        }

        return result.Distinct().Take(WmsOrderLimits.MaxTasksPerPeriod).ToList();
    }

    /// <summary>WR-52: eigene Sperre in der Richtung immer; sonst frei, nicht gelöscht, «in Disposition zeigen», im Fenster.</summary>
    internal static bool IsListed(WmsTaskView view, WmsDirection direction, Guid userId, DeviceListWindow window)
    {
        if (view.LockedByUserId == userId)
        {
            return view.LockedDirection == direction;
        }

        return view.LockedByUserId is null && !view.IsDeleted && view.ShowInScheduling && window.Contains(view.DateFrom);
    }

    private static string Note(Result result) =>
        result.Errors.FirstOrDefault()?.Message ?? "Nachmeldung gescheitert.";

    private static Shared.Application.Errors.NotFoundError TaskNotFound(Guid taskId)
    {
        var error = WmsErrors.NotFound("Etappe", taskId);
        error.WithMetadata(Shared.Application.Errors.BusinessRuleError.RuleMetadataKey, WmsRuleNames.TaskNotFound);
        return error;
    }

    private async Task<string> UserNameAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!names.IsAvailable)
        {
            return string.Empty;
        }

        var users = await names.GetUsersAsync([userId], cancellationToken).ConfigureAwait(false);
        return users.FirstOrDefault()?.DisplayName ?? string.Empty;
    }
}
