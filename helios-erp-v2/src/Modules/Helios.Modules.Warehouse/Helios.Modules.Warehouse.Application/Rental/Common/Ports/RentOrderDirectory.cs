using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.Rental.Common.Ports;

/// <summary>
/// Port zum Auftrag (Entwurf Mietkonto 6.1, 8.4; Gesamtplan 3.2): Aufträge eines Dossiers, Etappen und
/// Positionen nachschlagen, Verkaufsposition anlegen (R-16), Auftrag für den Transfer kopieren (R-64 bis R-66).
/// Adapter: <c>I/Warehouse/Rental/RentOrderDirectoryAdapter.cs</c> (Paket MV).
/// </summary>
public interface IRentOrderDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Die nicht gelöschten Aufträge des Dossiers (mit Unteraufträgen; R-30, R-43).</summary>
    Task<IReadOnlyList<Guid>> ListOrderIdsOfDossierAsync(Guid dossierId, CancellationToken cancellationToken);

    /// <summary>Etappen mit Auftrag (höchstens 200 Ids je Aufruf im Adapter).</summary>
    Task<IReadOnlyList<RentTaskReference>> GetTaskReferencesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);

    /// <summary>Auftragspositionen (Preis, Status, gelöscht).</summary>
    Task<IReadOnlyList<RentPositionReference>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken);

    /// <summary>Legt die Verkaufsposition an (R-16); wiederholbar mit derselben <c>PositionId</c> (R-19).</summary>
    Task<Result<RentSalePosition>> AddSalePositionAsync(RentSalePositionRequest request, CancellationToken cancellationToken);

    /// <summary>Kopiert einen Auftrag mit den genannten Positionen ins Ziel-Dossier (R-64 bis R-66); wiederholbar mit derselben <c>NewOrderId</c>.</summary>
    Task<Result<RentOrderTransfer>> TransferOrderAsync(RentOrderTransferRequest request, CancellationToken cancellationToken);
}

/// <summary>Eine Etappe mit den Angaben ihres Auftrags.</summary>
public sealed record RentTaskReference(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    string OrderTitle,
    DateOnly OrderDate,
    Guid? DossierId,
    Guid? CustomerId,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? SchedulingDepartmentId,
    int TaskNumber,
    DateOnly TaskDateFrom,
    Guid? ResponsibleUserId,
    bool IsOrderDeleted,
    bool IsTaskDeleted);

/// <summary>Eine Auftragsposition.</summary>
public sealed record RentPositionReference(Guid PositionId, Guid OrderId, Guid TaskId, Guid ItemId, decimal UnitPrice, int Status, bool IsDeleted);

/// <summary>Anfrage für die Verkaufsposition (R-16).</summary>
public sealed record RentSalePositionRequest(
    Guid PositionId,
    Guid OrderId,
    Guid TaskId,
    Guid ItemId,
    decimal Quantity,
    DateOnly SaleDate,
    int? FallbackPriceListLegacyId);

/// <summary>Die angelegte Verkaufsposition.</summary>
public sealed record RentSalePosition(Guid PositionId, decimal UnitPrice, decimal TotalAmount);

/// <summary>Anfrage für den Transfer eines Auftrags.</summary>
public sealed record RentOrderTransferRequest(Guid NewOrderId, Guid SourceOrderId, Guid TargetDossierId, IReadOnlyList<Guid> PositionIds);

/// <summary>Der neue Auftrag mit den umgezogenen Positionen.</summary>
public sealed record RentOrderTransfer(Guid NewOrderId, int NewOrderNumber, IReadOnlyList<RentPositionMove> Moves);

/// <summary>Eine kopierte Auftragsposition.</summary>
public sealed record RentPositionMove(Guid SourcePositionId, Guid NewPositionId, Guid NewTaskId, int NewTaskNumber);

/// <summary>
/// Ersatz-Umsetzung, solange der Auftrag nicht angeschlossen ist: leere Listen; Verkauf und Transfer
/// scheitern mit «nicht verfügbar».
/// </summary>
public sealed class UnavailableRentOrderDirectory : IRentOrderDirectory
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "rent_order_directory";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<Guid>> ListOrderIdsOfDossierAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<RentTaskReference>> GetTaskReferencesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentTaskReference>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<RentPositionReference>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentPositionReference>>([]);

    /// <inheritdoc />
    public Task<Result<RentSalePosition>> AddSalePositionAsync(RentSalePositionRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<RentSalePosition>(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<Result<RentOrderTransfer>> TransferOrderAsync(RentOrderTransferRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<RentOrderTransfer>(IntegrationErrors.Unavailable(PortName)));
}
