using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Orders;

/// <summary>
/// Auftrag erfassen (5.10 Punkt 1 und 2; Original <c>EditOrder</c> <c>OR:27-104</c>, <c>BL:893-1001</c>): Funktion
/// <c>orders.edit</c>, Status 14 oder 15 (WR-P40), Dokumente (WR-P45), Teil 1 legt den Auftrag mit Herkunft «Portal» an
/// (B-4, WR-P42 über den Vorgangsschlüssel); in derselben Speicherung Bestätigung und Hinweis an die Disposition (WR-P50)
/// und das Protokoll <c>order_created</c> (WR-P61). Dieselbe Anfrage noch einmal liefert denselben Auftrag ohne neue Mail.
/// </summary>
public sealed class CreatePortalOrderHandler(
    IPortalAccessGuard guard,
    IWmsPortalOrderIntake intake,
    IWmsPortalOrderDirectory directory,
    IPortalOrderReplays replays,
    IPortalNotificationRepository notifications,
    IPortalEventLog events,
    PortalSettings settings,
    IDateTimeProvider clock) : ICommandHandler<CreatePortalOrder, PortalOrderSaved>
{
    public async Task<Result<PortalOrderSaved>> Handle(CreatePortalOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = guard.Require(PortalFunctions.OrdersEdit);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<PortalOrderSaved>();
        }

        var principal = allowed.Value;
        var today = clock.Today;
        var replayed = await replays.FindAsync(principal.AccountId, PortalOrderEvents.Created, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        if (replayed is { } earlierOrderId)
        {
            var earlier = await directory.GetAsync(principal.WmsClientId, earlierOrderId, cancellationToken).ConfigureAwait(false);
            return earlier is null
                ? Result.Fail<PortalOrderSaved>(PortalOrderErrors.OrderNotFound(earlierOrderId))
                : Result.Ok(PortalOrderViews.Saved(earlier, today));
        }

        var status = PortalOrderStatus.Validate(request.Input.Status, isNew: true, currentTaskStatus: 0);
        if (status.IsFailed)
        {
            return PortalOrderErrors.From<PortalOrderSaved>(status);
        }

        var documents = PortalOrderDocuments.Check(request.Input.Documents, settings.MaxUploadMegabytes);
        if (documents.IsFailed)
        {
            return documents.ToResult<PortalOrderSaved>();
        }

        var origin = new WmsOrderOrigin(principal.AccountId.Value, request.IdempotencyKey);
        var created = await intake.CreateAsync(principal.WmsClientId, request.Input with { Documents = documents.Value }, origin, cancellationToken)
            .ConfigureAwait(false);
        if (created.IsFailed)
        {
            return PortalOrderErrors.FromIntake<PortalOrderSaved>(created);
        }

        var order = created.Value;
        foreach (var notification in PortalOrderNotices.ForSaved(principal, order, isNew: true, today, clock.UtcNow))
        {
            notifications.Add(notification);
        }

        events.Append(PortalOrderEvents.Created, principal.WmsClientId, principal.AccountId, order.OrderId,
            PortalOrderEvents.Detail(order.OrderNumber, request.IdempotencyKey));
        return Result.Ok(PortalOrderViews.Saved(order, today));
    }
}

/// <summary>
/// Auftrag ändern (5.10 Punkt 3): nur ein Auftrag des eigenen Lagerkunden (WR-P23, berichtigt WF-P17), Status nach
/// WR-P40, ob noch änderbar entscheidet Teil 1 (WR-P41: sonst 409 und keine Mail, berichtigt WF-P01). Danach Bestätigung
/// «Änderung» bzw. «Reservation» und Hinweis an die Disposition.
/// </summary>
public sealed class UpdatePortalOrderHandler(
    IPortalAccessGuard guard,
    IWmsPortalOrderIntake intake,
    IWmsPortalOrderDirectory directory,
    IPortalOrderReplays replays,
    IPortalNotificationRepository notifications,
    IPortalEventLog events,
    PortalSettings settings,
    IDateTimeProvider clock) : ICommandHandler<UpdatePortalOrder, PortalOrderSaved>
{
    public async Task<Result<PortalOrderSaved>> Handle(UpdatePortalOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = guard.Require(PortalFunctions.OrdersEdit);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<PortalOrderSaved>();
        }

        var principal = allowed.Value;
        var today = clock.Today;
        var current = await directory.GetAsync(principal.WmsClientId, request.Id, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            return Result.Fail<PortalOrderSaved>(PortalOrderErrors.OrderNotFound(request.Id));
        }

        var replayed = await replays.FindAsync(principal.AccountId, PortalOrderEvents.Changed, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        if (replayed == request.Id)
        {
            return Result.Ok(PortalOrderViews.Saved(current, today));
        }

        var status = PortalOrderStatus.Validate(request.Input.Status, isNew: false, current.TaskStatus);
        if (status.IsFailed)
        {
            return PortalOrderErrors.From<PortalOrderSaved>(status);
        }

        var documents = PortalOrderDocuments.Check(request.Input.Documents, settings.MaxUploadMegabytes);
        if (documents.IsFailed)
        {
            return documents.ToResult<PortalOrderSaved>();
        }

        var origin = new WmsOrderOrigin(principal.AccountId.Value, request.IdempotencyKey);
        var input = request.Input with
        {
            Status = PortalOrderStatusInput.ForUpdate(request.Input.Status, current.TaskStatus),
            Documents = documents.Value,
        };
        var updated = await intake.UpdateAsync(principal.WmsClientId, request.Id, request.Version, input, origin, cancellationToken)
            .ConfigureAwait(false);
        if (updated.IsFailed)
        {
            return PortalOrderErrors.FromIntake<PortalOrderSaved>(updated);
        }

        var order = updated.Value;
        foreach (var notification in PortalOrderNotices.ForSaved(principal, order, isNew: false, today, clock.UtcNow))
        {
            notifications.Add(notification);
        }

        events.Append(PortalOrderEvents.Changed, principal.WmsClientId, principal.AccountId, order.OrderId,
            PortalOrderEvents.Detail(order.OrderNumber, request.IdempotencyKey));
        return Result.Ok(PortalOrderViews.Saved(order, today));
    }
}

/// <summary>
/// Auftrag löschen (5.10 Punkt 4; Original <c>DeleteOrder</c> <c>OR:419-465</c>, <c>BL:1352-1517</c>): nur ein Auftrag
/// des eigenen Lagerkunden (berichtigt WF-P03), ob löschbar entscheidet Teil 1 (WR-P41: sonst 409 und keine Mail,
/// berichtigt WF-P02); danach die Löschmeldung aus der Momentaufnahme (WR-P51, WR-P56). Noch nicht gesendete
/// Bestätigungen und Hinweise desselben Auftrags werden in derselben Speicherung abgebrochen (die Bestätigung bräuchte
/// das PDF des gelöschten Auftrags).
/// </summary>
public sealed class DeletePortalOrderHandler(
    IPortalAccessGuard guard,
    IWmsPortalOrderIntake intake,
    IWmsPortalOrderDirectory directory,
    IPortalOrderReplays replays,
    IPortalNotificationRepository notifications,
    IPortalOrderNotifications orderNotifications,
    IPortalEventLog events,
    IDateTimeProvider clock) : ICommandHandler<DeletePortalOrder>
{
    public async Task<Result> Handle(DeletePortalOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = guard.Require(PortalFunctions.OrdersDelete);
        if (allowed.IsFailed)
        {
            return allowed.ToResult();
        }

        var principal = allowed.Value;
        var replayed = await replays.FindAsync(principal.AccountId, PortalOrderEvents.Deleted, request.IdempotencyKey, cancellationToken).ConfigureAwait(false);
        if (replayed == request.Id)
        {
            return Result.Ok();
        }

        var current = await directory.GetAsync(principal.WmsClientId, request.Id, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            return Result.Fail(PortalOrderErrors.OrderNotFound(request.Id));
        }

        var origin = new WmsOrderOrigin(principal.AccountId.Value, request.IdempotencyKey);
        var deleted = await intake.DeleteAsync(principal.WmsClientId, request.Id, origin, cancellationToken).ConfigureAwait(false);
        if (deleted.IsFailed)
        {
            return PortalOrderErrors.FromIntake(deleted);
        }

        var order = deleted.Value;
        var now = clock.UtcNow;
        foreach (var unsent in await orderNotifications.ListUnsentAsync(order.OrderId, cancellationToken).ConfigureAwait(false))
        {
            _ = unsent.Cancel(now);
        }

        notifications.Add(PortalOrderNotices.ForDeleted(principal, order, clock.Today, now));
        events.Append(PortalOrderEvents.Deleted, principal.WmsClientId, principal.AccountId, order.OrderId,
            PortalOrderEvents.Detail(order.OrderNumber, request.IdempotencyKey));
        return Result.Ok();
    }
}
