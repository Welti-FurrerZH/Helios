using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Orders;

/// <summary>
/// Ersatz für <see cref="IWmsPortalOrderIntake"/> und <see cref="IWmsPortalOrderDirectory"/> (Teil 1 B-4, B-5), solange
/// Teil 1 keine Umsetzung registriert: Schreiben meldet «nicht angeschlossen» (422,
/// <c>integration.wms_portal_orders.unavailable</c>), Lesen findet nichts. <c>AddWmsPortalOrders()</c> registriert ihn
/// mit <c>TryAddScoped</c>; die Umsetzung von Teil 1 (<c>AddWmsOrders()</c>, früher aufgerufen) hat Vorrang.
/// </summary>
public sealed class UnavailableWmsPortalOrders : IWmsPortalOrderIntake, IWmsPortalOrderDirectory
{
    /// <summary>Kurzname für die Meldung.</summary>
    public const string PortName = "wms_portal_orders";

    public Task<Result<WmsOrderRef>> CreateAsync(Guid clientId, WmsPortalOrderInput input, WmsOrderOrigin origin, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<WmsOrderRef>(IntegrationErrors.Unavailable(PortName)));

    public Task<Result<WmsOrderRef>> UpdateAsync(Guid clientId, Guid orderId, uint expectedVersion, WmsPortalOrderInput input, WmsOrderOrigin origin, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<WmsOrderRef>(IntegrationErrors.Unavailable(PortName)));

    public Task<Result<WmsOrderRef>> DeleteAsync(Guid clientId, Guid orderId, WmsOrderOrigin origin, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<WmsOrderRef>(IntegrationErrors.Unavailable(PortName)));

    public Task<WmsPortalOrderPage> SearchAsync(
        Guid clientId,
        WmsPortalOrderFilter filter,
        int page,
        int pageSize,
        WmsPortalOrderSort sort,
        bool descending,
        CancellationToken cancellationToken) =>
        Task.FromResult(new WmsPortalOrderPage([], 0));

    public Task<WmsPortalOrderView?> GetAsync(Guid clientId, Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult<WmsPortalOrderView?>(null);

    public Task<WmsDocumentContent?> OpenDocumentAsync(Guid clientId, Guid orderId, Guid documentId, CancellationToken cancellationToken) =>
        Task.FromResult<WmsDocumentContent?>(null);

    public Task<IReadOnlyList<string>> ListCostCentersAsync(Guid clientId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([]);
}
