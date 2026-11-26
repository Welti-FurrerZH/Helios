using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Scheduling;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Integration;

// Angebote des Auftrags an Agentur Bestellung, Rückmeldung, Rechnung und Lager (Entwurf 6.3, Paket 6).
// Ohne Route, nur über ISender (Adapter jener Module); sie verlangen deshalb nur eine Anmeldung
// (Vertrag M-9) und sind wiederholbar (Vertrag S-3). Die genauen Signaturen legen die Entwürfe jener
// Masken fest; gebaut ist, was die Regeln des Auftrags (3.9) betrifft. Listen mit Ids umfassen
// höchstens 200 Einträge (Vertrag K-6).

/// <summary>Gemeinsame Grenzen und Prüfungen der Folge-Angebote.</summary>
internal static class OrderFollowUpSupport
{
    public const int MaxIds = 200;

    public const string IdListMessage = "Es braucht 1 bis 200 Ids, keine davon leer.";

    /// <summary>1 bis 200 Ids, keine leer.</summary>
    public static bool IsIdList(IReadOnlyCollection<Guid>? ids) => ids is { Count: > 0 and <= MaxIds } && ids.All(id => id != Guid.Empty);

    public static NotFoundError PositionNotFound(Guid id) => new("Position", id);

    /// <summary>Lädt die Positionen; Fehler, wenn eine fehlt (dann ändert sich nichts).</summary>
    public static async Task<Result<IReadOnlyList<OrderPosition>>> LoadPositionsAsync(
        IOrderPositionRepository positions,
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken)
    {
        var loaded = new List<OrderPosition>(ids.Count);
        foreach (var id in ids.Distinct())
        {
            var position = await positions.GetByIdAsync(OrderPositionId.From(id), cancellationToken).ConfigureAwait(false);
            if (position is null || position.IsDeleted)
            {
                return Result.Fail<IReadOnlyList<OrderPosition>>(PositionNotFound(id));
            }

            loaded.Add(position);
        }

        return Result.Ok<IReadOnlyList<OrderPosition>>(loaded);
    }

    /// <summary>Die Aufträge der Positionen (je einmal geladen, zum Ändern verfolgt).</summary>
    public static async Task<IReadOnlyList<OrderEntry>> LoadOrdersAsync(
        IOrderEntryRepository orders,
        IEnumerable<OrderPosition> positions,
        CancellationToken cancellationToken)
    {
        var result = new List<OrderEntry>();
        foreach (var orderId in positions.Select(position => position.OrderId).Distinct())
        {
            if (await orders.GetByIdAsync(orderId, cancellationToken).ConfigureAwait(false) is { } order)
            {
                result.Add(order);
            }
        }

        return result;
    }
}

// ---------------------------------------------------------------------------
// Agentur Bestellung
// ---------------------------------------------------------------------------

/// <summary>Adresse einer Etappe in der Sicht der Agentur Bestellung.</summary>
public sealed record AgencyTaskAddressDto(int SortOrder, int Kind, string Company, string Name, string FirstName, string Street, string Zip, string City, Guid? CountryId, string Floor);

/// <summary>Eine Zuteilung einer Agentur-Ressource mit Etappe, Auftragsnummer und Adressen (Entwurf 6.3).</summary>
public sealed record AgencyAssignmentDto
{
    public required OrderTaskAssignmentDto Assignment { get; init; }
    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required string OrderTitle { get; init; }
    public Guid? CustomerId { get; init; }
    public required Guid TaskId { get; init; }
    public required int TaskNumber { get; init; }
    public required string TaskName { get; init; }
    public required DateOnly TaskDateFrom { get; init; }
    public DateOnly? TaskDateTo { get; init; }
    public Guid? SchedulingDepartmentId { get; init; }
    public required IReadOnlyList<AgencyTaskAddressDto> Addresses { get; init; }

    /// <summary>Status der Etappe (Entwurf Disposition 6.2, G-5: die Agentur Bestellung nimmt nur 25 bis 29).</summary>
    public int TaskStatus { get; init; }

    /// <summary>Dossier des Auftrags (Entwurf Disposition 6.2, G-5).</summary>
    public Guid? DossierId { get; init; }
}

/// <summary>
/// Zuteilungen der Arten 3 und 4 (Agenturmitarbeiter, Agenturfahrzeug) auf Etappen im Zeitraum, auf
/// Wunsch nur eines Dispositionsbereichs (Original <c>usp_ORDE_GetTempResourceForTempGroup.sql:78</c>,
/// laut A06 3.8).
/// </summary>
public sealed record ListAgencyAssignments(DateOnly From, DateOnly To, Guid? SchedulingDepartmentId = null) : IQuery<IReadOnlyList<AgencyAssignmentDto>>;

public sealed class ListAgencyAssignmentsValidator : AbstractValidator<ListAgencyAssignments>
{
    public ListAgencyAssignmentsValidator()
    {
        RuleFor(query => query.From).NotEqual(default(DateOnly));
        RuleFor(query => query.To)
            .Must((query, to) => to >= query.From && to.DayNumber - query.From.DayNumber <= OrderSchedulingRules.MaxSchedulableRangeDays)
            .WithMessage(OrderSchedulingRules.SchedulableRangeMessage);
    }
}

public sealed class ListAgencyAssignmentsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAddressRepository addresses,
    IOrderTaskAssignmentRepository assignments,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyAssignments, IReadOnlyList<AgencyAssignmentDto>>
{
    public async Task<Result<IReadOnlyList<AgencyAssignmentDto>>> Handle(ListAgencyAssignments query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var found = (await tasks.ListByDateAsync(query.From, query.To, query.SchedulingDepartmentId, cancellationToken))
            .Where(task => !task.IsDeleted)
            .ToDictionary(task => task.Id);
        if (found.Count == 0)
        {
            return Result.Ok<IReadOnlyList<AgencyAssignmentDto>>([]);
        }

        var agency = (await assignments.ListByTasksAsync(found.Keys.ToList(), cancellationToken))
            .Where(assignment => !assignment.IsDeleted && assignment.ResourceKind is OrderResourceKinds.AgencyEmployee or OrderResourceKinds.AgencyVehicle)
            .ToList();
        if (agency.Count == 0)
        {
            return Result.Ok<IReadOnlyList<AgencyAssignmentDto>>([]);
        }

        var taskIds = agency.Select(assignment => assignment.TaskId).Distinct().ToList();
        var ordersById = (await orders.ListByIdsAsync(taskIds.Select(id => found[id].OrderId).Distinct().ToList(), cancellationToken))
            .ToDictionary(order => order.Id);
        var addressesByTask = (await addresses.ListByTasksAsync(taskIds, cancellationToken))
            .Where(address => !address.IsDeleted)
            .ToLookup(address => address.TaskId);

        IReadOnlyList<AgencyAssignmentDto> result = agency
            .Where(assignment => ordersById.ContainsKey(found[assignment.TaskId].OrderId))
            .Select(assignment =>
            {
                var task = found[assignment.TaskId];
                var order = ordersById[task.OrderId];
                return new AgencyAssignmentDto
                {
                    Assignment = assignment.ToDto(),
                    OrderId = order.Id.Value,
                    OrderNumber = order.Number,
                    OrderTitle = order.Title,
                    CustomerId = order.CustomerId,
                    TaskId = task.Id.Value,
                    TaskNumber = task.Number,
                    TaskName = task.Name,
                    TaskDateFrom = task.DateFrom,
                    TaskDateTo = task.DateTo,
                    SchedulingDepartmentId = task.SchedulingDepartmentId,
                    Addresses = addressesByTask[task.Id]
                        .OrderBy(address => address.SortOrder)
                        .Select(address => new AgencyTaskAddressDto(
                            address.SortOrder, address.Kind, address.Company, address.Name, address.FirstName,
                            address.Street, address.Zip, address.City, address.CountryId, address.Floor))
                        .ToList(),
                    TaskStatus = task.Status,
                    DossierId = order.DossierId,
                };
            })
            .OrderBy(entry => entry.TaskDateFrom)
            .ThenBy(entry => entry.OrderNumber)
            .ThenBy(entry => entry.TaskNumber)
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Verknüpft Zuteilungen von Agentur-Ressourcen mit einer Agentur-Bestellung oder löst sie (leer;
/// Original <c>intOrderTaskResourceGroupID</c>). Nur Arten 3 und 4.
/// </summary>
public sealed record LinkAssignmentsToAgencyOrder(IReadOnlyList<Guid> AssignmentIds, Guid? AgencyOrderId) : ICommand;

public sealed class LinkAssignmentsToAgencyOrderValidator : AbstractValidator<LinkAssignmentsToAgencyOrder>
{
    public LinkAssignmentsToAgencyOrderValidator()
    {
        RuleFor(command => command.AssignmentIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class LinkAssignmentsToAgencyOrderHandler(IOrderTaskAssignmentRepository assignments, ICurrentUser currentUser)
    : ICommandHandler<LinkAssignmentsToAgencyOrder>
{
    public async Task<Result> Handle(LinkAssignmentsToAgencyOrder command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var loaded = new List<OrderTaskAssignment>();
        foreach (var id in command.AssignmentIds.Distinct())
        {
            var assignment = await assignments.GetByIdAsync(OrderTaskAssignmentId.From(id), cancellationToken);
            if (assignment is null || assignment.IsDeleted)
            {
                return Result.Fail(OrderAssignmentSupport.AssignmentNotFound(id));
            }

            if (assignment.ResourceKind is not (OrderResourceKinds.AgencyEmployee or OrderResourceKinds.AgencyVehicle))
            {
                return Result.Fail(OrderTaskSupport.Rule(
                    "order.assignment.not_agency",
                    "Mit einer Agentur-Bestellung lassen sich nur Agenturmitarbeiter und Agenturfahrzeuge verknüpfen."));
            }

            loaded.Add(assignment);
        }

        foreach (var assignment in loaded.Where(entry => entry.AgencyOrderId != command.AgencyOrderId))
        {
            assignment.LinkAgencyOrder(command.AgencyOrderId);
            assignments.Update(assignment);
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Rückmeldung
// ---------------------------------------------------------------------------

/// <summary>
/// Die Etappe ist rückgemeldet: Etappe und Kopf auf mindestens 30 (Entwurf 3.9;
/// <c>usp_ORDE_SavePostOrder.sql:503</c>). Der Status steigt nur (<c>max</c>).
/// </summary>
public sealed record MarkTaskReported(Guid TaskId) : ICommand;

public sealed class MarkTaskReportedValidator : AbstractValidator<MarkTaskReported>
{
    public MarkTaskReportedValidator() => RuleFor(command => command.TaskId).NotEmpty();
}

public sealed class MarkTaskReportedHandler(IOrderEntryRepository orders, IOrderTaskRepository tasks, ICurrentUser currentUser)
    : ICommandHandler<MarkTaskReported>
{
    public async Task<Result> Handle(MarkTaskReported command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var task = await tasks.GetByIdAsync(OrderTaskId.From(command.TaskId), cancellationToken);
        if (task is null)
        {
            return Result.Fail(OrderTaskSupport.TaskNotFound(command.TaskId));
        }

        var order = await orders.GetByIdAsync(task.OrderId, cancellationToken);
        if (order is null)
        {
            return Result.Fail(OrderTaskSupport.OrderNotFound(task.OrderId.Value));
        }

        if (task.Status < OrderStatusRules.Reported)
        {
            task.RaiseStatus(OrderStatusRules.Reported);
            tasks.Update(task);
        }

        if (order.Status < OrderStatusRules.Reported)
        {
            order.RaiseStatus(OrderStatusRules.Reported);
            orders.Update(order);
        }

        return Result.Ok();
    }
}

/// <summary>Eine Position ist rückgemeldet: Status mindestens 30 (Entwurf 3.9; <c>usp_ORDE_SavePostOrderDetail</c> laut A06 3.5).</summary>
public sealed record MarkPositionReported(Guid PositionId) : ICommand;

public sealed class MarkPositionReportedValidator : AbstractValidator<MarkPositionReported>
{
    public MarkPositionReportedValidator() => RuleFor(command => command.PositionId).NotEmpty();
}

public sealed class MarkPositionReportedHandler(IOrderPositionRepository positions, ICurrentUser currentUser)
    : ICommandHandler<MarkPositionReported>
{
    public async Task<Result> Handle(MarkPositionReported command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var loaded = await OrderFollowUpSupport.LoadPositionsAsync(positions, [command.PositionId], cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var position = loaded.Value[0];
        if (position.Status < OrderStatusRules.Reported)
        {
            position.RaiseStatus(OrderStatusRules.Reported);
            positions.Update(position);
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Rechnung
// ---------------------------------------------------------------------------

/// <summary>
/// Positionen gehören zu einer Rechnung: Rechnungsbezug und Status 35, 40 oder 45; der Kopf ihrer
/// Aufträge steigt auf denselben Status, sinkt aber nie (<c>usp_INVO_SaveInvoice.sql:953</c>, Entwurf 3.9).
/// Eine Position, die bereits an einer anderen Rechnung hängt oder geschlossen ist (Status ab 35 ohne
/// Bezug zu dieser Rechnung), wird abgelehnt (<see cref="InvoicingRules.PositionTakenRule"/>); dann
/// ändert sich nichts (Entwurf Rechnung 6.4, R-73; berichtigt F-25: der Bezug wurde überschrieben).
/// </summary>
/// <remarks>
/// Ohne <see cref="SkipMissing"/> scheitert der Befehl an einer unbekannten oder gelöschten Position.
/// Die Nachmeldung einer abgeschlossenen Rechnung setzt <see cref="SkipMissing"/>: Eine im Auftrag
/// gelöschte Position (auch durch den Übertrag ins Mietkonto, R-66) wird übersprungen, statt dass
/// keine Position des Pakets nachgeführt wird.
/// </remarks>
public sealed record MarkInvoiced(IReadOnlyList<Guid> PositionIds, Guid InvoiceId, int Status) : ICommand
{
    /// <summary>Unbekannte und gelöschte Positionen überspringen statt den Befehl abzulehnen.</summary>
    public bool SkipMissing { get; init; }
}

public sealed class MarkInvoicedValidator : AbstractValidator<MarkInvoiced>
{
    public MarkInvoicedValidator()
    {
        RuleFor(command => command.PositionIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
        RuleFor(command => command.InvoiceId).NotEmpty();
        RuleFor(command => command.Status)
            .Must(status => status is OrderStatusRules.InvoiceCaptured or OrderStatusRules.InvoiceClosed or OrderStatusRules.InvoiceTransferred)
            .WithMessage("Der Status einer Rechnung ist 35, 40 oder 45.");
    }
}

public sealed class MarkInvoicedHandler(IOrderEntryRepository orders, IOrderPositionRepository positions, ICurrentUser currentUser)
    : ICommandHandler<MarkInvoiced>
{
    public async Task<Result> Handle(MarkInvoiced command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var loaded = command.SkipMissing
            ? Result.Ok(await LoadExistingAsync(command.PositionIds, cancellationToken))
            : await OrderFollowUpSupport.LoadPositionsAsync(positions, command.PositionIds, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var taken = loaded.Value.Count(position => !InvoicingRules.CanReserve(position, command.InvoiceId));
        if (taken > 0)
        {
            return Result.Fail(InvoicingRules.PositionTaken(taken));
        }

        try
        {
            foreach (var position in loaded.Value)
            {
                position.SetInvoice(command.InvoiceId, command.Status);
                positions.Update(position);
            }

            foreach (var order in await OrderFollowUpSupport.LoadOrdersAsync(orders, loaded.Value, cancellationToken))
            {
                if (order.Status < command.Status)
                {
                    order.RaiseStatus(command.Status);
                    orders.Update(order);
                }
            }

            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>Die vorhandenen, nicht gelöschten Positionen; fehlende werden übersprungen.</summary>
    private async Task<IReadOnlyList<OrderPosition>> LoadExistingAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var loaded = new List<OrderPosition>(ids.Count);
        foreach (var id in ids.Distinct())
        {
            if (await positions.GetByIdAsync(OrderPositionId.From(id), cancellationToken).ConfigureAwait(false) is { IsDeleted: false } position)
            {
                loaded.Add(position);
            }
        }

        return loaded;
    }
}

/// <summary>
/// Eine Rechnung wurde gelöscht: ihre Positionen verlieren den Rechnungsbezug und fallen auf 30 zurück,
/// ebenso der Kopf ihrer Aufträge, beides nur aus den Stufen der Rechnung (35 bis 45; Reg. A-067,
/// <c>usp_INVO_DeleteInvoice.sql:103-112</c>). Ohne Positionen dieser Rechnung geschieht nichts.
/// Die Rechnung selbst ruft <see cref="ReleaseInvoicePositions"/>: gleiche Wirkung auf die Positionen,
/// der Kopf aber nach R-73 (höchster Status der übrigen Positionen statt pauschal 30).
/// </summary>
public sealed record ResetInvoiced(Guid InvoiceId) : ICommand;

public sealed class ResetInvoicedValidator : AbstractValidator<ResetInvoiced>
{
    public ResetInvoicedValidator() => RuleFor(command => command.InvoiceId).NotEmpty();
}

public sealed class ResetInvoicedHandler(IOrderEntryRepository orders, IOrderPositionRepository positions, ICurrentUser currentUser)
    : ICommandHandler<ResetInvoiced>
{
    public async Task<Result> Handle(ResetInvoiced command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var invoiced = (await positions.ListByInvoiceAsync(command.InvoiceId, cancellationToken)).Where(position => !position.IsDeleted).ToList();
        foreach (var position in invoiced)
        {
            var status = OrderStatusRules.CanResetToReported(position.Status) ? OrderStatusRules.Reported : position.Status;
            position.SetInvoice(null, status);
            positions.Update(position);
        }

        foreach (var order in await OrderFollowUpSupport.LoadOrdersAsync(orders, invoiced, cancellationToken))
        {
            if (OrderStatusRules.CanResetToReported(order.Status))
            {
                order.ResetStatus(OrderStatusRules.Reported);
                orders.Update(order);
            }
        }

        return Result.Ok();
    }
}

/// <summary>
/// Dossier «als fakturiert markieren»: Positionen auf 99 (laut A06 11.1). Ohne
/// <paramref name="InvoiceId"/> bleibt der Rechnungsbezug, wie er ist. Mit <paramref name="InvoiceId"/>
/// (Entwurf Rechnung 6.4, W-9) erhalten nur die Positionen ohne zählenden Rechnungsbezug (Status bis
/// 34) den Status 99 und den Bezug zu dieser Rechnung (<c>usp_INVOv2_MarkeOrderAsInvoiced.sql:65-75</c>);
/// bereits verrechnete bleiben unberührt. Für ganze Etappen: <see cref="MarkTasksAsInvoiced"/>.
/// </summary>
public sealed record MarkPositionsAsInvoiced(IReadOnlyList<Guid> PositionIds, Guid? InvoiceId = null) : ICommand;

public sealed class MarkPositionsAsInvoicedValidator : AbstractValidator<MarkPositionsAsInvoiced>
{
    public MarkPositionsAsInvoicedValidator()
    {
        RuleFor(command => command.PositionIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
        RuleFor(command => command.InvoiceId).Must(id => id != Guid.Empty).WithMessage("Die Rechnung darf nicht leer sein; ohne Rechnung ist die Angabe wegzulassen.");
    }
}

public sealed class MarkPositionsAsInvoicedHandler(IOrderPositionRepository positions, ICurrentUser currentUser)
    : ICommandHandler<MarkPositionsAsInvoiced>
{
    public async Task<Result> Handle(MarkPositionsAsInvoiced command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var loaded = await OrderFollowUpSupport.LoadPositionsAsync(positions, command.PositionIds, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        if (command.InvoiceId is { } invoiceId)
        {
            foreach (var position in loaded.Value.Where(entry => entry.Status <= InvoicingRules.LastBillableStatus))
            {
                position.SetInvoice(invoiceId, OrderStatusRules.MarkedInvoiced);
                positions.Update(position);
            }

            return Result.Ok();
        }

        foreach (var position in loaded.Value.Where(entry => entry.Status != OrderStatusRules.MarkedInvoiced))
        {
            position.SetInvoice(position.InvoiceId, OrderStatusRules.MarkedInvoiced);
            positions.Update(position);
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Lager
// ---------------------------------------------------------------------------

/// <summary>Gelieferte Menge einer Position (Lager; Entwurf 6.3). Die Beträge rechnen mit der Menge, nicht mit der Liefermenge.</summary>
public sealed record SetDeliveredQuantity(Guid PositionId, decimal Quantity) : ICommand;

public sealed class SetDeliveredQuantityValidator : AbstractValidator<SetDeliveredQuantity>
{
    public SetDeliveredQuantityValidator()
    {
        RuleFor(command => command.PositionId).NotEmpty();
        RuleFor(command => command.Quantity).Must(OrderTaskRules.IsQuantity).WithMessage(OrderTaskRules.NumberMessage);
    }
}

public sealed class SetDeliveredQuantityHandler(IOrderPositionRepository positions, ICurrentUser currentUser)
    : ICommandHandler<SetDeliveredQuantity>
{
    public async Task<Result> Handle(SetDeliveredQuantity command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var loaded = await OrderFollowUpSupport.LoadPositionsAsync(positions, [command.PositionId], cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        try
        {
            loaded.Value[0].SetDeliveredQuantity(command.Quantity);
            positions.Update(loaded.Value[0]);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}
