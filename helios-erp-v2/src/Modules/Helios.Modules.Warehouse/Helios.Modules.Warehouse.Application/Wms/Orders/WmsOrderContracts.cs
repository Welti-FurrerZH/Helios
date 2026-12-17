using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Orders;

// Modulinterne Verträge der Lageraufträge für die Teile 2 bis 5 und die Handbuchung (Entwurf «WMS-Kern» 6.6, Abgleich
// 26.11.2026, verbindlich; Paket WA). Sie lesen ohne Verfolgung oder ändern verfolgte Entitäten und speichern nicht:
// Der Befehl des Aufrufers speichert einmal. Wo ein Vertrag den Auftrag oder das Dossier ruft, steht «Port»: Das andere
// Modul speichert dort selbst.

// ---------------------------------------------------------------------------
// Gerät (Teil 3) und Handbuchung (WH)
// ---------------------------------------------------------------------------

/// <summary>Eine Etappe der Geräteliste (WR-52; Teil 3 6.1).</summary>
/// <param name="TaskId">Die Helios-Etappe.</param>
/// <param name="OrderId">Der Helios-Auftrag.</param>
/// <param name="OrderNumber">Nummer des Auftrags.</param>
/// <param name="TaskNumber">Nummer der Etappe.</param>
/// <param name="ClientName">Lagerkunde.</param>
/// <param name="Date">«Datum von» der Etappe.</param>
/// <param name="Remarks">Bemerkung: Titel, Name der Etappe, Volumen, Anweisungen (WR-52).</param>
/// <param name="InProgress">Eine Zeile der Richtung ist in Bearbeitung (Stand 21).</param>
/// <param name="LockedByUserId">Sperrender Benutzer; leer = frei.</param>
public sealed record WmsDeviceOrderRow(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    string ClientName,
    DateOnly Date,
    string Remarks,
    bool InProgress,
    Guid? LockedByUserId);

/// <summary>Die Zeilen einer Etappe und Richtung für das Gerät.</summary>
public sealed record WmsTaskLines(Guid TaskId, Guid OrderId, Guid ClientId, string Title, IReadOnlyList<WmsTaskLineView> Lines);

/// <summary>Fachhinweis einer Zeile: Platzcode und Menge dort.</summary>
public sealed record WmsLocationHint(string LocationCode, decimal Quantity);

/// <summary>Sperre einer Etappe für eine Richtung (WR-51).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Direction">Die Richtung.</param>
/// <param name="UserId">Der Sperrende.</param>
/// <param name="UserName">Sein Name für «in Bearbeitung von ‹Name›».</param>
/// <param name="Since">Seit wann.</param>
public sealed record WmsTaskLock(Guid TaskId, WmsDirection Direction, Guid UserId, string UserName, DateTimeOffset Since);

/// <summary>
/// Lageraufträge am Gerät (Teil 3) und in der Handbuchung (WH): Liste, Zeilen, Sperre, Abschluss und Nachmeldung.
/// <see cref="AcceptAsync"/>, <see cref="ReleaseAsync"/> und <see cref="CompleteAsync"/> ändern nur verfolgte Entitäten
/// und speichern nicht; liefert <see cref="CompleteAsync"/> <c>Applied = false</c>, verwirft der Aufrufer seine
/// ungespeicherten Änderungen.
/// </summary>
public interface IWmsDeviceOrders
{
    /// <summary>
    /// WR-52: Etappen mit Zeilen der Richtung im Stand &lt; 25 der Lagerkunden mit der Auftragsgruppe des Benutzers,
    /// nicht gelöscht, «in Disposition zeigen», frei und im Datumsfenster; dazu alle vom Benutzer gesperrten.
    /// </summary>
    Task<IReadOnlyList<WmsDeviceOrderRow>> ListAsync(WmsDirection direction, Guid userId, DateOnly today, CancellationToken cancellationToken);

    /// <summary>Die Zeilen der Etappe in der Richtung mit Fachhinweisen; <c>null</c> ohne Lagerauftrag.</summary>
    Task<WmsTaskLines?> GetLinesAsync(Guid taskId, WmsDirection direction, string language, CancellationToken cancellationToken);

    /// <summary>Die Sperre der Etappe in dieser Richtung; <c>null</c> = frei.</summary>
    Task<WmsTaskLock?> GetLockAsync(Guid taskId, WmsDirection direction, CancellationToken cancellationToken);

    /// <summary>Annehmen (WR-51): Sperre und Zeilen der Richtung auf 21 (verfolgt, nicht gespeichert).</summary>
    Task<Result<WmsTaskLock>> AcceptAsync(Guid taskId, WmsDirection direction, Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Abbrechen (WR-51): nur der Sperrende, ein Administrator immer; Zeilen der Richtung auf 15, Sperre frei, Haken
    /// <c>IWmsTaskReleaseHook</c> (Teil 3). Ohne Sperre in dieser Richtung Erfolg ohne Wirkung.
    /// </summary>
    Task<Result> ReleaseAsync(Guid taskId, WmsDirection direction, Guid userId, bool isAdministrator, CancellationToken cancellationToken);

    /// <summary>
    /// Abschluss der Richtung auf Auftrag (WR-53, WR-54) über den Buchungsdienst: Sperre beim Benutzer (F-WK-14),
    /// Verteilung auf die Zeilen, Fremdartikel nur mit <paramref name="allowAdditionalItems"/> (F-WK-16).
    /// </summary>
    Task<Result<WmsBookingResult>> CompleteAsync(
        Guid taskId,
        WmsDirection direction,
        WmsBookingInput input,
        bool allowOverbooking,
        bool allowAdditionalItems,
        Guid userId,
        CancellationToken cancellationToken);

    /// <summary>
    /// WR-61 («Port»): hebt die Helios-Etappe auf 21; scheitert der Aufruf, bleibt <c>TaskStatusSync = 1</c> und der
    /// Abgleich holt nach. Als letzter Schritt des Befehls aufrufen.
    /// </summary>
    Task<Result> NotifyTaskStatusAsync(Guid taskId, CancellationToken cancellationToken);
}

// ---------------------------------------------------------------------------
// Verzeichnis der Lageraufträge (Teile 2, 5, WH)
// ---------------------------------------------------------------------------

/// <summary>
/// Etappe eines Lagerauftrags: Angaben des Auftrags (Port, <c>WmsTaskInfo</c>) mit Lagerkunde und Sperre.
/// </summary>
public sealed record WmsTaskView(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    string TaskName,
    DateOnly DateFrom,
    bool ShowInScheduling,
    int Status,
    string OrderTitle,
    string Volume,
    string Instructions,
    Guid? CustomerId,
    Guid? DossierId,
    long? DossierNumber,
    string FirstDeliveryAddressName,
    bool IsDeleted,
    Guid ClientId,
    string ClientName,
    Guid? ClientBranchId,
    Guid? LockedByUserId,
    string? LockedByName,
    WmsDirection? LockedDirection);

/// <summary>Kundenartikel-Zeile einer Etappe mit Artikel und Fachhinweisen.</summary>
/// <param name="Duration">
/// Dauer (<c>decHRPeriod</c>, vom Portal gesetzt); <c>null</c> ohne. Die Maske schickt sie beim Ändern der Zeile unverändert
/// zurück, sonst löscht <c>WmsOrderLine.Apply</c> sie (Nachzug W6).
/// </param>
/// <param name="Available">
/// «Verfügbar» (WR-M42): Bestand des Kundenartikels minus Reservierung der anderen Zeilen (WR-62); nur
/// <c>GetWmsTask</c> füllt ihn, sonst <c>null</c>.
/// </param>
public sealed record WmsTaskLineView(
    Guid LineId,
    Guid TaskId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    bool HasSerialNumbers,
    bool HasAssetNumber,
    int LineTypeNumber,
    decimal Quantity,
    decimal DeliveredQuantity,
    decimal UnitPrice,
    string Room,
    WmsProcessingState State,
    bool IsAdditional,
    IReadOnlyList<WmsLocationHint> Hints,
    decimal? Duration = null,
    decimal? Available = null);

/// <summary>WMS-Teil eines Auftrags (<c>wms_orders</c>, 3.9).</summary>
public sealed record WmsOrderPartView(
    Guid WmsOrderId,
    Guid OrderId,
    Guid ClientId,
    string ClientName,
    Guid? ClientBranchId,
    WmsOrderSource Source,
    Guid? RequestId,
    Guid? PortalAccountId,
    int? LegacyOrderUserId,
    IReadOnlyList<Guid> TaskIds);

/// <summary>Auftragsart der Kundenartikel-Zeilen (Liste 1087, <c>wms_line_types</c>).</summary>
public sealed record WmsLineTypeView(int Number, string Letter, string Name, bool CausesIssue, bool CausesReceipt);

/// <summary>Lesen der Lageraufträge ohne Verfolgung.</summary>
public interface IWmsTaskDirectory
{
    /// <summary>Etappe zur Auftrags- und Etappennummer; <c>null</c> ohne Lagerauftrag.</summary>
    Task<WmsTaskView?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken);

    /// <summary>Eine Etappe mit Lagerauftrag; <c>null</c> ohne.</summary>
    Task<WmsTaskView?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Etappen mit Lagerauftrag, auch gelöschte (mit <c>IsDeleted</c>); andere fehlen.</summary>
    Task<IReadOnlyList<WmsTaskView>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);

    /// <summary>
    /// Nicht gelöschte Etappen der Lageraufträge des Lagerkunden mit «Datum von» im Zeitraum, nach «Datum von»; höchstens
    /// <see cref="WmsOrderLimits.MaxTasksPerPeriod"/>, bei mehr Treffern die aus den neuesten Lageraufträgen (die Aufrufer
    /// melden dann «Bitte Filter einschränken»).
    /// </summary>
    Task<IReadOnlyList<WmsTaskView>> ListTasksAsync(Guid clientId, DateOnly from, DateOnly to, bool shownInSchedulingOnly, CancellationToken cancellationToken);

    /// <summary>WMS-Teil eines Auftrags; <c>null</c> ohne.</summary>
    Task<WmsOrderPartView?> GetOrderPartAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Kundenartikel-Zeilen der Etappe (nur nicht gelöschte, F-WK-13), wahlweise einer Richtung, nach Reihenfolge.</summary>
    Task<IReadOnlyList<WmsTaskLineView>> ListLinesAsync(Guid taskId, WmsDirection? direction, CancellationToken cancellationToken);

    /// <summary>Auftragsarten der Kundenartikel-Zeilen mit Namen in der Sprache.</summary>
    Task<IReadOnlyList<WmsLineTypeView>> ListLineTypesAsync(string language, CancellationToken cancellationToken);
}

/// <summary>Zeilen aus dem Tracking (Teil 5 WR-T63).</summary>
public interface IWmsOrderLines
{
    /// <summary>
    /// Setzt die gelieferte Menge der ersten Zeile des Kundenartikels in der Richtung; ohne Zeile entsteht eine mit Menge 0
    /// und <c>IsAdditional</c> (verfolgt, nicht gespeichert).
    /// </summary>
    Task<Result<Guid>> UpsertTrackedLineAsync(Guid taskId, WmsDirection direction, Guid itemId, decimal deliveredQuantity, CancellationToken cancellationToken);
}

// ---------------------------------------------------------------------------
// Lieferschein und Dokumente (Teil 2 OD, Teil 4)
// ---------------------------------------------------------------------------

/// <summary>
/// Zeile des Lieferscheins WMS (WR-60; Felder von Teil 2 8.3, dazu gelieferte Menge, Kundenartikel-Kennzeichen und
/// Seriennummern der Zeile). Der Druck (Teil 2, OD) übernimmt diesen Datensatz.
/// </summary>
public sealed record WmsDeliveryNoteLine(
    string ItemNumber,
    string ItemName,
    decimal Quantity,
    int OrderType,
    string OrderTypeText,
    string Room,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    decimal DeliveredQuantity = 0m,
    bool IsClientItem = false,
    IReadOnlyList<string>? SerialNumbers = null);

/// <summary>Daten des Lieferscheins WMS (WR-60): Kopf über den Port, Texte des Lagerkunden, Zeilen.</summary>
public sealed record WmsDeliveryNoteData(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    string OrderTitle,
    string TaskName,
    DateOnly DateFrom,
    long? DossierNumber,
    string CustomerReference,
    Guid? CustomerId,
    Guid? CustomerAddressId,
    string FirstDeliveryAddressName,
    string Language,
    Guid ClientId,
    string ClientName,
    WmsClientPaperFacts? Client,
    IReadOnlyList<WmsDeliveryNoteLine> Lines);

/// <summary>Daten des Lieferscheins WMS.</summary>
public interface IWmsDeliveryNoteData
{
    /// <summary>Daten der Etappe; ohne Lagerauftrag oder bei gelöschter Etappe nicht gefunden.</summary>
    Task<Result<WmsDeliveryNoteData>> GetAsync(Guid taskId, string language, CancellationToken cancellationToken);
}

/// <summary>Ein abgelegtes Dokument einer Etappe.</summary>
public sealed record WmsTaskDocumentInfo(Guid Id, Guid OrderId, Guid TaskId, WmsTaskDocumentKind Kind, string FileName, string ContentType, long Size, DateTimeOffset CreatedAt);

/// <summary>Inhalt eines abgelegten Dokuments.</summary>
public sealed record WmsTaskDocumentContent(string FileName, string ContentType, byte[] Content);

/// <summary>
/// Dokumente der Etappen: Port <c>IWmsDocumentArchive</c> (6.1), ohne Anbieter Ersatz-Ablage <c>wms_task_documents</c>.
/// </summary>
public interface IWmsTaskDocumentStore
{
    /// <summary>Legt ein Dokument ab und liefert seine Id (verfolgt, nicht gespeichert).</summary>
    Task<Result<Guid>> StoreAsync(Guid orderId, Guid taskId, WmsTaskDocumentKind kind, string fileName, string contentType, byte[] content, CancellationToken cancellationToken);

    /// <summary>Öffnet ein Dokument der Ersatz-Ablage; <c>null</c>, wenn es fehlt.</summary>
    Task<WmsTaskDocumentContent?> OpenAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>Die Dokumente eines Auftrags in der Ersatz-Ablage.</summary>
    Task<IReadOnlyList<WmsTaskDocumentInfo>> ListAsync(Guid orderId, CancellationToken cancellationToken);
}
