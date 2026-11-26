using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Scheduling;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Integration;

/// <summary>Bedarf einer Etappe in der Sicht der Disposition.</summary>
/// <param name="FunctionId">Fähigkeit oder leer.</param>
/// <param name="LicenseTypeNumber">Bewilligung (Typ 1047) oder 0.</param>
/// <param name="Quantity">Anzahl.</param>
public sealed record SchedulableRequirementDto(Guid? FunctionId, int LicenseTypeNumber, decimal Quantity);

/// <summary>
/// Eine Etappe für die Disposition (Entwurf 6.3, <c>ListSchedulableTasks</c>; Datenbedarf von
/// <c>usp_ORDE_Scheduling</c> laut A11 2.2): Termin, Zeiten, Status, Sperre, Kunde (nur Id), Bedarf
/// und Zuteilungen. Keine Beträge und keine fremden Namen (Vertrag 2.1).
/// </summary>
public sealed record SchedulableTaskDto
{
    public required Guid TaskId { get; init; }
    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required string OrderTitle { get; init; }
    public required int OrderStatus { get; init; }
    public Guid? CustomerId { get; init; }
    public Guid? DossierId { get; init; }
    public required Guid DepartmentId { get; init; }
    public Guid? BranchId { get; init; }
    public required int TaskNumber { get; init; }
    public required string Name { get; init; }
    public required int Status { get; init; }
    public required bool IsLocked { get; init; }
    public required bool IsTemporarilyScheduled { get; init; }
    public required bool IsOption { get; init; }
    public required DateOnly DateFrom { get; init; }
    public DateOnly? DateTo { get; init; }
    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }
    public Guid? SchedulingDepartmentId { get; init; }
    public Guid? LocationId { get; init; }
    public Guid? DispoLocationId { get; init; }
    public required int TransferStatus { get; init; }
    public required bool IsOpportunitySlip { get; init; }
    public required string DispoRemarks { get; init; }
    public required IReadOnlyList<SchedulableRequirementDto> Requirements { get; init; }
    public required IReadOnlyList<OrderTaskAssignmentDto> Assignments { get; init; }

    /// <summary>Versionsmarke der Etappe für <see cref="ApplyScheduling"/>.</summary>
    public required uint Version { get; init; }
}

/// <summary>
/// Angebot an die Disposition (Entwurf 6.3): die Etappen mit «In Disposition anzeigen», deren
/// Zeitraum den Zeitraum <paramref name="From"/> bis <paramref name="To"/> schneidet, auf Wunsch nur
/// eines Dispositionsbereichs; nach Datum, Auftrag und Nummer. Ohne Route, nur über <c>ISender</c>;
/// verlangt nur eine Anmeldung (Vertrag M-9).
/// </summary>
/// <param name="From">Erster Tag.</param>
/// <param name="To">Letzter Tag (eingeschlossen), höchstens 92 Tage nach dem ersten.</param>
/// <param name="SchedulingDepartmentId">Nur dieser Dispositionsbereich, sonst alle.</param>
public sealed record ListSchedulableTasks(DateOnly From, DateOnly To, Guid? SchedulingDepartmentId = null) : IQuery<IReadOnlyList<SchedulableTaskDto>>;

public sealed class ListSchedulableTasksValidator : AbstractValidator<ListSchedulableTasks>
{
    public ListSchedulableTasksValidator()
    {
        RuleFor(query => query.From).NotEqual(default(DateOnly)).WithMessage(OrderTaskRules.DateRequiredMessage);
        RuleFor(query => query.To)
            .Must((query, to) => to >= query.From)
            .WithMessage(OrderAssignmentRules.RangeMessage)
            .Must((query, to) => to.DayNumber - query.From.DayNumber <= OrderSchedulingRules.MaxSchedulableRangeDays)
            .WithMessage(OrderSchedulingRules.SchedulableRangeMessage);
    }
}

public sealed class ListSchedulableTasksHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    ICurrentUser currentUser)
    : IQueryHandler<ListSchedulableTasks, IReadOnlyList<SchedulableTaskDto>>
{
    public async Task<Result<IReadOnlyList<SchedulableTaskDto>>> Handle(ListSchedulableTasks query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var found = (await tasks.ListByDateAsync(query.From, query.To, query.SchedulingDepartmentId, cancellationToken))
            .Where(task => !task.IsDeleted && task.ShowInScheduling)
            .ToList();
        if (found.Count == 0)
        {
            return Result.Ok<IReadOnlyList<SchedulableTaskDto>>([]);
        }

        var taskIds = found.Select(task => task.Id).ToList();
        var ordersById = (await orders.ListByIdsAsync(found.Select(task => task.OrderId).Distinct().ToList(), cancellationToken))
            .ToDictionary(order => order.Id);
        var requirementsByTask = (await requirements.ListByTasksAsync(taskIds, cancellationToken))
            .Where(requirement => !requirement.IsDeleted)
            .ToLookup(requirement => requirement.TaskId);
        var assignmentsByTask = (await assignments.ListByTasksAsync(taskIds, cancellationToken))
            .Where(assignment => !assignment.IsDeleted)
            .ToLookup(assignment => assignment.TaskId);

        IReadOnlyList<SchedulableTaskDto> result = found
            .Where(task => ordersById.ContainsKey(task.OrderId))
            .Select(task => ToDto(task, ordersById[task.OrderId], requirementsByTask[task.Id], assignmentsByTask[task.Id]))
            .ToList();
        return Result.Ok(result);
    }

    private static SchedulableTaskDto ToDto(
        OrderTask task,
        OrderEntry order,
        IEnumerable<OrderTaskRequirement> taskRequirements,
        IEnumerable<OrderTaskAssignment> taskAssignments) => new()
        {
            TaskId = task.Id.Value,
            OrderId = order.Id.Value,
            OrderNumber = order.Number,
            OrderTitle = order.Title,
            OrderStatus = order.Status,
            CustomerId = order.CustomerId,
            DossierId = order.DossierId,
            DepartmentId = order.DepartmentId,
            BranchId = order.BranchId,
            TaskNumber = task.Number,
            Name = task.Name,
            Status = task.Status,
            IsLocked = task.IsLocked,
            IsTemporarilyScheduled = task.IsTemporarilyScheduled,
            IsOption = task.IsOption,
            DateFrom = task.DateFrom,
            DateTo = task.DateTo,
            DepotTimeFrom = task.DepotTimeFrom,
            DepotTimeTo = task.DepotTimeTo,
            CustomerTimeFrom = task.CustomerTimeFrom,
            CustomerTimeTo = task.CustomerTimeTo,
            SchedulingDepartmentId = task.SchedulingDepartmentId,
            LocationId = task.LocationId,
            DispoLocationId = task.DispoLocationId,
            TransferStatus = task.TransferStatus,
            IsOpportunitySlip = task.IsOpportunitySlip,
            DispoRemarks = task.DispoRemarks,
            Requirements = taskRequirements
                .Select(requirement => new SchedulableRequirementDto(requirement.FunctionId, requirement.LicenseTypeNumber, requirement.Quantity))
                .ToList(),
            Assignments = taskAssignments.Select(assignment => assignment.ToDto()).ToList(),
            Version = task.Version,
        };
}
