using System.Globalization;
using FluentResults;
using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Wms.Orders;

/// <summary>
/// Port <see cref="IWmsOrderGateway"/> des WMS (Entwurf «WMS-Kern» 6.1) über die Angebote des Auftrags (6.4, Paket WA).
/// Nur <c>sender.Send</c>, keine Fachregel; Listen über 200 Ids werden aufgeteilt (Vertrag K-6).
/// </summary>
/// <remarks>
/// Lesefehler sind unerwartet (die Angebote verlangen nur eine Anmeldung) und werden zur Ausnahme, wo der Port kein
/// <see cref="Result"/> kennt. Die Befehle speichern über <see cref="ISender"/> im Auftrag selbst (V S-2, S-6); ein
/// Versionskonflikt dabei wird zum <see cref="ConflictError"/>.
/// </remarks>
internal sealed class WmsOrderGatewayAdapter(ISender sender) : IWmsOrderGateway
{
    public bool IsAvailable => true;

    public async Task<Result<WmsOrderCreated>> CreateOrderAsync(WmsOrderDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var result = await SendAsync(nameof(CreateWarehouseOrder), new CreateWarehouseOrder(draft.RequestId, draft.DossierId, Input(draft)), cancellationToken);
        return result.IsFailed
            ? Result.Fail<WmsOrderCreated>(result.Errors)
            : Result.Ok(new WmsOrderCreated(result.Value.OrderId, result.Value.TaskId, result.Value.OrderNumber, result.Value.TaskNumber, result.Value.WasCreated));
    }

    public async Task<Result> UpdateOrderAsync(Guid orderId, WmsOrderDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return await SendAsync(nameof(UpdateWarehouseOrder), new UpdateWarehouseOrder(orderId, Input(draft)), cancellationToken);
    }

    public async Task<Result> DeleteOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        await SendAsync(nameof(DeleteWarehouseOrder), new DeleteWarehouseOrder(orderId), cancellationToken);

    public async Task<IReadOnlyList<WmsTaskInfo>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        var tasks = new List<WmsTaskInfo>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(taskIds))
        {
            var result = await sender.Send(new GetWarehouseTasks(chunk), cancellationToken);
            if (result.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(GetWarehouseTasks), result);
            }

            tasks.AddRange(result.Value.Select(task => new WmsTaskInfo(
                task.TaskId,
                task.OrderId,
                task.OrderNumber,
                task.TaskNumber,
                task.TaskName,
                task.DateFrom,
                task.ShowInScheduling,
                task.Status,
                task.OrderTitle,
                task.Volume,
                task.Instructions,
                task.CustomerId,
                task.DossierId,
                task.DossierNumber,
                task.FirstDeliveryAddressName,
                task.IsDeleted)));
        }

        return tasks;
    }

    public async Task<IReadOnlyList<WmsOrderHead>> GetOrderHeadsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        var heads = new List<WmsOrderHead>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(orderIds))
        {
            var result = await sender.Send(new GetWarehouseOrderHeads(chunk), cancellationToken);
            if (result.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(GetWarehouseOrderHeads), result);
            }

            heads.AddRange(result.Value.Select(head => new WmsOrderHead(
                head.OrderId,
                head.Number,
                head.DossierId,
                head.DossierNumber,
                head.DepartmentId,
                head.BranchId,
                head.CustomerId,
                head.CustomerAddressId,
                head.Title,
                head.CustomerReference,
                head.OrderDate,
                head.ResponsibleUserId,
                head.AccountManagerUserId,
                head.IsDeleted)));
        }

        return heads;
    }

    public async Task<IReadOnlyList<Guid>> ListTaskIdsAsync(
        IReadOnlyCollection<Guid> orderIds,
        DateOnly from,
        DateOnly to,
        bool shownInSchedulingOnly,
        CancellationToken cancellationToken)
    {
        var ids = new List<Guid>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(orderIds))
        {
            var result = await sender.Send(new ListWarehouseTaskIds(chunk, from, to, shownInSchedulingOnly), cancellationToken);
            if (result.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListWarehouseTaskIds), result);
            }

            ids.AddRange(result.Value);
        }

        return ids;
    }

    public async Task<Result<IReadOnlyList<WmsDeliveryPosition>>> ListDeliveryPositionsAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListWarehouseDeliveryPositions(taskId), cancellationToken);
        return result.IsFailed
            ? Result.Fail<IReadOnlyList<WmsDeliveryPosition>>(result.Errors)
            : Result.Ok<IReadOnlyList<WmsDeliveryPosition>>(result.Value.Select(position => new WmsDeliveryPosition(
                position.PositionId,
                position.TaskId,
                position.ItemId,
                position.ItemNumber,
                position.ItemName,
                position.Quantity,
                position.DeliveredQuantity,
                position.OrderTypeNumber,
                position.Room,
                position.GroupTypeNumber,
                position.IsWarehouseRent,
                position.IsDeleted)).ToList());
    }

    public async Task<Result> RaiseTaskStatusAsync(Guid taskId, int status, CancellationToken cancellationToken) =>
        await SendAsync(nameof(RaiseWarehouseTaskStatus), new RaiseWarehouseTaskStatus(taskId, status), cancellationToken);

    public async Task<Result<int>> CloseTaskPositionsAsync(Guid taskId, CancellationToken cancellationToken) =>
        await SendAsync(nameof(CloseWarehouseTaskPositions), new CloseWarehouseTaskPositions(taskId), cancellationToken);

    /// <summary>Der Entwurf des Ports als Eingabe des Angebots (Feld für Feld).</summary>
    internal static WarehouseOrderInput Input(WmsOrderDraft draft) =>
        new(
            draft.Title,
            draft.OrderDate,
            draft.CustomerReference,
            draft.CustomerAddressId,
            draft.CustomerContactId,
            draft.Notes,
            new WarehouseTaskInput(
                draft.Task.Name,
                draft.Task.DateFrom,
                draft.Task.DateTo,
                draft.Task.CustomerTimeFrom,
                draft.Task.CustomerTimeTo,
                draft.Task.DateTimeText,
                draft.Task.Volume,
                draft.Task.Instructions,
                draft.Task.AuxiliaryMaterial,
                draft.Task.Packing,
                draft.Task.ShowInScheduling),
            draft.Addresses.Select(address => new WarehouseAddressInput(
                address.Kind,
                address.Company,
                address.Name,
                address.FirstName,
                address.Street,
                address.AddressLine2,
                address.Zip,
                address.City,
                address.CountryId,
                address.Phone1,
                address.Phone2,
                address.Mobile,
                address.Floor,
                address.Distance,
                address.Elevator,
                address.Remarks)).ToList(),
            draft.ServicePositions.Select(position => new WarehouseServicePositionInput(
                position.ItemId,
                position.Quantity,
                position.Duration,
                position.OrderTypeNumber,
                position.Room)).ToList(),
            draft.ContactPerson,
            draft.ContactPhone,
            draft.ContactMobile,
            draft.ContactEmail,
            draft.CostCenter,
            draft.KeepCustomerContact);

    private async Task<Result<T>> SendAsync<T>(string command, IRequest<Result<T>> request, CancellationToken cancellationToken)
    {
        try
        {
            return await sender.Send(request, cancellationToken);
        }
        catch (ConcurrencyConflictException exception)
        {
            return Result.Fail<T>(ConflictOf(command, exception));
        }
    }

    private async Task<Result> SendAsync(string command, IRequest<Result> request, CancellationToken cancellationToken)
    {
        try
        {
            return await sender.Send(request, cancellationToken);
        }
        catch (ConcurrencyConflictException exception)
        {
            return Result.Fail(ConflictOf(command, exception));
        }
    }

    /// <summary>Der Fehler zu einem Versionskonflikt; er nennt Befehl und Entitätstyp, keine Inhalte.</summary>
    internal static ConflictError ConflictOf(string command, ConcurrencyConflictException exception)
    {
        var error = new ConflictError(string.Create(
            CultureInfo.InvariantCulture,
            $"Der Auftrag ({command}) ist an einer gleichzeitigen Änderung gescheitert ({exception.EntityType})."));
        error.WithMetadata("command", command);
        error.WithMetadata("entityType", exception.EntityType);
        return error;
    }
}
