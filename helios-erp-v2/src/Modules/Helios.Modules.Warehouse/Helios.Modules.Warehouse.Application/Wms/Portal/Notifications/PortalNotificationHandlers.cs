using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;

/// <summary>
/// Ein Versandlauf (5.11): je fällige Benachrichtigung (älteste zuerst, höchstens <c>Take</c>) Mail zusammenstellen und
/// über <see cref="IMailSender"/> senden; Erfolg → «gesendet», Fehler → nächster Versuch nach WR-P55 bzw.
/// «fehlgeschlagen» mit Protokoll <c>notification_failed</c>; «nicht mehr senden» → «abgebrochen». Eine Ausnahme statt
/// eines Ergebnisses zählt als Fehlversuch dieses Eintrags (Code <see cref="PortalMailCodes.Unexpected"/>), die übrigen
/// laufen weiter. Nach jeder Mail wird gespeichert. Ins Protokoll kommen nur Anzahlen und Codes, nie Adressen oder Inhalte.
/// </summary>
public sealed class RunPortalNotificationsHandler(
    IPortalNotificationRepository notifications,
    IPortalMailComposer composer,
    IMailSender mailSender,
    IPortalNotificationCheckpoint checkpoint,
    IPortalEventLog events,
    PortalSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser,
    ILogger<RunPortalNotificationsHandler> logger) : ICommandHandler<RunPortalNotifications, int>
{
    public async Task<Result<int>> Handle(RunPortalNotifications request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(WmsPermissions.PortalAccessEdit) && !currentUser.HasPermission(WmsPermissions.Administrator))
        {
            return Result.Fail<int>(ForbiddenError.MissingPermission(WmsPermissions.PortalAccessEdit));
        }

        var due = await notifications.ListDueAsync(clock.UtcNow, Math.Clamp(request.Take, 1, PortalNotificationLimits.MaxTake), cancellationToken)
            .ConfigureAwait(false);
        var ids = due.Select(notification => notification.Id).ToList();
        checkpoint.Discard();

        var sent = 0;
        var failed = 0;
        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var notification = await notifications.GetAsync(id, cancellationToken).ConfigureAwait(false);
            if (notification is null || notification.Status != PortalNotificationStatus.Pending)
            {
                continue;
            }

            bool outcome;
            try
            {
                outcome = await SendAsync(notification, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // Eine Ausnahme statt eines Ergebnisses (Port, PDF, Link) zählt als Fehlversuch dieses Eintrags; ohne das
                // stünde er beim nächsten Lauf wieder zuerst und hielte alle späteren Mails des Mandanten auf. Ins
                // Protokoll nur der Typ: die Meldung kann Adressen oder Inhalte tragen.
                logger.LogWarning("Portal-Mails: Eine Benachrichtigung liess sich nicht zusammenstellen oder senden ({ErrorType}).", exception.GetType().FullName);
                outcome = await RecordExceptionAsync(id, cancellationToken).ConfigureAwait(false);
            }

            var committed = await checkpoint.CommitAsync(cancellationToken).ConfigureAwait(false);
            if (committed.IsFailed)
            {
                // Gesendet, aber nicht vermerkt: der nächste Lauf sendet die Mail noch einmal (lieber doppelt als nie).
                logger.LogWarning("Portal-Mails: Stand einer Benachrichtigung liess sich nicht speichern ({Code}).", PortalMailCodes.Of(committed, "save_failed"));
                failed++;
                continue;
            }

            if (outcome)
            {
                sent++;
            }
            else
            {
                failed++;
            }
        }

        if (ids.Count > 0)
        {
            logger.LogInformation("Portal-Mails: {Due} fällig, {Sent} gesendet, {Failed} nicht gesendet.", ids.Count, sent, failed);
        }

        return Result.Ok(sent);
    }

    private async Task<bool> SendAsync(PortalNotification notification, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var mail = await composer.ComposeAsync(notification, cancellationToken).ConfigureAwait(false);
        if (mail.IsFailed)
        {
            var code = PortalMailCodes.Of(mail, PortalMailCodes.MailFailed);
            if (code == PortalMailCodes.Obsolete)
            {
                _ = notification.Cancel(now);
                return false;
            }

            Failed(notification, now, code);
            return false;
        }

        var message = new MailMessage(
            settings.MailFrom,
            null,
            PortalMailAddresses.Union(mail.Value.To, mail.Value.Cc),
            mail.Value.Subject,
            mail.Value.HtmlBody,
            mail.Value.Attachment is { } attachment ? [attachment] : []);
        var result = await mailSender.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (result.IsFailed)
        {
            Failed(notification, now, PortalMailCodes.Of(result, PortalMailCodes.MailFailed));
            return false;
        }

        notification.MarkSent(now);
        return true;
    }

    /// <summary>
    /// Nach einer Ausnahme: halbe Änderungen verwerfen, den Eintrag neu lesen und den Fehlversuch nach WR-P55 vermerken
    /// (nach dem sechsten «fehlgeschlagen» mit Protokoll); gespeichert wird danach wie nach jeder Mail.
    /// </summary>
    private async Task<bool> RecordExceptionAsync(PortalNotificationId id, CancellationToken cancellationToken)
    {
        checkpoint.Discard();
        var reloaded = await notifications.GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (reloaded is not null && reloaded.Status == PortalNotificationStatus.Pending)
        {
            Failed(reloaded, clock.UtcNow, PortalMailCodes.Unexpected);
        }

        return false;
    }

    private void Failed(PortalNotification notification, DateTimeOffset now, string code)
    {
        if (notification.MarkAttemptFailed(now, code))
        {
            events.Append(PortalNotificationEvents.Failed, notification.WmsClientId, notification.AccountId, notification.Id.Value, code);
        }
    }
}

/// <summary>Protokollart eines endgültig gescheiterten Versands (WR-P61).</summary>
public static class PortalNotificationEvents
{
    /// <summary>Mail fehlgeschlagen.</summary>
    public const string Failed = PortalEventKinds.NotificationFailed;
}

/// <summary>Ausgangsliste eines Lagerkunden für den Bereich «Portal» der Maske «Lagerkunde» (6.5).</summary>
public sealed class ListPortalNotificationsHandler(IPortalNotificationReader reader, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<ListPortalNotifications, IReadOnlyList<PortalNotificationDto>>
{
    public async Task<Result<IReadOnlyList<PortalNotificationDto>>> Handle(ListPortalNotifications request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.PortalAccessView);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<IReadOnlyList<PortalNotificationDto>>();
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (visible.IsFailed)
        {
            return visible.ToResult<IReadOnlyList<PortalNotificationDto>>();
        }

        var list = await reader.ListAsync(request.ClientId, request.Status, PortalNotificationLimits.MaxListed, cancellationToken).ConfigureAwait(false);
        return Result.Ok(list);
    }
}

/// <summary>«Erneut senden» (WR-P55): eine fehlgeschlagene Mail wieder in die Ausgangsliste.</summary>
public sealed class ResendPortalNotificationHandler(
    IPortalNotificationRepository notifications,
    IWmsClientDirectory clients,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ICommandHandler<ResendPortalNotification>
{
    public async Task<Result> Handle(ResendPortalNotification request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await PortalNotificationAccess.FindAsync(notifications, clients, currentUser, request.Id, cancellationToken).ConfigureAwait(false);
        return found.IsFailed ? found.ToResult() : PortalNotificationAccess.Outcome(found.Value.Resend(clock.UtcNow));
    }
}

/// <summary>«Abbrechen»: eine offene oder fehlgeschlagene Mail wird nicht gesendet.</summary>
public sealed class CancelPortalNotificationHandler(
    IPortalNotificationRepository notifications,
    IWmsClientDirectory clients,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ICommandHandler<CancelPortalNotification>
{
    public async Task<Result> Handle(CancelPortalNotification request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await PortalNotificationAccess.FindAsync(notifications, clients, currentUser, request.Id, cancellationToken).ConfigureAwait(false);
        return found.IsFailed ? found.ToResult() : PortalNotificationAccess.Outcome(found.Value.Cancel(clock.UtcNow));
    }
}

/// <summary>Recht <c>warehouse.wms.portalaccess.edit</c> und Lagerkunde im Bereich des Benutzers; sonst 403 bzw. 404.</summary>
public static class PortalNotificationAccess
{
    public static async Task<Result<PortalNotification>> FindAsync(
        IPortalNotificationRepository notifications,
        IWmsClientDirectory clients,
        ICurrentUser currentUser,
        Guid id,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.PortalAccessEdit);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<PortalNotification>();
        }

        var notification = await notifications.GetAsync(new PortalNotificationId(id), cancellationToken).ConfigureAwait(false);
        if (notification is null)
        {
            return Result.Fail<PortalNotification>(new NotFoundError("Benachrichtigung", id));
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, notification.WmsClientId, cancellationToken).ConfigureAwait(false);
        return visible.IsFailed ? Result.Fail<PortalNotification>(new NotFoundError("Benachrichtigung", id)) : Result.Ok(notification);
    }

    /// <summary>Ergebnis der Domäne als Ergebnis der Anwendung (Ablehnung als 409, <see cref="PortalErrors.From"/>).</summary>
    public static Result Outcome(PortalResult result) => result.IsSuccess ? Result.Ok() : Result.Fail(PortalErrors.From(result));
}
