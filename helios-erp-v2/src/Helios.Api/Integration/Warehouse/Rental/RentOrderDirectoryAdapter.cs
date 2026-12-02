using FluentResults;
using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Rental;

/// <summary>
/// <see cref="IRentOrderDirectory"/> (Entwurf Mietkonto 6.3; Gesamtplan 3.2): Aufträge des Dossiers über
/// <see cref="ListOrdersOfDossier"/>, Etappen und Positionen über <see cref="ListRentalTaskReferences"/> und
/// <see cref="ListRentalPositions"/> (je Abfrage höchstens 200 Ids), Verkauf und Transfer über
/// <see cref="AddRentalSalePosition"/> und <see cref="TransferRentalOrder"/> (VM-1 bis VM-3). Eine Fachregel
/// enthält er nicht.
/// </summary>
/// <remarks>
/// Die Lesemethoden kennen kein <c>Result</c>: Ein Fehler des Auftrags bricht mit einer Ausnahme ab, statt
/// still «nichts gefunden» zu melden. Verkauf und Transfer reichen Fehler unverändert zurück. Den Preis der
/// Rückfallpreisliste (alter Schlüssel, Einstellung des Mietkontos, Liste 83) holt der Adapter beim Artikel
/// (<see cref="FindItemPrices"/>), weil die Preisfindung des Auftrags nur Ids kennt; «kein Preis» oder eine
/// fehlende Liste heisst «keiner», dann gilt die Standardpreisliste.
/// </remarks>
internal sealed class RentOrderDirectoryAdapter(ISender sender) : IRentOrderDirectory
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<Guid>> ListOrderIdsOfDossierAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        if (dossierId == Guid.Empty)
        {
            return [];
        }

        var orders = await sender.Send(new ListOrdersOfDossier(dossierId), cancellationToken);
        if (orders.IsFailed)
        {
            throw WarehouseIntegrationFailure.Of(nameof(ListOrdersOfDossier), orders);
        }

        return [.. orders.Value.Where(order => !order.IsDeleted).Select(order => order.Id).Distinct()];
    }

    public async Task<IReadOnlyList<RentTaskReference>> GetTaskReferencesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        var result = new List<RentTaskReference>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(taskIds))
        {
            var tasks = await sender.Send(new ListRentalTaskReferences(chunk), cancellationToken);
            if (tasks.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListRentalTaskReferences), tasks);
            }

            result.AddRange(tasks.Value.Select(task => new RentTaskReference(
                task.TaskId,
                task.OrderId,
                task.OrderNumber,
                task.OrderTitle,
                task.OrderDate,
                task.DossierId,
                task.CustomerId,
                task.DepartmentId,
                task.BranchId,
                task.SchedulingDepartmentId,
                task.TaskNumber,
                task.TaskDateFrom,
                task.ResponsibleUserId,
                task.IsOrderDeleted,
                task.IsTaskDeleted)));
        }

        return result;
    }

    public async Task<IReadOnlyList<RentPositionReference>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken)
    {
        var result = new List<RentPositionReference>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(positionIds))
        {
            var positions = await sender.Send(new ListRentalPositions(chunk), cancellationToken);
            if (positions.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListRentalPositions), positions);
            }

            result.AddRange(positions.Value.Select(position => new RentPositionReference(
                position.PositionId,
                position.OrderId,
                position.TaskId,
                position.ItemId,
                position.UnitPrice,
                position.Status,
                position.IsDeleted)));
        }

        return result;
    }

    public async Task<Result<RentSalePosition>> AddSalePositionAsync(RentSalePositionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var fallbackPrice = await FallbackPriceAsync(request, cancellationToken);
        if (fallbackPrice.IsFailed)
        {
            return Result.Fail<RentSalePosition>(fallbackPrice.Errors);
        }

        var created = await sender.Send(
            new AddRentalSalePosition(
                request.PositionId,
                request.OrderId,
                request.TaskId,
                request.ItemId,
                request.Quantity,
                request.SaleDate,
                request.FallbackPriceListLegacyId,
                fallbackPrice.Value),
            cancellationToken);
        return created.IsFailed
            ? Result.Fail<RentSalePosition>(created.Errors)
            : Result.Ok(new RentSalePosition(created.Value.PositionId, created.Value.UnitPrice, created.Value.TotalAmount));
    }

    public async Task<Result<RentOrderTransfer>> TransferOrderAsync(RentOrderTransferRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var transfer = await sender.Send(
            new TransferRentalOrder(request.NewOrderId, request.SourceOrderId, request.TargetDossierId, request.PositionIds ?? []),
            cancellationToken);
        if (transfer.IsFailed)
        {
            return Result.Fail<RentOrderTransfer>(transfer.Errors);
        }

        return Result.Ok(new RentOrderTransfer(
            transfer.Value.NewOrderId,
            transfer.Value.NewOrderNumber,
            [.. transfer.Value.Moves.Select(move => new RentPositionMove(move.SourcePositionId, move.NewPositionId, move.NewTaskId, move.NewTaskNumber))]));
    }

    /// <summary>
    /// Der Preis des Verkaufsartikels in der Rückfallpreisliste am Tag des Verkaufs; <c>null</c> ohne Liste,
    /// ohne Preis, bei unbekanntem Artikel oder nicht (mehr) vorhandener Liste.
    /// </summary>
    private async Task<Result<decimal?>> FallbackPriceAsync(RentSalePositionRequest request, CancellationToken cancellationToken)
    {
        if (request.FallbackPriceListLegacyId is not > 0 || request.ItemId == Guid.Empty || request.SaleDate == default)
        {
            return Result.Ok<decimal?>(null);
        }

        var quotes = await sender.Send(
            new FindItemPrices([request.ItemId], request.SaleDate, PriceListLegacyId: request.FallbackPriceListLegacyId),
            cancellationToken);
        if (quotes.IsSuccess)
        {
            return Result.Ok(quotes.Value.FirstOrDefault(quote => quote.ItemId == request.ItemId) is { HasPrice: true } quote
                ? (decimal?)quote.UnitPrice
                : null);
        }

        return quotes.HasError<BusinessRuleError>() || quotes.HasError<NotFoundError>()
            ? Result.Ok<decimal?>(null)
            : Result.Fail<decimal?>(quotes.Errors);
    }
}
