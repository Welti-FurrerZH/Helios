using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Orders;

/// <summary>
/// Vorgänge eines Portalauftrags, die im Protokoll stehen (WR-P61), und die Wiedererkennung einer wiederholten Anfrage
/// (WR-P42): Das Protokoll trägt neben der Auftrags-Nr. den Vorgangsschlüssel aus <c>Idempotency-Key</c>.
/// </summary>
public static class PortalOrderEvents
{
    /// <summary>Auftrag erfasst.</summary>
    public const string Created = "order_created";

    /// <summary>Auftrag geändert.</summary>
    public const string Changed = "order_changed";

    /// <summary>Auftrag gelöscht.</summary>
    public const string Deleted = "order_deleted";

    /// <summary>Vorsatz des Vorgangsschlüssels im Feld <c>detail</c>.</summary>
    public const string OperationPrefix = "op:";

    /// <summary>Wie weit zurück eine wiederholte Anfrage erkannt wird.</summary>
    public static readonly TimeSpan ReplayWindow = TimeSpan.FromDays(7);

    /// <summary>Angabe im Protokoll: nur Nummern und der Schlüssel, keine Inhalte.</summary>
    public static string Detail(string orderNumber, Guid operationId) =>
        $"{orderNumber} {OperationMarker(operationId)}".Trim();

    /// <summary>Der Schlüssel, wie er im Protokoll am Ende von <c>detail</c> steht.</summary>
    public static string OperationMarker(Guid operationId) => OperationPrefix + operationId.ToString("N");
}

/// <summary>
/// Findet eine schon ausgeführte Auftragsanfrage desselben Kontos mit demselben Vorgangsschlüssel (WR-P42), damit eine
/// wiederholte Anfrage weder einen zweiten Vorgang noch zweite Mails erzeugt. Umsetzung über das Portalprotokoll
/// (<c>wms_portal_events</c>, Index <c>account_id, at</c>) in <c>W/Infrastructure/Wms/Portal/Notifications/</c>.
/// </summary>
public interface IPortalOrderReplays
{
    /// <summary>Der Auftrag des früheren Vorgangs (höchstens <see cref="PortalOrderEvents.ReplayWindow"/> zurück) oder <c>null</c>.</summary>
    Task<Guid?> FindAsync(PortalAccountId accountId, string eventKind, Guid operationId, CancellationToken cancellationToken);
}

/// <summary>
/// Noch nicht gesendete Mails eines Auftrags (Umsetzung in <c>W/Infrastructure/Wms/Portal/Notifications/</c>, Index
/// <c>order_id</c> von <c>wms_portal_notifications</c>, begrenzt). Beim Löschen werden Bestätigung und Hinweis eines
/// Auftrags abgebrochen: die Bestätigung braucht das PDF des Auftrags und scheiterte sonst sechsmal.
/// </summary>
public interface IPortalOrderNotifications
{
    /// <summary>Offene und fehlgeschlagene Bestätigungen und Hinweise des Auftrags, verfolgt (Änderungen werden mitgespeichert).</summary>
    Task<IReadOnlyList<PortalNotification>> ListUnsentAsync(Guid orderId, CancellationToken cancellationToken);
}

/// <summary>Status, den Teil 1 beim Ändern erhält (WR-P40).</summary>
public static class PortalOrderStatusInput
{
    /// <summary>
    /// 99 heisst im Portal «Status nicht ändern»: Teil 1 erhält den heutigen Status der Etappe statt 99 (der Vertrag
    /// <see cref="IWmsPortalOrderIntake.UpdateAsync"/> kennt diese Bedeutung nicht); jeder andere, schon geprüfte Wert
    /// bleibt.
    /// </summary>
    public static int ForUpdate(int requested, int currentTaskStatus) =>
        requested == PortalOrderStatus.Done ? currentTaskStatus : requested;
}

/// <summary>Fehler der Portalaufträge (über <see cref="PortalErrors"/>, Codes <c>warehouse.wms.portal.&lt;…&gt;</c>).</summary>
public static class PortalOrderErrors
{
    /// <summary>Fremde oder unbekannte Id: 404 ohne Hinweis, ob es den Auftrag gibt (WR-P23).</summary>
    public static NotFoundError OrderNotFound(Guid id) => PortalErrors.NotFound("Auftrag", id);

    /// <summary>Fremdes oder unbekanntes Dokument.</summary>
    public static NotFoundError DocumentNotFound(Guid id) => PortalErrors.NotFound("Dokument", id);

    /// <summary>Dokument grösser als erlaubt (WR-P45).</summary>
    public static BusinessRuleError UploadTooLarge(string fileName, int maxMegabytes) =>
        PortalErrors.UploadTooLarge($"Das Dokument «{PortalText.Clean(fileName)}» ist grösser als {maxMegabytes} MB.");

    /// <summary>Dokument weder PDF noch JPEG noch PNG (an den ersten Bytes erkannt, WR-P45).</summary>
    public static BusinessRuleError UploadType(string fileName) =>
        PortalErrors.UploadType($"Das Dokument «{PortalText.Clean(fileName)}» ist weder PDF noch JPEG noch PNG.");

    /// <summary>Ablehnung einer Regel der Portal-Domäne (z. B. Status nach WR-P40) als Fehler mit Wert.</summary>
    public static Result<T> From<T>(PortalResult rejected) => Result.Fail<T>(PortalErrors.From(rejected));

    /// <summary>Ablehnung einer Regel der Portal-Domäne als Fehler.</summary>
    public static Result From(PortalResult rejected) => Result.Fail(PortalErrors.From(rejected));

    /// <summary>
    /// WR-P41: Lehnt Teil 1 Ändern oder Löschen ab (<c>warehouse.wms.order.not_changeable</c>, <c>…not_deletable</c>),
    /// antwortet das Portal 409 mit dem Grund; alle übrigen Fehler bleiben, wie Teil 1 sie meldet.
    /// </summary>
    public static Result FromIntake(IResultBase failed)
    {
        ArgumentNullException.ThrowIfNull(failed);
        var errors = failed.Errors.Select(ToPortal).ToList();
        return Result.Fail(errors);
    }

    /// <summary>Wie <see cref="FromIntake(IResultBase)"/> mit Wert.</summary>
    public static Result<T> FromIntake<T>(IResultBase failed) => FromIntake(failed).ToResult<T>();

    private static IError ToPortal(IError error)
    {
        if (error is BusinessRuleError
            && error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule)
            && rule is string name
            && (name == WmsRuleNames.OrderNotChangeable || name == WmsRuleNames.OrderNotDeletable))
        {
            var conflict = new ConflictError(name, error.Message);
            conflict.WithMetadata(BusinessRuleError.RuleMetadataKey, name);
            return conflict;
        }

        return error;
    }
}

/// <summary>Dokumente zum Auftrag (WR-P45): Art an den ersten Bytes, nicht an der Angabe des Browsers.</summary>
public static class PortalOrderDocuments
{
    /// <summary>MIME-Typ PDF.</summary>
    public const string Pdf = "application/pdf";

    /// <summary>MIME-Typ JPEG.</summary>
    public const string Jpeg = "image/jpeg";

    /// <summary>MIME-Typ PNG.</summary>
    public const string Png = "image/png";

    private static readonly byte[] PdfMagic = [0x25, 0x50, 0x44, 0x46, 0x2D];
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>PDF, JPEG oder PNG; sonst <c>null</c>.</summary>
    public static string? Detect(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(PdfMagic))
        {
            return Pdf;
        }

        if (content.StartsWith(PngMagic))
        {
            return Png;
        }

        return content.StartsWith(JpegMagic) ? Jpeg : null;
    }

    /// <summary>
    /// Prüft Grösse und Art jedes Dokuments und setzt den erkannten MIME-Typ ein; die Anzahl prüft der Validator.
    /// </summary>
    public static Result<IReadOnlyList<WmsPortalOrderDocument>> Check(IReadOnlyList<WmsPortalOrderDocument>? documents, int maxMegabytes)
    {
        if (documents is null || documents.Count == 0)
        {
            return Result.Ok<IReadOnlyList<WmsPortalOrderDocument>>([]);
        }

        var limit = Math.Max(1, maxMegabytes) * 1024L * 1024L;
        var checkedDocuments = new List<WmsPortalOrderDocument>(documents.Count);
        foreach (var document in documents)
        {
            var content = document.Content ?? [];
            if (content.LongLength > limit)
            {
                return Result.Fail<IReadOnlyList<WmsPortalOrderDocument>>(PortalOrderErrors.UploadTooLarge(document.FileName, Math.Max(1, maxMegabytes)));
            }

            if (Detect(content) is not { } contentType)
            {
                return Result.Fail<IReadOnlyList<WmsPortalOrderDocument>>(PortalOrderErrors.UploadType(document.FileName));
            }

            checkedDocuments.Add(document with { ContentType = contentType, Title = document.Title ?? string.Empty });
        }

        return Result.Ok<IReadOnlyList<WmsPortalOrderDocument>>(checkedDocuments);
    }
}

/// <summary>Ausgangsliste eines Portalauftrags (WR-P50 bis WR-P52, WR-P56): in derselben Speicherung wie der Befehl.</summary>
public static class PortalOrderNotices
{
    /// <summary>
    /// Variante nach WR-P52 über die Regel des Portal-Kerns (<see cref="PortalNotificationVariants.For"/>): Status 14 ist
    /// beim Erfassen «Reservation» (berichtigt WF-P05), beim Ändern «Reservation geändert» (Bestätigung «Anpassung
    /// Reservation …», BL:1103-1119); sonst «neu» bzw. «Änderung».
    /// </summary>
    public static PortalNotificationVariant VariantFor(int taskStatus, bool isNew) => PortalNotificationVariants.For(taskStatus, isNew);

    /// <summary>
    /// Variante der Löschmeldung: eine Reservation bleibt «Reservation» (berichtigt WF-P04), jeder andere Auftrag
    /// «Änderung»; Löschen ist kein Ändern einer Reservation.
    /// </summary>
    public static PortalNotificationVariant DeletionVariantFor(int taskStatus) =>
        taskStatus == PortalOrderStatus.Reservation ? PortalNotificationVariant.Reservation : PortalNotificationVariant.Change;

    /// <summary>«Sofort!», wenn das Ausführungsdatum heute ist (Schweizer Zeit, WR-P49).</summary>
    public static bool IsUrgent(DateOnly? executionDate, DateOnly today) => executionDate is { } date && date == today;

    /// <summary>Momentaufnahme für Mails, die nach dem Löschen gesendet werden (WR-P56).</summary>
    public static PortalNotificationSnapshot Snapshot(WmsOrderRef order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new PortalNotificationSnapshot(
            order.OrderNumber,
            order.TaskNumber,
            order.Title,
            order.DossierNumber,
            order.ContactEmail,
            order.ExecutionDate,
            order.ResponsibleUserId);
    }

    /// <summary>Nach Erfassen bzw. Ändern: Bestätigung an den Lagerkunden und Hinweis an die Disposition (WR-P50).</summary>
    public static IReadOnlyList<PortalNotification> ForSaved(PortalPrincipal principal, WmsOrderRef order, bool isNew, DateOnly today, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(order);
        var variant = VariantFor(order.TaskStatus, isNew);
        var urgent = IsUrgent(order.ExecutionDate, today);
        var snapshot = Snapshot(order);
        return
        [
            PortalNotification.ForOrder(principal.TenantId, principal.WmsClientId, PortalNotificationKind.Confirmation, variant, urgent,
                order.OrderId, order.TaskId, principal.AccountId, snapshot, now),
            PortalNotification.ForOrder(principal.TenantId, principal.WmsClientId, PortalNotificationKind.DispositionNotice, variant, urgent,
                order.OrderId, order.TaskId, principal.AccountId, snapshot, now),
        ];
    }

    /// <summary>
    /// Nach dem Löschen: eine Löschmeldung (WR-P51). Sie geht an die Empfänger der Bestätigung und immer auch an die
    /// Disposition (A-P07); eine Reservation bleibt «Reservation» (berichtigt WF-P04).
    /// </summary>
    public static PortalNotification ForDeleted(PortalPrincipal principal, WmsOrderRef order, DateOnly today, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(order);
        return PortalNotification.ForOrder(principal.TenantId, principal.WmsClientId, PortalNotificationKind.DeletionNotice,
            DeletionVariantFor(order.TaskStatus), IsUrgent(order.ExecutionDate, today), order.OrderId, order.TaskId,
            principal.AccountId, Snapshot(order), now);
    }
}

/// <summary>Hilfen für die Antworten der Portalaufträge.</summary>
public static class PortalOrderViews
{
    /// <summary>
    /// B-6: übernommene Aufträge tragen statt des Portalkontos die alte Benutzer-Id (<c>LegacyOrderUserId</c>); sie wird
    /// über <see cref="IPortalAccountLookup"/> auf das Konto abgebildet. Ohne Treffer bleibt die Id leer.
    /// </summary>
    public static async Task<IReadOnlyList<WmsPortalOrderView>> ResolveCreatorsAsync(
        IReadOnlyList<WmsPortalOrderView> views,
        IPortalAccountLookup accounts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(views);
        ArgumentNullException.ThrowIfNull(accounts);
        var legacyIds = views
            .Where(view => view.CreatedByPortalAccountId == Guid.Empty && view.LegacyOrderUserId is not null)
            .Select(view => view.LegacyOrderUserId!.Value)
            .Distinct()
            .ToList();
        if (legacyIds.Count == 0)
        {
            return views;
        }

        var map = await accounts.MapLegacyUsersAsync(legacyIds, cancellationToken).ConfigureAwait(false);
        return views
            .Select(view => view.CreatedByPortalAccountId == Guid.Empty
                && view.LegacyOrderUserId is { } legacy
                && map.TryGetValue(legacy, out var accountId)
                    ? view with { CreatedByPortalAccountId = accountId }
                    : view)
            .ToList();
    }

    /// <summary>Portalstatus nach WR-P39 (Helios zeigt 99 immer, A-P24).</summary>
    public static PortalOrderDto ToDto(WmsPortalOrderView view, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new PortalOrderDto(view, PortalOrderStatus.From(view.TaskStatus, view.IsShownInScheduling, view.DossierClosingDate, today));
    }

    /// <summary>Antwort auf Erfassen und Ändern: eben gespeichert, also nicht in der Disposition und nicht erledigt.</summary>
    public static PortalOrderSaved Saved(WmsOrderRef order, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new PortalOrderSaved(order.OrderId, order.Version, order.OrderNumber, order.DossierNumber,
            PortalOrderStatus.From(order.TaskStatus, isShownInScheduling: false, dossierClosingDate: null, today));
    }

    /// <summary>Antwort auf eine wiederholte Anfrage: der heutige Stand des Auftrags.</summary>
    public static PortalOrderSaved Saved(WmsPortalOrderView view, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new PortalOrderSaved(view.OrderId, view.Version, view.OrderNumber, view.DossierNumber, ToDto(view, today).PortalStatus);
    }
}
