using System.Linq.Expressions;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Warehouse;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Order.Application.Integration.Warehouse;

/// <summary>
/// Datenzugriff der Angebote an das Lager (Entwurf Lager 6.4, VL-2; Paket LZ der Lager-Welle W2).
/// Ohne ausdrückliche Angabe gelten die Filter des Modells (Mandant, nicht gelöscht).
/// </summary>
/// <remarks>
/// Umsetzung: <c>…Order.Infrastructure/Persistence/Warehouse/OrderWarehouseStore.cs</c>, eingetragen mit
/// <c>services.AddOrderWarehouse();</c>. Welche Positionen eine Liste umfasst, bestimmen die Ausdrücke in
/// <see cref="OrderWarehousePositionRules"/>; die Umsetzung übersetzt sie nach SQL. Jede Abfrage ist
/// begrenzt: Ids (höchstens 200) über den Primärschlüssel, eine Etappe bzw. ein Auftrag über den Index
/// auf <c>task_id</c> bzw. <c>order_id</c>, die Liste R-L27 über den Teilindex
/// <c>ix_order_positions_ready_for_warehouse</c>, der Bedarf über den Zeitraum (höchstens 366 Tage) und
/// eine Höchstzahl Zeilen.
/// </remarks>
public interface IOrderWarehouseStore
{
    /// <summary>Etappen mit auszulagernden Positionen (R-L27), nach Auftrags- und Etappennummer, seitenweise.</summary>
    /// <param name="filter">Dispositionsbereich und gesuchte Nummern.</param>
    /// <param name="page">Seite ab 1.</param>
    /// <param name="pageSize">Zeilen je Seite (1 bis 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<PagedResult<WarehouseIssueTaskDto>> ListIssueTasksAsync(WarehouseIssueTaskFilter filter, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Die auszulagernden Positionen einer Etappe (<see cref="OrderWarehousePositionRules.IsIssuePosition"/>), nach Reihenfolge.</summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WarehousePositionDto>> ListIssuePositionsAsync(Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>Nicht gelöschte Etappe zu Auftrags- und Etappennummer; der Auftrag darf gelöscht sein.</summary>
    /// <param name="orderNumber">Die Auftragsnummer.</param>
    /// <param name="taskNumber">Die Etappennummer.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<WarehouseTaskDto?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken = default);

    /// <summary>Nicht gelöschte Etappe zur Id; der Auftrag darf gelöscht sein.</summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<WarehouseTaskDto?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Positionen für die Rücknahme (<see cref="OrderWarehousePositionRules.IsReturnPosition"/>) einer Etappe
    /// oder, ohne Etappe, des ganzen Auftrags; nach Etappennummer und Reihenfolge.
    /// </summary>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="taskId">Die Etappe; leer = alle Etappen des Auftrags.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WarehousePositionDto>> ListReturnPositionsAsync(Guid orderId, Guid? taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Positionen, auch gelöschte und solche gelöschter Etappen oder Aufträge (dann <c>IsDeleted</c>);
    /// unbekannte Ids fehlen.
    /// </summary>
    /// <param name="positionIds">Die Positionen (höchstens 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WarehousePositionDto>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default);

    /// <summary>Schon erfasste Bewegungen mit der Position, an der sie wirkten.</summary>
    /// <param name="movementIds">Die Bewegungen (höchstens 200).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyDictionary<Guid, Guid>> ListRecordedDeliveriesAsync(IReadOnlyCollection<Guid> movementIds, CancellationToken cancellationToken = default);

    /// <summary>Merkt eine angewendete Bewegung zum Speichern vor (gespeichert von der Klammer des Befehls).</summary>
    /// <param name="delivery">Die Zeile.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task AddDeliveryAsync(OrderWarehouseDelivery delivery, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verwirft alle noch nicht gespeicherten Änderungen des Auftrags im laufenden Scope: neue Zeilen
    /// werden losgelöst, geänderte auf ihre gelesenen Werte zurückgesetzt, gelöschte wiederhergestellt.
    /// Für <see cref="RecordWarehouseDeliveries"/>, wenn er nach den ersten Änderungen scheitert: Sein
    /// Aufrufer (Lagerbuchung) speichert weiter und nähme sonst einen Teilstand mit. Der Befehl kommt nur
    /// über die Adapter des Lagers, deren Scope sonst nichts am Auftrag ändert.
    /// </summary>
    /// <returns>Anzahl verworfener Einträge.</returns>
    int DiscardUnsavedChanges();

    /// <summary>
    /// Bestellte Mengen im Zeitraum (R-L53): je Position eine Zeile, nach Auftrags-, Etappen- und
    /// Artikelnummer; höchstens <paramref name="limit"/> Zeilen.
    /// </summary>
    /// <param name="filter">Zeitraum, Bereich des Auftrags und Gruppenart.</param>
    /// <param name="limit">Höchstzahl Zeilen.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<WarehouseDemandRowDto>> ListDemandAsync(WarehouseDemandFilter filter, int limit, CancellationToken cancellationToken = default);
}

/// <summary>Einschränkung der Liste R-L27.</summary>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe; leer = alle.</param>
/// <param name="OrderNumber">Genau diese Auftragsnummer; leer = alle.</param>
/// <param name="TaskNumber">Genau diese Etappennummer; leer = alle.</param>
public sealed record WarehouseIssueTaskFilter(Guid? SchedulingDepartmentId, int? OrderNumber, int? TaskNumber);

/// <summary>Einschränkung des Bedarfs R-L53.</summary>
/// <param name="From">Erster Tag (Etappendatum).</param>
/// <param name="To">Letzter Tag.</param>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="GroupTypeNumber">Gruppenart 1 (Verkauf) oder 3 (Miete ohne Lagermiete).</param>
public sealed record WarehouseDemandFilter(DateOnly From, DateOnly To, Guid DepartmentId, int GroupTypeNumber);

/// <summary>
/// Welche Positionen das Lager sieht (Entwurf Lager R-L27, R-L31, R-L53). Als Ausdrücke, damit der
/// Datenzugriff sie nach SQL übersetzt und die Tests dieselbe Regel prüfen.
/// </summary>
/// <remarks>
/// Die Gruppenart ist die der Momentaufnahme in der Position (<c>GroupTypeNumber</c>,
/// <c>IsWarehouseRent</c>); das Original liest die heutige Gruppe des Artikels
/// (<c>usp_WARE_GetWarehouseStorageInfo.sql</c>, <c>IGR.intType</c>).
/// </remarks>
public static class OrderWarehousePositionRules
{
    /// <summary>Gruppenart «Verkauf».</summary>
    public const int SalesGroupType = 1;

    /// <summary>Gruppenart «Miete» (mit Kennzeichen: Lagermiete).</summary>
    public const int RentGroupType = 3;

    /// <summary>R-L27: Status 20 («bereit»), Gruppenart 1 oder 3, ohne Lagermiete.</summary>
    public static Expression<Func<OrderPosition, bool>> IsIssuePosition { get; } = position =>
        position.Status == OrderStatusRules.Ready
        && (position.GroupTypeNumber == SalesGroupType || position.GroupTypeNumber == RentGroupType)
        && !position.IsWarehouseRent;

    /// <summary>R-L31: Status über 15, gelieferte Menge über 0, Gruppenart 1 oder 3, ohne Lagermiete.</summary>
    public static Expression<Func<OrderPosition, bool>> IsReturnPosition { get; } = position =>
        position.Status > OrderStatusRules.Captured
        && position.DeliveredQuantity > 0m
        && (position.GroupTypeNumber == SalesGroupType || position.GroupTypeNumber == RentGroupType)
        && !position.IsWarehouseRent;

    /// <summary>R-L53: Positionen der verlangten Gruppenart (1 oder 3), ohne Lagermiete.</summary>
    /// <param name="groupTypeNumber">Die Gruppenart.</param>
    public static Expression<Func<OrderPosition, bool>> IsDemandPosition(int groupTypeNumber) => position =>
        position.GroupTypeNumber == groupTypeNumber && !position.IsWarehouseRent;
}
