using FluentResults;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Common.Ports;

/// <summary>Etappe mit auszulagernden Positionen («aus Auftrag übernehmen», R-L27).</summary>
public sealed record WarehouseIssueTask(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    DateOnly DateFrom,
    Guid? DossierId,
    Guid? CustomerId,
    int OpenPositionCount);

/// <summary>Etappe zu Auftrags- und Etappennummer (Dialog «Artikel einlagern», R-L31).</summary>
public sealed record WarehouseTaskRef(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    bool IsReturn,
    Guid? CustomerId,
    Guid DepartmentId,
    bool IsDeleted);

/// <summary>Auftragsposition, wie das Lager sie braucht.</summary>
public sealed record WarehousePosition(
    Guid PositionId,
    Guid OrderId,
    int OrderNumber,
    Guid TaskId,
    int TaskNumber,
    bool TaskIsReturn,
    Guid ItemId,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    decimal Quantity,
    decimal DeliveredQuantity,
    int Status,
    Guid? CustomerId,
    bool IsDeleted);

/// <summary>Nachmeldung einer Bewegung an die Position (R-L28, R-L30, R-L33).</summary>
/// <param name="MovementId">Die Bewegung (wiederholbar über sie).</param>
/// <param name="PositionId">Die Position.</param>
/// <param name="QuantityDelta">Änderung der gelieferten Menge (negativ bei der Rücknahme).</param>
/// <param name="SubstituteItemId">Ersatzartikel (R-L30).</param>
public sealed record WarehouseDelivery(Guid MovementId, Guid PositionId, decimal QuantityDelta, Guid? SubstituteItemId);

/// <summary>Ergebnis der Nachmeldung.</summary>
/// <param name="MovementId">Die Bewegung.</param>
/// <param name="PositionId">Bei Ersatz die neue Position.</param>
/// <param name="Applied">Übernommen.</param>
/// <param name="Rule">Regelname der Ablehnung.</param>
public sealed record WarehouseDeliveryResult(Guid MovementId, Guid PositionId, bool Applied, string? Rule);

/// <summary>
/// Port P-L1 (Entwurf «Lager» 6.1): Etappen und Positionen des Auftrags lesen, Lieferungen nachmelden.
/// Adapter: <c>Integration/Warehouse/Orders/WarehouseOrderGatewayAdapter.cs</c> (Paket LB).
/// </summary>
public interface IWarehouseOrderGateway
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Etappen mit Positionen im Status 20 (R-L27), nach Auftragsnummer.</summary>
    Task<Result<PagedResult<WarehouseIssueTask>>> ListIssueTasksAsync(Guid? schedulingDepartmentId, string? search, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>Die auszulagernden Positionen einer Etappe.</summary>
    Task<Result<IReadOnlyList<WarehousePosition>>> ListIssuePositionsAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Die Etappe zu Auftrags- und Etappennummer; <c>null</c>, wenn es sie nicht gibt.</summary>
    Task<WarehouseTaskRef?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken);

    /// <summary>
    /// Der Auftrag zu einer Auftragsnummer (Lagerjournal mit Auftrags-Nr. ohne Schein-Nr.); <c>null</c>,
    /// wenn es ihn nicht gibt. Wie im Original zählt auch ein gelöschter Auftrag.
    /// </summary>
    Task<Guid?> FindOrderAsync(int orderNumber, CancellationToken cancellationToken);

    /// <summary>
    /// Die Etappe zu ihrer Id (Buchung auf einen Arbeitsschritt ohne vorgeschlagene Positionen);
    /// <c>null</c>, wenn es sie nicht gibt.
    /// </summary>
    Task<WarehouseTaskRef?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Die Positionen, die eine Rücknahme auf diese Etappe vorschlägt (R-L31).</summary>
    Task<Result<IReadOnlyList<WarehousePosition>>> ListReturnPositionsAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Die Positionen (unbekannte fehlen in der Liste).</summary>
    Task<IReadOnlyList<WarehousePosition>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken);

    /// <summary>Meldet Lieferungen und Rücknahmen an die Positionen (wiederholbar über <see cref="WarehouseDelivery.MovementId"/>).</summary>
    Task<Result<IReadOnlyList<WarehouseDeliveryResult>>> RecordDeliveriesAsync(IReadOnlyList<WarehouseDelivery> deliveries, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung: Listen leer, <c>null</c>; <see cref="RecordDeliveriesAsync"/> meldet
/// <c>integration.warehouse_order_gateway.unavailable</c>. Folge: nur freie Buchungen.
/// </summary>
public sealed class UnavailableWarehouseOrderGateway : IWarehouseOrderGateway
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "warehouse_order_gateway";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<PagedResult<WarehouseIssueTask>>> ListIssueTasksAsync(Guid? schedulingDepartmentId, string? search, int page, int pageSize, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(PagedResult<WarehouseIssueTask>.Empty(page, pageSize)));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<WarehousePosition>>> ListIssuePositionsAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<WarehousePosition>>([]));

    /// <inheritdoc />
    public Task<WarehouseTaskRef?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken) =>
        Task.FromResult<WarehouseTaskRef?>(null);

    /// <inheritdoc />
    public Task<Guid?> FindOrderAsync(int orderNumber, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(null);

    /// <inheritdoc />
    public Task<WarehouseTaskRef?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult<WarehouseTaskRef?>(null);

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<WarehousePosition>>> ListReturnPositionsAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<WarehousePosition>>([]));

    /// <inheritdoc />
    public Task<IReadOnlyList<WarehousePosition>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehousePosition>>([]);

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<WarehouseDeliveryResult>>> RecordDeliveriesAsync(IReadOnlyList<WarehouseDelivery> deliveries, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<IReadOnlyList<WarehouseDeliveryResult>>(IntegrationErrors.Unavailable(PortName)));
}
