using FluentResults;
using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Order.Application.Integration.CustomerStorage;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Shared.Application.Models;
using MediatR;

namespace Helios.Api.Integration.Warehouse.CustomerStorage;

/// <summary>
/// P-W1 <see cref="ICustomerStorageOrderDirectory"/> (Entwurf Kundenlager 6.1, 8.3; Gesamtplan 3.2, Paket KV):
/// Suche über <see cref="SearchStorageRentOrders"/>, Köpfe über <see cref="ListStorageRentOrders"/> und
/// Lagermiete-Positionen über <see cref="ListStorageRentPositions"/> (je Abfrage höchstens 200 Ids). Eine
/// Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Die Suche reicht Fehler des Auftrags unverändert zurück (auch die Grenzen der Liste: höchstens 200 Dossiers
/// und Debitoren, 500 Aufträge); leere und doppelte Ids nimmt der Adapter vorher heraus, eine angegebene Liste
/// bleibt aber eine Liste (leer findet nichts). Die Lesemethoden kennen kein <c>Result</c>: Ein Fehler des
/// Auftrags bricht mit einer Ausnahme ab, statt still «nichts gefunden» zu melden.
/// </remarks>
internal sealed class CustomerStorageOrderDirectoryAdapter(ISender sender) : ICustomerStorageOrderDirectory
{
    public bool IsAvailable => true;

    public async Task<Result<PagedResult<StorageRentOrder>>> SearchRentOrdersAsync(
        StorageRentOrderCriteria criteria,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var found = await sender.Send(
            new SearchStorageRentOrders
            {
                DepartmentId = criteria.DepartmentId,
                BranchId = criteria.BranchId,
                OrderNumberFrom = criteria.OrderNumberFrom,
                OrderNumberTo = criteria.OrderNumberTo,
                TaskDateFrom = criteria.TaskDateFrom,
                TaskDateTo = criteria.TaskDateTo,
                Title = criteria.Title,
                DossierIds = Ids(criteria.DossierIds),
                CustomerIds = Ids(criteria.CustomerIds),
                ResponsibleUserId = criteria.ResponsibleUserId,
                ExternalUserId = criteria.ExternalUserId,
                OrderIds = Ids(criteria.OrderIds),
                Page = page,
                PageSize = pageSize,
            },
            cancellationToken);
        return found.IsFailed
            ? Result.Fail<PagedResult<StorageRentOrder>>(found.Errors)
            : Result.Ok(found.Value.Map(ToOrder));
    }

    public async Task<IReadOnlyList<StorageRentOrder>> GetRentOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        var result = new List<StorageRentOrder>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(orderIds))
        {
            var orders = await sender.Send(new ListStorageRentOrders(chunk), cancellationToken);
            if (orders.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListStorageRentOrders), orders);
            }

            result.AddRange(orders.Value.Select(ToOrder));
        }

        return result;
    }

    public async Task<IReadOnlyList<StorageRentPosition>> ListRentPositionsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        var result = new List<StorageRentPosition>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(orderIds))
        {
            var positions = await sender.Send(new ListStorageRentPositions(chunk), cancellationToken);
            if (positions.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListStorageRentPositions), positions);
            }

            result.AddRange(positions.Value.Select(position => new StorageRentPosition(
                position.PositionId,
                position.OrderId,
                position.TaskId,
                position.TaskNumber,
                position.SchedulingDepartmentId,
                position.ItemId,
                position.ItemNumber,
                position.ItemName,
                position.GroupTypeNumber,
                position.IsWarehouseRent,
                position.Quantity,
                position.IsDeleted)));
        }

        return result;
    }

    /// <summary>Ohne leere und doppelte Ids; ohne Liste keine Einschränkung (<c>null</c> bleibt <c>null</c>).</summary>
    private static List<Guid>? Ids(IReadOnlyList<Guid>? ids) => ids is null ? null : WarehouseIntegrationIds.Clean(ids);

    private static StorageRentOrder ToOrder(StorageRentOrderDto order) => new(
        order.Id,
        order.Number,
        order.Title,
        order.OrderDate,
        order.DepartmentId,
        order.BranchId,
        order.CustomerId,
        order.CustomerAddressId,
        order.DossierId,
        order.CreatedBy,
        order.CreatedAt,
        order.ModifiedBy,
        order.ModifiedAt,
        order.IsDeleted);
}
