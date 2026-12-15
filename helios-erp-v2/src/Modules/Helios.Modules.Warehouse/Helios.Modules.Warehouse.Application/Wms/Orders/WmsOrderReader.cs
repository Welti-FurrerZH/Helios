using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Orders;

/// <summary>Grenzen der Lageraufträge (Entwurf «WMS-Kern» 3.9, 4.10; grosse Tabellen nur begrenzt und über Indizes).</summary>
public static class WmsOrderLimits
{
    /// <summary>Höchstens so viele Ids je Aufruf eines Ports (Vertrag K-6).</summary>
    public const int MaxPortIds = 200;

    /// <summary>Höchstens so viele Ids je Abfrage des eigenen Lesers.</summary>
    public const int ReaderChunk = 500;

    /// <summary>Höchstens so viele Kundenartikel-Zeilen je Etappe (Lesen und Schreiben).</summary>
    public const int MaxLinesPerTask = 2_000;

    /// <summary>Höchstens so viele Änderungen je <c>SaveWmsOrderLines</c>.</summary>
    public const int MaxLineChanges = 500;

    /// <summary>Höchstens so viele Etappen in der Geräteliste (WR-52).</summary>
    public const int MaxDeviceTasks = 500;

    /// <summary>
    /// Höchstens so viele offene Etappen der Auftragsgruppe, deren Datum die Geräteliste über den Port prüft (WR-52). Das
    /// WMS kennt das Datum nicht; gekürzt wird deshalb erst nach dem Datumsfenster (das Original hat 6'383 Etappen).
    /// </summary>
    public const int MaxOpenTasks = 20_000;

    /// <summary>Höchstens so viele Lageraufträge je Lagerkunde in einer Auswertung (wie <c>WmsPricingLimits.MaxOrders</c>).</summary>
    public const int MaxOrdersPerClient = 20_000;

    /// <summary>Höchstens so viele Etappen je Lesen eines Zeitraums.</summary>
    public const int MaxTasksPerPeriod = 2_000;

    /// <summary>Höchstens so viele Lagerkunden je Auftragsgruppe.</summary>
    public const int MaxClientsPerGroup = 500;

    /// <summary>Höchstens so viele Fachhinweise je Zeile.</summary>
    public const int MaxHintsPerLine = 5;

    /// <summary>Höchstens so viele Bestandszeilen für die Fachhinweise einer Etappe.</summary>
    public const int MaxStockRows = 5_000;

    /// <summary>Höchstens so viele Etappen je Lauf des Abgleichs (WR-61).</summary>
    public const int MaxSyncTake = 200;

    /// <summary>Höchstens so gross ist ein abgelegtes Dokument (20 MB).</summary>
    public const int MaxDocumentBytes = 20_971_520;

    /// <summary>Höchstlänge eines Dateinamens.</summary>
    public const int MaxFileNameLength = WmsValues.NameMaxLength;
}

/// <summary>WMS-Teil einer Etappe aus <c>wms_tasks</c> und <c>wms_orders</c> mit dem Lagerkunden.</summary>
public sealed record WmsTaskPart(
    Guid TaskId,
    Guid OrderId,
    Guid WmsOrderId,
    Guid ClientId,
    string ClientName,
    Guid? ClientBranchId,
    Guid? LockedByUserId,
    WmsDirection? LockedDirection,
    DateTimeOffset? LockedAt,
    DateTimeOffset? ClosedAt);

/// <summary>Kundenartikel-Zeile mit Artikel (ohne Verfolgung).</summary>
public sealed record WmsLineRow(
    Guid LineId,
    Guid TaskId,
    int Sequence,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    bool HasSerialNumbers,
    bool HasAssetNumber,
    int LineTypeNumber,
    decimal Quantity,
    decimal DeliveredQuantity,
    decimal UnitPrice,
    decimal? Duration,
    string Room,
    WmsProcessingState State,
    bool IsAdditional);

/// <summary>Bestand eines Kundenartikels an einem Ort (Fachhinweise).</summary>
public sealed record WmsItemStockRow(Guid ItemId, Guid LocationId, decimal Quantity);

/// <summary>Freie, offene Etappe mit ihrem Helios-Auftrag (Geräteliste; das Datum prüft der Auftrag).</summary>
public sealed record WmsOpenTask(Guid TaskId, Guid OrderId);

/// <summary>
/// Leser der Lageraufträge über den Lager-Kontext ohne Verfolgung (Umsetzung <c>W/Infrastructure/Wms/Orders/</c>). Jede
/// Abfrage ist begrenzt und läuft über einen Index (<c>wms_tasks.task_id</c>, <c>wms_order_lines.task_id</c>,
/// <c>wms_orders.order_id</c>, <c>wms_orders.client_id</c>, <c>wms_tasks.locked_by_user_id</c>,
/// <c>wms_task_documents (tenant_id, order_id)</c>, Primärschlüssel von <c>wms_files</c>).
/// </summary>
public interface IWmsOrderReader
{
    /// <summary>WMS-Teil der Etappen (je <see cref="WmsOrderLimits.ReaderChunk"/> Ids); andere fehlen.</summary>
    Task<IReadOnlyList<WmsTaskPart>> GetTaskPartsAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);

    /// <summary>WMS-Teil eines Auftrags; <c>null</c> ohne.</summary>
    Task<WmsOrderPartView?> GetOrderPartAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Zeilen der Etappe, wahlweise einer Richtung, nach Reihenfolge; höchstens <see cref="WmsOrderLimits.MaxLinesPerTask"/>.</summary>
    Task<IReadOnlyList<WmsLineRow>> ListLinesAsync(Guid taskId, WmsDirection? direction, CancellationToken cancellationToken);

    /// <summary>
    /// Nicht abgeschlossene Etappen der Lagerkunden mit Zeilen der Richtung im Stand &lt; 25, frei, mit ihrem Auftrag;
    /// höchstens <paramref name="limit"/>. Datum und «in Disposition zeigen» prüft der Aufrufer über den Auftrag.
    /// </summary>
    Task<IReadOnlyList<WmsOpenTask>> ListOpenTasksAsync(WmsDirection direction, IReadOnlyCollection<Guid> clientIds, int limit, CancellationToken cancellationToken);

    /// <summary>Vom Benutzer gesperrte Etappen.</summary>
    Task<IReadOnlyList<Guid>> ListLockedTaskIdsAsync(Guid userId, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Aktive, nicht gelöschte Lagerkunden der Auftragsgruppe; ohne Unterscheidung von Gross- und Kleinschreibung wie das
    /// Original (SQL Server, <c>usp_WMS_SD_ORDE_GetOrderList.sql:83</c>).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListClientIdsByOrderGroupAsync(string orderGroup, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Nicht gelöschte Dokumente des Auftrags in der Ersatz-Ablage mit Inhaltsart und Grösse aus <c>wms_files</c>, ohne den
    /// Inhalt zu lesen; älteste zuerst, höchstens <paramref name="limit"/>.
    /// </summary>
    Task<IReadOnlyList<WmsTaskDocumentInfo>> ListDocumentsAsync(Guid orderId, int limit, CancellationToken cancellationToken);

    /// <summary>Aufträge der Lageraufträge des Lagerkunden, neueste zuerst.</summary>
    Task<IReadOnlyList<Guid>> ListOrderIdsAsync(Guid clientId, int limit, CancellationToken cancellationToken);

    /// <summary>Bestand der Kundenartikel je Ort (Menge &gt; 0), grösste Menge zuerst.</summary>
    Task<IReadOnlyList<WmsItemStockRow>> ListStockAsync(IReadOnlyCollection<Guid> itemIds, int limit, CancellationToken cancellationToken);
}
