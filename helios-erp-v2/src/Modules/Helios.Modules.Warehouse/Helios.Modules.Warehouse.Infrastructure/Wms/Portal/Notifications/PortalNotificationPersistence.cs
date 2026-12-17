using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Notifications;

/// <summary>
/// Ausgangsliste eines Lagerkunden für die interne Ansicht: neueste zuerst, begrenzt. Index
/// (<c>wms_client_id</c>, <c>created_at</c>) auf <c>wms_portal_notifications</c> (im Bericht für die Migration genannt).
/// </summary>
internal sealed class PortalNotificationReader(WarehouseDbContext context) : IPortalNotificationReader
{
    public async Task<IReadOnlyList<PortalNotificationDto>> ListAsync(
        Guid wmsClientId,
        PortalNotificationStatus? status,
        int take,
        CancellationToken cancellationToken)
    {
        var rows = await Query(context.Set<PortalNotification>(), wmsClientId, status, take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(ToDto).ToList();
    }

    /// <summary>Die Abfrage (ohne Verfolgung): Lagerkunde, wahlweise Status, neueste zuerst, 1 bis 200 Einträge.</summary>
    internal static IQueryable<PortalNotification> Query(IQueryable<PortalNotification> set, Guid wmsClientId, PortalNotificationStatus? status, int take)
    {
        var query = set.AsNoTracking().Where(notification => notification.WmsClientId == wmsClientId);
        if (status is { } wanted)
        {
            query = query.Where(notification => notification.Status == wanted);
        }

        return query
            .OrderByDescending(notification => notification.CreatedAt)
            .Take(Math.Clamp(take, 1, PortalNotificationLimits.MaxListed));
    }

    /// <summary>Ohne Adressen und Inhalte: nur Art, Auftrags-Nr., Stand und Fehlercode.</summary>
    public static PortalNotificationDto ToDto(PortalNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return new PortalNotificationDto(
            notification.Id.Value,
            notification.Kind,
            notification.Variant,
            notification.Snapshot?.OrderNumber,
            notification.Status,
            notification.Attempts,
            notification.LastError,
            notification.CreatedAt,
            notification.SentAt);
    }
}

/// <summary>
/// Zwischenstand des Versandlaufs: speichert nur <see cref="WarehouseDbContext"/> und vergisst danach die verfolgten
/// Objekte (Muster <c>RentJobCheckpoint</c>). Ein Fehler beim Speichern wird zum Ergebnis.
/// </summary>
internal sealed class PortalNotificationCheckpoint(WarehouseDbContext context) : IPortalNotificationCheckpoint
{
    /// <summary>Code, wenn der Stand nicht gespeichert werden kann.</summary>
    public const string SaveFailedCode = "warehouse.wms.portal.notification_save_failed";

    public async Task<Result> CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            context.ChangeTracker.Clear();
            return Result.Ok();
        }
        catch (ConcurrencyConflictException)
        {
            context.ChangeTracker.Clear();
            return Result.Fail(new ConflictError(SaveFailedCode, "Die Benachrichtigung wurde gleichzeitig geändert."));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Die Meldung nennt keine Einzelheiten der Datenbank.
            context.ChangeTracker.Clear();
            return Result.Fail(new BusinessRuleError(SaveFailedCode, "Der Stand der Benachrichtigung liess sich nicht speichern."));
        }
    }

    public void Discard() => context.ChangeTracker.Clear();
}

/// <summary>
/// Wiederholte Auftragsanfrage (WR-P42) über das Portalprotokoll: ein Eintrag derselben Art desselben Kontos der letzten
/// sieben Tage, dessen <c>detail</c> mit dem Vorgangsschlüssel endet. Über den Index (<c>account_id</c>, <c>at</c>) von
/// <c>wms_portal_events</c> (Entwurf 3.7).
/// </summary>
internal sealed class PortalOrderReplays(WarehouseDbContext context, IDateTimeProvider clock) : IPortalOrderReplays
{
    public async Task<Guid?> FindAsync(PortalAccountId accountId, string eventKind, Guid operationId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventKind);
        if (operationId == Guid.Empty)
        {
            return null;
        }

        var since = clock.UtcNow - PortalOrderEvents.ReplayWindow;
        var marker = PortalOrderEvents.OperationMarker(operationId);
        var subjects = await Query(context.Set<PortalEvent>(), accountId.Value, eventKind, marker, since)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return subjects.Count > 0 ? subjects[0] : null;
    }

    /// <summary>
    /// Die Abfrage: nur das Konto, ab <paramref name="since"/>, nur die Art, <c>detail</c> endet mit dem Schlüssel; der
    /// jüngste Eintrag.
    /// </summary>
    internal static IQueryable<Guid?> Query(IQueryable<PortalEvent> events, Guid accountId, string eventKind, string marker, DateTimeOffset since) =>
        events
            .AsNoTracking()
            .Where(entry => entry.AccountId == accountId && entry.At >= since && entry.Kind == eventKind && entry.Detail != null && entry.Detail.EndsWith(marker))
            .OrderByDescending(entry => entry.At)
            .Select(entry => entry.SubjectId)
            .Take(1);
}

/// <summary>
/// Noch nicht gesendete Bestätigungen und Hinweise eines Auftrags (für das Löschen), verfolgt, damit «abgebrochen» in
/// derselben Speicherung wie das Löschen gespeichert wird. Über den Index (<c>order_id</c>) von
/// <c>wms_portal_notifications</c> (Entwurf 3.7), begrenzt.
/// </summary>
internal sealed class PortalOrderNotifications(WarehouseDbContext context) : IPortalOrderNotifications
{
    public async Task<IReadOnlyList<PortalNotification>> ListUnsentAsync(Guid orderId, CancellationToken cancellationToken)
    {
        if (orderId == Guid.Empty)
        {
            return [];
        }

        return await Query(context.Set<PortalNotification>(), orderId).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Die Abfrage: der Auftrag, Status «offen» oder «fehlgeschlagen», Art Bestätigung oder Hinweis.</summary>
    internal static IQueryable<PortalNotification> Query(IQueryable<PortalNotification> set, Guid orderId) =>
        set
            .Where(notification => notification.OrderId == orderId
                && (notification.Status == PortalNotificationStatus.Pending || notification.Status == PortalNotificationStatus.Failed)
                && (notification.Kind == PortalNotificationKind.Confirmation || notification.Kind == PortalNotificationKind.DispositionNotice))
            .OrderBy(notification => notification.CreatedAt)
            .Take(PortalNotificationLimits.MaxTake);
}
