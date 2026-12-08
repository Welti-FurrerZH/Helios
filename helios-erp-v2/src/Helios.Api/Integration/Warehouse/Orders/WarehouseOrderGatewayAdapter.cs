using System.Globalization;
using FluentResults;
using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Order.Application.Integration.Warehouse;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Exceptions;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Orders;

/// <summary>
/// Port P-L1 des Lagers (Entwurf «Lager» 6.1) über die Angebote des Auftrags (6.4, Paket LZ): Etappen und
/// Positionen zum Auslagern und zur Rücknahme, Positionen lesen, Nachmeldung der Bewegungen. Nur
/// <c>sender.Send</c>, keine Fachregel; Listen über 200 Ids werden aufgeteilt (Vertrag K-6).
/// </summary>
/// <remarks>
/// Lesefehler sind unerwartet (die Angebote verlangen nur eine Anmeldung) und werden zur Ausnahme, wo der Port
/// kein <see cref="Result"/> kennt. Die Nachmeldung ist ein Befehl über <see cref="ISender"/> und speichert alle
/// Kontexte (V S-2); ein Versionskonflikt dabei wird zum <see cref="ConflictError"/>, statt die Buchung als
/// Ausnahme abzubrechen (Muster <c>InvoiceOrderCommands</c>). Wiederholt wird nicht (Auftrag Bau W3).
/// </remarks>
internal sealed class WarehouseOrderGatewayAdapter(ISender sender) : IWarehouseOrderGateway
{
    /// <summary>Name des Befehls in der Meldung eines Konflikts.</summary>
    public const string RecordCommand = nameof(RecordWarehouseDeliveries);

    public bool IsAvailable => true;

    public async Task<Result<PagedResult<WarehouseIssueTask>>> ListIssueTasksAsync(
        Guid? schedulingDepartmentId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListWarehouseIssueTasks(schedulingDepartmentId, search, page, pageSize), cancellationToken);
        return result.IsFailed
            ? Result.Fail<PagedResult<WarehouseIssueTask>>(result.Errors)
            : Result.Ok(result.Value.Map(task => new WarehouseIssueTask(
                task.TaskId,
                task.OrderId,
                task.OrderNumber,
                task.TaskNumber,
                task.DateFrom,
                task.DossierId,
                task.CustomerId,
                task.OpenPositionCount)));
    }

    public async Task<Result<IReadOnlyList<WarehousePosition>>> ListIssuePositionsAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListWarehouseIssuePositions(taskId), cancellationToken);
        return result.IsFailed
            ? Result.Fail<IReadOnlyList<WarehousePosition>>(result.Errors)
            : Result.Ok<IReadOnlyList<WarehousePosition>>(result.Value.Select(Position).ToList());
    }

    public async Task<WarehouseTaskRef?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new FindWarehouseTask(orderNumber, taskNumber), cancellationToken);
        if (result.IsFailed)
        {
            throw WarehouseIntegrationFailure.Of(nameof(FindWarehouseTask), result);
        }

        return TaskRef(result.Value);
    }

    public async Task<Guid?> FindOrderAsync(int orderNumber, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new FindWarehouseOrder(orderNumber), cancellationToken);
        if (result.IsFailed)
        {
            throw WarehouseIntegrationFailure.Of(nameof(FindWarehouseOrder), result);
        }

        return result.Value?.OrderId;
    }

    public async Task<WarehouseTaskRef?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetWarehouseTask(taskId), cancellationToken);
        if (result.IsFailed)
        {
            throw WarehouseIntegrationFailure.Of(nameof(GetWarehouseTask), result);
        }

        return TaskRef(result.Value);
    }

    public async Task<Result<IReadOnlyList<WarehousePosition>>> ListReturnPositionsAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListWarehouseReturnPositions(taskId), cancellationToken);
        return result.IsFailed
            ? Result.Fail<IReadOnlyList<WarehousePosition>>(result.Errors)
            : Result.Ok<IReadOnlyList<WarehousePosition>>(result.Value.Select(Position).ToList());
    }

    public async Task<IReadOnlyList<WarehousePosition>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(positionIds);
        var positions = new List<WarehousePosition>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(positionIds))
        {
            var result = await sender.Send(new GetWarehousePositions(chunk), cancellationToken);
            if (result.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(GetWarehousePositions), result);
            }

            positions.AddRange(result.Value.Select(Position));
        }

        return positions;
    }

    public async Task<Result<IReadOnlyList<WarehouseDeliveryResult>>> RecordDeliveriesAsync(
        IReadOnlyList<WarehouseDelivery> deliveries,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(deliveries);
        var results = new List<WarehouseDeliveryResult>(deliveries.Count);
        foreach (var chunk in deliveries.Chunk(WarehouseIntegrationIds.MaxIds))
        {
            var input = chunk
                .Select(delivery => new WarehouseDeliveryInput(delivery.MovementId, delivery.PositionId, delivery.QuantityDelta, delivery.SubstituteItemId))
                .ToList();
            Result<IReadOnlyList<WarehouseDeliveryResultDto>> result;
            try
            {
                result = await sender.Send(new RecordWarehouseDeliveries(input), cancellationToken);
            }
            catch (ConcurrencyConflictException exception)
            {
                return Result.Fail<IReadOnlyList<WarehouseDeliveryResult>>(ConflictOf(exception));
            }

            if (result.IsFailed)
            {
                return Result.Fail<IReadOnlyList<WarehouseDeliveryResult>>(result.Errors);
            }

            results.AddRange(result.Value.Select(row => new WarehouseDeliveryResult(row.MovementId, row.PositionId, row.Applied, row.Rule)));
        }

        return Result.Ok<IReadOnlyList<WarehouseDeliveryResult>>(results);
    }

    private static WarehouseTaskRef? TaskRef(WarehouseTaskDto? task) =>
        task is null
            ? null
            : new WarehouseTaskRef(task.TaskId, task.OrderId, task.OrderNumber, task.TaskNumber, task.IsReturn, task.CustomerId, task.DepartmentId, task.IsDeleted);

    private static WarehousePosition Position(WarehousePositionDto row) =>
        new(
            row.PositionId,
            row.OrderId,
            row.OrderNumber,
            row.TaskId,
            row.TaskNumber,
            row.TaskIsReturn,
            row.ItemId,
            row.GroupTypeNumber,
            row.IsWarehouseRent,
            row.Quantity,
            row.DeliveredQuantity,
            row.Status,
            row.CustomerId,
            row.IsDeleted);

    /// <summary>Der Fehler zu einem Versionskonflikt; er nennt Befehl und Entitätstyp, keine Inhalte.</summary>
    private static ConflictError ConflictOf(ConcurrencyConflictException exception)
    {
        var error = new ConflictError(string.Create(
            CultureInfo.InvariantCulture,
            $"Die Meldung an den Auftrag ({RecordCommand}) ist an einer gleichzeitigen Änderung gescheitert ({exception.EntityType})."));
        error.WithMetadata("command", RecordCommand);
        error.WithMetadata("entityType", exception.EntityType);
        return error;
    }
}
