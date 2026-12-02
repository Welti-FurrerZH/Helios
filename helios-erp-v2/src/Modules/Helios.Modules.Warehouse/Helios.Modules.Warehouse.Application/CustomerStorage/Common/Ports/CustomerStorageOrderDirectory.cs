using FluentResults;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;

/// <summary>
/// P-W1: Port zum Auftrag für das Kundenlager (Entwurf Kundenlager 6.1, 8.2): Suche der Kundenlager-Aufträge
/// (R-KL-10), Köpfe und Lagermiete-Positionen. Adapter:
/// <c>I/Warehouse/CustomerStorage/CustomerStorageOrderDirectoryAdapter.cs</c> (Paket KV).
/// </summary>
public interface ICustomerStorageOrderDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Kundenlager-Aufträge nach den Kriterien, geblättert (R-KL-10).</summary>
    Task<Result<PagedResult<StorageRentOrder>>> SearchRentOrdersAsync(
        StorageRentOrderCriteria criteria,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>Köpfe dieser Aufträge (auch gelöschte, mit Kennzeichen; höchstens 200 Ids je Aufruf des Adapters).</summary>
    Task<IReadOnlyList<StorageRentOrder>> GetRentOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);

    /// <summary>Lagermiete-Positionen dieser Aufträge (R-KL-12).</summary>
    Task<IReadOnlyList<StorageRentPosition>> ListRentPositionsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);
}

/// <summary>Kriterien der Suche «Kundenlager» (Entwurf Kundenlager 5.1).</summary>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="BranchId">Sparte des Auftrags.</param>
/// <param name="OrderNumberFrom">Auftrags-Nr. von.</param>
/// <param name="OrderNumberTo">Auftrags-Nr. bis.</param>
/// <param name="TaskDateFrom">«Etappendatum» von (F-KL-18).</param>
/// <param name="TaskDateTo">«Etappendatum» bis.</param>
/// <param name="Title">Titel (Teilwort).</param>
/// <param name="DossierIds">Dossiers (z. B. aus der Rechnungs-Nr., P-W4).</param>
/// <param name="CustomerIds">Kunden.</param>
/// <param name="ResponsibleUserId">Verantwortlicher.</param>
/// <param name="ExternalUserId">Aussendienst.</param>
/// <param name="OrderIds">Aufträge (z. B. aus der Suche über die Güter).</param>
public sealed record StorageRentOrderCriteria(
    Guid? DepartmentId,
    Guid? BranchId,
    int? OrderNumberFrom,
    int? OrderNumberTo,
    DateOnly? TaskDateFrom,
    DateOnly? TaskDateTo,
    string? Title,
    IReadOnlyList<Guid>? DossierIds,
    IReadOnlyList<Guid>? CustomerIds,
    Guid? ResponsibleUserId,
    Guid? ExternalUserId,
    IReadOnlyList<Guid>? OrderIds);

/// <summary>Kopf eines Kundenlager-Auftrags.</summary>
public sealed record StorageRentOrder(
    Guid Id,
    int Number,
    string Title,
    DateOnly OrderDate,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? CustomerAddressId,
    Guid? DossierId,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string? ModifiedBy,
    DateTimeOffset? ModifiedAt,
    bool IsDeleted);

/// <summary>Lagermiete-Position eines Auftrags (R-KL-12).</summary>
public sealed record StorageRentPosition(
    Guid PositionId,
    Guid OrderId,
    Guid TaskId,
    int TaskNumber,
    Guid? SchedulingDepartmentId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    decimal Quantity,
    bool IsDeleted);

/// <summary>
/// Ersatz-Umsetzung, solange der Auftrag nicht angeschlossen ist (Gesamtplan G-W18): die Suche scheitert mit
/// «nicht verfügbar», Lesen liefert leere Listen. Das Kundenlager ist dann nicht benutzbar, Güter und Korrektur
/// schon (ohne Auftrags-Nr.).
/// </summary>
public sealed class UnavailableCustomerStorageOrderDirectory : ICustomerStorageOrderDirectory
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "customer_storage_order_directory";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<PagedResult<StorageRentOrder>>> SearchRentOrdersAsync(
        StorageRentOrderCriteria criteria,
        int page,
        int pageSize,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<PagedResult<StorageRentOrder>>(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<IReadOnlyList<StorageRentOrder>> GetRentOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StorageRentOrder>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<StorageRentPosition>> ListRentPositionsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StorageRentPosition>>([]);
}
