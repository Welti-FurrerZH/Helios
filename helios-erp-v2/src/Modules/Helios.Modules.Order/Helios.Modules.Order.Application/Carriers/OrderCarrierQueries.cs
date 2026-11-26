using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Carriers;

// Reiter «International» und «International Kalkulation» des Auftrags (Entwurf Auftrag 2.2, 8.3
// Paket 7): die Verkehrsträger und, nur lesbar, die aus der Offerte mitgenommenen Kalkulationszeilen
// (Routen unter api/v1/order/orders/{orderId}/carriers).

/// <summary>Die Verkehrsträger eines Auftrags nach Reihenfolge. Verlangt das Leserecht.</summary>
public sealed record ListOrderCarriers(Guid OrderId) : IQuery<OrderCarrierListDto>;

public sealed class ListOrderCarriersValidator : AbstractValidator<ListOrderCarriers>
{
    public ListOrderCarriersValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
    }
}

public sealed class ListOrderCarriersHandler(
    IOrderEntryRepository orders,
    IOrderCarrierRepository carriers,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : IQueryHandler<ListOrderCarriers, OrderCarrierListDto>
{
    public async Task<Result<OrderCarrierListDto>> Handle(ListOrderCarriers query, CancellationToken cancellationToken)
    {
        var loaded = await OrderExtrasSupport.LoadReadableAsync(orders, currentUser, query.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<OrderCarrierListDto>(loaded.Errors);
        }

        var order = loaded.Value;
        IReadOnlyList<OrderCarrierDto> items = (await carriers.ListByOrderAsync(order.Id, cancellationToken))
            .Where(carrier => !carrier.IsDeleted)
            .Select(carrier => carrier.ToDto())
            .ToList();
        var editable = await OrderExtrasSupport.IsEditableAsync(guard, currentUser, order, cancellationToken);
        return Result.Ok(new OrderCarrierListDto(order.Id.Value, order.OrderDate, editable, items));
    }
}

/// <summary>
/// Die Kalkulationszeilen eines Verkehrsträgers in der Reihenfolge der Kalkulation, nur lesbar
/// (W-07: im Original nie gespeichert). Verlangt das Leserecht.
/// </summary>
public sealed record GetOrderCarrierCalculation(Guid OrderId, Guid CarrierId) : IQuery<OrderCarrierCalculationDto>;

public sealed class GetOrderCarrierCalculationValidator : AbstractValidator<GetOrderCarrierCalculation>
{
    public GetOrderCarrierCalculationValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
        RuleFor(query => query.CarrierId).NotEmpty();
    }
}

public sealed class GetOrderCarrierCalculationHandler(
    IOrderEntryRepository orders,
    IOrderCarrierRepository carriers,
    ICurrentUser currentUser)
    : IQueryHandler<GetOrderCarrierCalculation, OrderCarrierCalculationDto>
{
    public async Task<Result<OrderCarrierCalculationDto>> Handle(GetOrderCarrierCalculation query, CancellationToken cancellationToken)
    {
        var loaded = await OrderExtrasSupport.LoadReadableAsync(orders, currentUser, query.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<OrderCarrierCalculationDto>(loaded.Errors);
        }

        var carrier = await carriers.GetByIdAsync(OrderCarrierId.From(query.CarrierId), cancellationToken);
        if (carrier is null || carrier.IsDeleted || carrier.OrderId != loaded.Value.Id)
        {
            return Result.Fail<OrderCarrierCalculationDto>(OrderExtrasSupport.CarrierNotFound(query.CarrierId));
        }

        IReadOnlyList<OrderCarrierCalculationLineDto> lines = carrier.OrderedCalculationLines.Select(line => line.ToDto()).ToList();
        return Result.Ok(new OrderCarrierCalculationDto(carrier.Id.Value, lines));
    }
}
