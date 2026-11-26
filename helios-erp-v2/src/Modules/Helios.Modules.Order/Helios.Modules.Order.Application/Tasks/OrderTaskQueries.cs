using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Tasks;

// ---------------------------------------------------------------------------
// Etappen eines Auftrags (Reiter «Allgemein › Bestellung», X:1951-1963)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Etappen eines Auftrags nach «Datum von» und Nummer (Original <c>ORDER BY dtmDateFrom</c>),
/// mit den Zählern der Positionen und des Bedarfs. Verlangt das Leserecht des Auftrags.
/// </summary>
public sealed record ListOrderTasks(Guid OrderId) : IQuery<IReadOnlyList<OrderTaskDto>>;

public sealed class ListOrderTasksValidator : AbstractValidator<ListOrderTasks>
{
    public ListOrderTasksValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
    }
}

public sealed class ListOrderTasksHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskRequirementRepository requirements,
    ICurrentUser currentUser)
    : IQueryHandler<ListOrderTasks, IReadOnlyList<OrderTaskDto>>
{
    public async Task<Result<IReadOnlyList<OrderTaskDto>>> Handle(ListOrderTasks query, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var orderId = OrderEntryId.From(query.OrderId);
        if (!await orders.ExistsAsync(orderId, cancellationToken))
        {
            return Result.Fail<IReadOnlyList<OrderTaskDto>>(OrderTaskSupport.OrderNotFound(query.OrderId));
        }

        var found = await tasks.ListByOrderAsync(orderId, cancellationToken);
        if (found.Count == 0)
        {
            return Result.Ok<IReadOnlyList<OrderTaskDto>>([]);
        }

        var positionCounts = (await positions.ListByOrderAsync(orderId, cancellationToken))
            .GroupBy(position => position.TaskId)
            .ToDictionary(group => group.Key, group => group.Count());
        var requirementCounts = (await requirements.ListByTasksAsync(found.Select(task => task.Id).ToList(), cancellationToken))
            .GroupBy(requirement => requirement.TaskId)
            .ToDictionary(group => group.Key, group => group.Count());

        IReadOnlyList<OrderTaskDto> result = found
            .Select(task => task.ToDto(
                positionCounts.GetValueOrDefault(task.Id),
                requirementCounts.GetValueOrDefault(task.Id)))
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>Eine Etappe des Auftrags. Verlangt das Leserecht des Auftrags.</summary>
public sealed record GetOrderTask(Guid OrderId, Guid TaskId) : IQuery<OrderTaskDto>;

public sealed class GetOrderTaskValidator : AbstractValidator<GetOrderTask>
{
    public GetOrderTaskValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
        RuleFor(query => query.TaskId).NotEmpty();
    }
}

public sealed class GetOrderTaskHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskRequirementRepository requirements,
    ICurrentUser currentUser)
    : IQueryHandler<GetOrderTask, OrderTaskDto>
{
    public async Task<Result<OrderTaskDto>> Handle(GetOrderTask query, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var order = await OrderTaskSupport.LoadOrderAsync(orders, query.OrderId, cancellationToken);
        if (order.IsFailed)
        {
            return Result.Fail<OrderTaskDto>(order.Errors);
        }

        var task = await OrderTaskSupport.LoadTaskAsync(tasks, order.Value, query.TaskId, cancellationToken);
        if (task.IsFailed)
        {
            return Result.Fail<OrderTaskDto>(task.Errors);
        }

        var positionCount = (await positions.ListByTaskAsync(task.Value.Id, cancellationToken)).Count;
        var requirementCount = await requirements.CountByTaskAsync(task.Value.Id, cancellationToken);
        return Result.Ok(task.Value.ToDto(positionCount, requirementCount));
    }
}

/// <summary>
/// Vorgaben einer neuen Etappe (R-32: nächste Nummer, Datum heute, «In Disposition anzeigen» ja) und
/// des Schalters «Depot» (R-31, einstellbar über <c>Helios:Order:DefaultStartTime</c>/<c>DefaultStopTime</c>).
/// Verlangt das Leserecht des Auftrags.
/// </summary>
public sealed record GetOrderTaskDefaults(Guid OrderId) : IQuery<OrderTaskDefaultsDto>;

public sealed class GetOrderTaskDefaultsValidator : AbstractValidator<GetOrderTaskDefaults>
{
    public GetOrderTaskDefaultsValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
    }
}

public sealed class GetOrderTaskDefaultsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IDossierDirectory dossiers,
    OrderTaskTimeDefaults timeDefaults,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<GetOrderTaskDefaults, OrderTaskDefaultsDto>
{
    public async Task<Result<OrderTaskDefaultsDto>> Handle(GetOrderTaskDefaults query, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var order = await OrderTaskSupport.LoadOrderAsync(orders, query.OrderId, cancellationToken);
        if (order.IsFailed)
        {
            return Result.Fail<OrderTaskDefaultsDto>(order.Errors);
        }

        DateOnly? closingDate = null;
        if (order.Value.DossierId is { } dossierId && dossiers.IsAvailable)
        {
            closingDate = (await dossiers.GetAsync(dossierId, cancellationToken))?.ClosingDate;
        }

        var next = await tasks.NextNumberAsync(order.Value.Id, cancellationToken);
        var defaults = OrderTaskCommandSupport.NewTaskData(clock.Today);
        return Result.Ok(new OrderTaskDefaultsDto(
            next,
            defaults.DateFrom,
            defaults.ShowInScheduling,
            timeDefaults.DepotStart,
            timeDefaults.DepotStop,
            closingDate));
    }
}
