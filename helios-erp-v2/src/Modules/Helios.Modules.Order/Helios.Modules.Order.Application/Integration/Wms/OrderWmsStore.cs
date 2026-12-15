using Helios.Modules.Order.Domain.Wms;

namespace Helios.Modules.Order.Application.Integration.Wms;

/// <summary>
/// Datenzugriff der Angebote an das WMS (WMS-Kern 6.4; Paket WA der Welle W5). Liest ohne Verfolgung;
/// nur <see cref="AddRequestAsync"/> merkt eine Zeile zum Speichern vor (gespeichert von der Klammer des
/// Befehls).
/// </summary>
/// <remarks>
/// Umsetzung: <c>…Order.Infrastructure/Persistence/Wms/OrderWmsStore.cs</c>, eingetragen mit
/// <c>services.AddOrderWms();</c>. Jede Abfrage ist begrenzt und läuft über einen Index: Anfrage über
/// (<c>tenant_id, request_id</c>), Etappen und Aufträge über den Primärschlüssel (höchstens 200 Ids), die
/// erste Lieferadresse über (<c>task_id, sort_order</c>), Etappen der Aufträge über (<c>order_id, number</c>)
/// mit Höchstzahl, Positionen einer Etappe über <c>task_id</c>.
/// </remarks>
public interface IOrderWmsStore
{
    /// <summary>Die schon erfasste Anfrage des WMS; <c>null</c>, wenn es sie nicht gibt.</summary>
    /// <param name="requestId">Die Anfrage.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<OrderWarehouseRequest?> FindRequestAsync(Guid requestId, CancellationToken cancellationToken = default);

    /// <summary>Merkt eine Anfrage zum Speichern vor.</summary>
    /// <param name="request">Die Zeile.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task AddRequestAsync(OrderWarehouseRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Etappen mit ihrem Auftrag, auch gelöschte (dann <c>IsDeleted</c>); unbekannte Ids fehlen. Die
    /// Dossiernummer bleibt leer (sie liest der Befehl über das Dossier).
    /// </summary>
    /// <param name="taskIds">Die Etappen (höchstens 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WarehouseTaskInfoDto>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Köpfe der Aufträge, auch gelöschter (dann <c>IsDeleted</c>); unbekannte Ids fehlen. Die
    /// Dossiernummer bleibt leer.
    /// </summary>
    /// <param name="orderIds">Die Aufträge (höchstens 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WarehouseOrderHeadDto>> GetOrderHeadsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Nicht gelöschte Etappen der Aufträge mit «Datum von» im Zeitraum, nach Auftrag und Nummer;
    /// höchstens <paramref name="limit"/> Ids.
    /// </summary>
    /// <param name="orderIds">Die Aufträge (höchstens 200).</param>
    /// <param name="from">Erster Tag.</param>
    /// <param name="to">Letzter Tag.</param>
    /// <param name="shownInSchedulingOnly">Nur Etappen mit «In Disposition anzeigen».</param>
    /// <param name="limit">Höchstzahl Ids.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<Guid>> ListTaskIdsAsync(
        IReadOnlyCollection<Guid> orderIds,
        DateOnly from,
        DateOnly to,
        bool shownInSchedulingOnly,
        int limit,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Nicht gelöschte Positionen der Etappe der Gruppenarten 1 und 3, auch Lagermiete (mit Kennzeichen),
    /// nach Reihenfolge (WR-59, WR-60).
    /// </summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WarehouseDeliveryPositionDto>> ListDeliveryPositionsAsync(Guid taskId, CancellationToken cancellationToken = default);
}
