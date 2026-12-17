using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>
/// Beim Anlegen festgehaltene Angaben einer Auftragsmail (3.2 <c>snapshot</c>); Löschmeldung und Hinweis lesen sie, weil
/// der Auftrag dann gelöscht sein kann (WR-P56).
/// </summary>
public sealed record PortalNotificationSnapshot(
    string OrderNumber,
    int TaskNumber,
    string Title,
    long? DossierNumber,
    string ContactEmail,
    DateOnly? ExecutionDate,
    Guid? ResponsibleUserId);

/// <summary>
/// Benachrichtigung der Ausgangsliste (Tabelle <c>wms_portal_notifications</c>, E-P5): entsteht in derselben Speicherung wie
/// der Vorgang, der Versanddienst (WP4) sendet im Hintergrund mit Wiederholung (WR-P55; Original: sofort, Fehler
/// verschluckt, A-P16).
/// </summary>
public sealed class PortalNotification : AggregateRoot<PortalNotificationId>, ITenantScoped
{
    private PortalNotification(PortalNotificationId id)
        : base(id)
    {
    }

    private PortalNotification()
    {
    }

    public Guid TenantId { get; private set; }

    public Guid WmsClientId { get; private set; }

    public PortalNotificationKind Kind { get; private set; }

    /// <summary>Nur für die Arten 1 bis 3.</summary>
    public PortalNotificationVariant? Variant { get; private set; }

    /// <summary>«Sofort!» (WR-P49).</summary>
    public bool IsUrgent { get; private set; }

    public Guid? OrderId { get; private set; }

    public Guid? TaskId { get; private set; }

    /// <summary>Empfängerkonto (Arten 4 bis 6) bzw. handelndes Konto (Arten 1 bis 3).</summary>
    public PortalAccountId? AccountId { get; private set; }

    /// <summary>Angaben des Auftrags (Arten 1 bis 3); <c>null</c> für die Arten 4 bis 6.</summary>
    public PortalNotificationSnapshot? Snapshot { get; private set; }

    public PortalNotificationStatus Status { get; private set; }

    /// <summary>Misslungene Versuche seit dem letzten Anstoss.</summary>
    public int Attempts { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }

    /// <summary>Nur ein Fehlercode (z. B. <c>pdf_failed</c>, <c>no_recipient</c>), nie Adressen oder Inhalte.</summary>
    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>Auftragsmail (Bestätigung, Hinweis, Löschmeldung; WR-P50, WR-P51); Versand sofort.</summary>
    public static PortalNotification ForOrder(
        Guid tenantId,
        Guid wmsClientId,
        PortalNotificationKind kind,
        PortalNotificationVariant variant,
        bool isUrgent,
        Guid orderId,
        Guid taskId,
        PortalAccountId actor,
        PortalNotificationSnapshot snapshot,
        DateTimeOffset now)
    {
        if (kind is not (PortalNotificationKind.Confirmation or PortalNotificationKind.DispositionNotice or PortalNotificationKind.DeletionNotice))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Auftragsmails sind Bestätigung, Hinweis oder Löschmeldung.");
        }

        if (!Enum.IsDefined(variant))
        {
            throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unbekannte Variante.");
        }

        if (orderId == Guid.Empty || taskId == Guid.Empty)
        {
            throw new ArgumentException("Auftrag und Etappe müssen angegeben sein.");
        }

        ArgumentNullException.ThrowIfNull(snapshot);
        var notification = New(tenantId, wmsClientId, kind, now);
        notification.Variant = variant;
        notification.IsUrgent = isUrgent;
        notification.OrderId = orderId;
        notification.TaskId = taskId;
        notification.AccountId = actor.IsEmpty ? null : actor;
        notification.Snapshot = snapshot with
        {
            OrderNumber = PortalText.Clean(snapshot.OrderNumber),
            Title = PortalText.Clean(snapshot.Title),
            ContactEmail = PortalText.Clean(snapshot.ContactEmail),
        };
        return notification;
    }

    /// <summary>Mail an ein Konto (Einladung, Passwort zurücksetzen, Passwort geändert; WR-P57).</summary>
    public static PortalNotification ForAccount(Guid tenantId, Guid wmsClientId, PortalNotificationKind kind, PortalAccountId accountId, DateTimeOffset now)
    {
        if (kind is not (PortalNotificationKind.Invitation or PortalNotificationKind.PasswordReset or PortalNotificationKind.PasswordChanged))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Kontomails sind Einladung, Passwort zurücksetzen oder Passwort geändert.");
        }

        if (accountId.IsEmpty)
        {
            throw new ArgumentException("Das Konto muss angegeben sein.", nameof(accountId));
        }

        var notification = New(tenantId, wmsClientId, kind, now);
        notification.AccountId = accountId;
        return notification;
    }

    /// <summary>Gesendet; nur aus «offen».</summary>
    public void MarkSent(DateTimeOffset now)
    {
        if (Status != PortalNotificationStatus.Pending)
        {
            return;
        }

        Status = PortalNotificationStatus.Sent;
        SentAt = now;
        NextAttemptAt = null;
        LastError = null;
    }

    /// <summary>
    /// Ein Versuch ist misslungen: nächster Versuch nach WR-P55, nach dem sechsten Versuch «fehlgeschlagen».
    /// </summary>
    /// <returns><c>true</c>, wenn die Benachrichtigung damit «fehlgeschlagen» ist (Protokoll <c>notification_failed</c>).</returns>
    public bool MarkAttemptFailed(DateTimeOffset now, string errorCode)
    {
        if (Status != PortalNotificationStatus.Pending)
        {
            return false;
        }

        Attempts++;
        var code = PortalText.Shorten(errorCode, PortalLimits.LastErrorMaxLength);
        LastError = code.Length > 0 ? code : "unknown";
        NextAttemptAt = PortalNotificationRules.NextAttempt(Attempts, now);
        if (NextAttemptAt is not null)
        {
            return false;
        }

        Status = PortalNotificationStatus.Failed;
        return true;
    }

    /// <summary>«Erneut senden» einer fehlgeschlagenen Benachrichtigung (3.6): wieder offen, Versuche ab 0.</summary>
    public PortalResult Resend(DateTimeOffset now)
    {
        if (Status != PortalNotificationStatus.Failed)
        {
            return PortalResult.Fail(PortalResultCodes.StatusInvalid, "WR-P55", "Nur eine fehlgeschlagene Mail lässt sich erneut senden.");
        }

        Status = PortalNotificationStatus.Pending;
        Attempts = 0;
        NextAttemptAt = now;
        return PortalResult.Ok();
    }

    /// <summary>Abbrechen (Konto deaktiviert, Lagerkunde gesperrt; 3.6): aus «offen» oder «fehlgeschlagen».</summary>
    public PortalResult Cancel(DateTimeOffset now)
    {
        if (Status == PortalNotificationStatus.Cancelled)
        {
            return PortalResult.Ok();
        }

        if (Status == PortalNotificationStatus.Sent)
        {
            return PortalResult.Fail(PortalResultCodes.StatusInvalid, "WR-P55", "Eine gesendete Mail lässt sich nicht abbrechen.");
        }

        Status = PortalNotificationStatus.Cancelled;
        NextAttemptAt = null;
        _ = now;
        return PortalResult.Ok();
    }

    private static PortalNotification New(Guid tenantId, Guid wmsClientId, PortalNotificationKind kind, DateTimeOffset now)
    {
        if (tenantId == Guid.Empty || wmsClientId == Guid.Empty)
        {
            throw new ArgumentException("Mandant und Lagerkunde müssen angegeben sein.");
        }

        return new PortalNotification(PortalNotificationId.New())
        {
            TenantId = tenantId,
            WmsClientId = wmsClientId,
            Kind = kind,
            Status = PortalNotificationStatus.Pending,
            NextAttemptAt = PortalNotificationRules.NextAttempt(0, now),
            CreatedAt = now,
        };
    }
}
