using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.Wms.Common.Ports;

/// <summary>Auftrag für die Schnellerfassung bzw. das Portal (wiederholbar über <see cref="RequestId"/>).</summary>
/// <param name="Notes">Interne Notiz; <c>null</c> lässt sie beim Ändern unverändert (Portal bei Aufträgen aus den Masken).</param>
/// <param name="ContactPerson">Kontaktperson des Kopfs (alt <c>strContacPerson1</c>); <c>null</c> = unverändert.</param>
/// <param name="ContactPhone">Telefon des Kontakts (alt <c>strContacTel1</c>); <c>null</c> = unverändert.</param>
/// <param name="ContactMobile">Mobile des Kontakts (alt <c>strContactMobile</c>); <c>null</c> = unverändert.</param>
/// <param name="ContactEmail">E-Mail des Kontakts (alt <c>strContactEMail</c>); <c>null</c> = unverändert.</param>
/// <param name="CostCenter">Kostenstelle (alt <c>strContactFax</c>); <c>null</c> = unverändert.</param>
/// <param name="KeepCustomerContact">
/// Beim Ändern bleibt der Kontakt (<c>CustomerContactId</c>) des Auftrags, wie das Portal im Original <c>intAddrDID</c>
/// stehen lässt; <see cref="CustomerContactId"/> wird dann nicht gelesen.
/// </param>
public sealed record WmsOrderDraft(
    Guid RequestId,
    Guid DossierId,
    string Title,
    DateOnly OrderDate,
    string CustomerReference,
    Guid? CustomerAddressId,
    Guid? CustomerContactId,
    string? Notes,
    WmsTaskDraft Task,
    IReadOnlyList<WmsAddressDraft> Addresses,
    IReadOnlyList<WmsServicePositionDraft> ServicePositions,
    string? ContactPerson = null,
    string? ContactPhone = null,
    string? ContactMobile = null,
    string? ContactEmail = null,
    string? CostCenter = null,
    bool KeepCustomerContact = false);

/// <summary>Etappe des Auftrags.</summary>
public sealed record WmsTaskDraft(
    string Name,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? CustomerTimeFrom,
    TimeOnly? CustomerTimeTo,
    string DateTimeText,
    string Volume,
    string Instructions,
    string AuxiliaryMaterial,
    string Packing,
    bool ShowInScheduling);

/// <summary>Adresse der Etappe (Felder wie <c>OrderTaskAddressData</c>).</summary>
public sealed record WmsAddressDraft(
    int Kind,
    string Company,
    string Name,
    string FirstName,
    string Street,
    string AddressLine2,
    string Zip,
    string City,
    Guid? CountryId,
    string Phone1,
    string Phone2,
    string Mobile,
    string Floor,
    string Distance,
    string Elevator,
    string Remarks);

/// <summary>Leistungsposition der Etappe (Artikel des Moduls Artikel).</summary>
public sealed record WmsServicePositionDraft(Guid ItemId, decimal Quantity, decimal? Duration, int OrderTypeNumber, string Room);

/// <summary>Ergebnis der Anlage; <see cref="WasCreated"/> = false bei Wiederholung.</summary>
public sealed record WmsOrderCreated(Guid OrderId, Guid TaskId, int OrderNumber, int TaskNumber, bool WasCreated);

/// <summary>Etappe aus Sicht des WMS.</summary>
public sealed record WmsTaskInfo(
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
    bool IsDeleted);

/// <summary>Kopf eines Auftrags aus Sicht des WMS.</summary>
public sealed record WmsOrderHead(
    Guid OrderId,
    int Number,
    Guid? DossierId,
    long? DossierNumber,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? CustomerAddressId,
    string Title,
    string CustomerReference,
    DateOnly OrderDate,
    Guid? ResponsibleUserId,
    Guid? AccountManagerUserId,
    bool IsDeleted);

/// <summary>Auftragsposition für den Lieferschein.</summary>
public sealed record WmsDeliveryPosition(
    Guid PositionId,
    Guid TaskId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    decimal Quantity,
    decimal DeliveredQuantity,
    int OrderTypeNumber,
    string Room,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    bool IsDeleted);

/// <summary>Port zum Auftrag (Anbieter Auftrag; Entwurf «WMS-Kern» 6.1). Über 200 Ids teilt der Adapter auf.</summary>
public interface IWmsOrderGateway
{
    /// <summary>Der Auftrag ist angeschlossen.</summary>
    bool IsAvailable { get; }

    /// <summary>Legt Auftrag und Etappe an (wiederholbar über <see cref="WmsOrderDraft.RequestId"/>).</summary>
    Task<Result<WmsOrderCreated>> CreateOrderAsync(WmsOrderDraft draft, CancellationToken cancellationToken);

    /// <summary>Ändert Auftrag und Etappe.</summary>
    Task<Result> UpdateOrderAsync(Guid orderId, WmsOrderDraft draft, CancellationToken cancellationToken);

    /// <summary>Löscht den Auftrag (wiederholbar; gelöscht = Erfolg).</summary>
    Task<Result> DeleteOrderAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Die Etappen unter den Ids.</summary>
    Task<IReadOnlyList<WmsTaskInfo>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);

    /// <summary>Die Köpfe der Aufträge unter den Ids.</summary>
    Task<IReadOnlyList<WmsOrderHead>> GetOrderHeadsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);

    /// <summary>Etappen der Aufträge mit Datum im Zeitraum (Schrittkosten; ersetzt P-WL1 von Teil 2).</summary>
    Task<IReadOnlyList<Guid>> ListTaskIdsAsync(IReadOnlyCollection<Guid> orderIds, DateOnly from, DateOnly to, bool shownInSchedulingOnly, CancellationToken cancellationToken);

    /// <summary>Positionen der Etappe für den Lieferschein.</summary>
    Task<Result<IReadOnlyList<WmsDeliveryPosition>>> ListDeliveryPositionsAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Hebt den Status der Etappe (nie senken, wiederholbar; WR-61).</summary>
    Task<Result> RaiseTaskStatusAsync(Guid taskId, int status, CancellationToken cancellationToken);

    /// <summary>Schliesst die Positionen der Gruppenarten 1 und 3 (&lt; 30 → 30; WR-59); liefert die Zahl.</summary>
    Task<Result<int>> CloseTaskPositionsAsync(Guid taskId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung: Listen leer; Schreibaufrufe melden <c>integration.wms_order_gateway.unavailable</c>. Folge: keine
/// Schnellerfassung, keine Nachmeldung (der Abgleich holt nach).
/// </summary>
public sealed class UnavailableWmsOrderGateway : IWmsOrderGateway
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "wms_order_gateway";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<WmsOrderCreated>> CreateOrderAsync(WmsOrderDraft draft, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<WmsOrderCreated>(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<Result> UpdateOrderAsync(Guid orderId, WmsOrderDraft draft, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<Result> DeleteOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<IReadOnlyList<WmsTaskInfo>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTaskInfo>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<WmsOrderHead>> GetOrderHeadsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsOrderHead>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<Guid>> ListTaskIdsAsync(IReadOnlyCollection<Guid> orderIds, DateOnly from, DateOnly to, bool shownInSchedulingOnly, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<WmsDeliveryPosition>>> ListDeliveryPositionsAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<IReadOnlyList<WmsDeliveryPosition>>(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<Result> RaiseTaskStatusAsync(Guid taskId, int status, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<Result<int>> CloseTaskPositionsAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<int>(IntegrationErrors.Unavailable(PortName)));
}
