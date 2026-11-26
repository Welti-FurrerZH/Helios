using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Integration.Tablet;

/// <summary>Feste Werte der Schnittstelle zum Tablet im Auftrag (Entwurf XOR 3.5, XR-01).</summary>
public static class TabletTaskRules
{
    /// <summary>Kleinster Status einer sendbaren Etappe (disponiert).</summary>
    public const int MinSendableStatus = OrderStatusRules.Dispatched;

    /// <summary>Grösster Status einer sendbaren Etappe.</summary>
    public const int MaxSendableStatus = OrderStatusRules.MarkedInvoiced;

    /// <summary>Übertragungsstatus 0: nicht markiert.</summary>
    public const int TransferNone = 0;

    /// <summary>Übertragungsstatus 1 «T»: zur Übertragung markiert.</summary>
    public const int TransferMarked = OrderTask.TransferStatusScheduled;

    /// <summary>Übertragungsstatus 5 «P»: Hindatei geschrieben.</summary>
    public const int TransferInPortal = 5;

    /// <summary>Übertragungsstatus 9 «G»: automatisch geschlossen.</summary>
    public const int TransferAutoClosed = 9;

    /// <summary>Übertragungsstatus 10 «X»: abgelehnt (bleibt in der Legende, niemand setzt ihn).</summary>
    public const int TransferRejected = 10;

    /// <summary>Übertragungsstatus 50 «A»: wird ausgeführt (bleibt in der Legende, niemand setzt ihn).</summary>
    public const int TransferRunning = 50;

    /// <summary>Übertragungsstatus 54 «F»: abgeschlossen, Rückdatei verbucht.</summary>
    public const int TransferFinished = 54;

    /// <summary>
    /// Arten der Artikelgruppe, deren Positionen <see cref="GetTabletTaskExports"/> liefert: 1 Verkauf,
    /// 2 Dienstleistung (Bedarf im Auftragstext), 3 Miete (mit Lagermiete; der Aufrufer lässt sie weg).
    /// </summary>
    public static readonly IReadOnlyList<int> ExportedGroupTypes = [1, ApplySchedulingHandler.ServiceGroupType, 3];

    /// <summary>Die Werte, die ein Übertragungsstatus annehmen kann.</summary>
    public static bool IsTransferStatus(int value) =>
        value is TransferNone or TransferMarked or TransferInPortal or TransferAutoClosed or TransferRejected or TransferRunning or TransferFinished;
}

// ---------------------------------------------------------------------------
// Auswahl: markierte Etappen (XR-01) und automatisch zu schliessende (XR-14)
// ---------------------------------------------------------------------------

/// <summary>
/// XR-01 ohne Etappe: die Ids der Etappen, die zur Übertragung markiert und sendbar sind (Auftrag und
/// Etappe nicht gelöscht, «In Disposition anzeigen», Status 25 bis 99, mindestens eine nicht gelöschte
/// Zuteilung, Übertragungsstatus 1), ohne Datumsgrenze; älteste zuerst, höchstens
/// <see cref="TabletOrderAccess.MaxSelectedTasks"/>. Ob das Dossier aktiv ist, prüft der Aufrufer
/// über das Modul Dossier (Vertrag: Module kennen einander nicht).
/// </summary>
public sealed record ListTabletMarkedTasks : IQuery<IReadOnlyList<Guid>>;

public sealed class ListTabletMarkedTasksHandler(IOrderTabletStore store, ICurrentUser currentUser)
    : IQueryHandler<ListTabletMarkedTasks, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(ListTabletMarkedTasks query, CancellationToken cancellationToken)
    {
        var access = TabletOrderAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var ids = await store.ListMarkedTaskIdsAsync(TabletOrderAccess.MaxSelectedTasks, cancellationToken);
        return Result.Ok(ids);
    }
}

/// <summary>
/// XR-14: die Ids der Etappen nach XR-01 (Übertragungsstatus 1) mit «Datum von» bis und mit
/// <paramref name="UpTo"/>; der Abendlauf setzt sie statt zu senden auf 9. Älteste zuerst, höchstens
/// <see cref="TabletOrderAccess.MaxSelectedTasks"/>; das Dossier prüft der Aufrufer.
/// </summary>
/// <param name="UpTo">Letzter Tag (heute minus <c>AutoCloseAfterMonths</c>, Schweizer Zeit).</param>
public sealed record ListTabletAutoCloseTasks(DateOnly UpTo) : IQuery<IReadOnlyList<Guid>>;

public sealed class ListTabletAutoCloseTasksValidator : AbstractValidator<ListTabletAutoCloseTasks>
{
    public ListTabletAutoCloseTasksValidator()
    {
        RuleFor(query => query.UpTo).NotEqual(default(DateOnly)).WithMessage("Der letzte Tag fehlt.");
    }
}

public sealed class ListTabletAutoCloseTasksHandler(IOrderTabletStore store, ICurrentUser currentUser)
    : IQueryHandler<ListTabletAutoCloseTasks, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(ListTabletAutoCloseTasks query, CancellationToken cancellationToken)
    {
        var access = TabletOrderAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var ids = await store.ListAutoCloseTaskIdsAsync(query.UpTo, TabletOrderAccess.MaxSelectedTasks, cancellationToken);
        return Result.Ok(ids);
    }
}

// ---------------------------------------------------------------------------
// Daten der Hindatei (GetTabletTaskExports)
// ---------------------------------------------------------------------------

/// <summary>
/// Je Etappe alles für <c>ORDER</c>, <c>NOTES</c> und <c>POSITION</c> der Hindatei (Entwurf XOR 6.2).
/// Unbekannte und gelöschte Etappen sowie Etappen gelöschter Aufträge fehlen; die Reihenfolge folgt
/// <paramref name="TaskIds"/>. Gelesen wird je Tabelle einmal (Vertrag K-2).
/// </summary>
/// <param name="TaskIds">Höchstens 200 Ids, keine leer; eine leere Liste liefert nichts.</param>
public sealed record GetTabletTaskExports(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<TabletTaskExportDto>>;

public sealed class GetTabletTaskExportsValidator : AbstractValidator<GetTabletTaskExports>
{
    public GetTabletTaskExportsValidator()
    {
        RuleFor(query => query.TaskIds).Must(TabletOrderAccess.AreTaskIds).WithMessage(TabletOrderAccess.TaskIdsMessage);
    }
}

public sealed class GetTabletTaskExportsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAddressRepository addresses,
    IOrderTaskAssignmentRepository assignments,
    IOrderPositionRepository positions,
    ICurrentUser currentUser)
    : IQueryHandler<GetTabletTaskExports, IReadOnlyList<TabletTaskExportDto>>
{
    public async Task<Result<IReadOnlyList<TabletTaskExportDto>>> Handle(GetTabletTaskExports query, CancellationToken cancellationToken)
    {
        var access = TabletOrderAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var wanted = query.TaskIds.Distinct().Select(OrderTaskId.From).ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<TabletTaskExportDto>>([]);
        }

        var found = (await tasks.ListByIdsAsync(wanted, cancellationToken))
            .Where(task => !task.IsDeleted)
            .ToDictionary(task => task.Id);
        if (found.Count == 0)
        {
            return Result.Ok<IReadOnlyList<TabletTaskExportDto>>([]);
        }

        var taskIds = found.Keys.ToList();
        var ordersById = (await orders.ListByIdsAsync(found.Values.Select(task => task.OrderId).Distinct().ToList(), cancellationToken))
            .Where(order => !order.IsDeleted)
            .ToDictionary(order => order.Id);

        // «Kopie von»: der Kunde des Auftrags des auftraggebenden Bereichs (Debitor-Nr. im Auftraggeber).
        var sourceIds = ordersById.Values
            .Where(order => order.SourceOrderId is not null)
            .Select(order => order.SourceOrderId!.Value)
            .Distinct()
            .ToList();
        var sourcesById = sourceIds.Count == 0
            ? new Dictionary<OrderEntryId, OrderEntry>()
            : (await orders.ListByIdsAsync(sourceIds, cancellationToken)).ToDictionary(order => order.Id);

        var addressesByTask = (await addresses.ListByTasksAsync(taskIds, cancellationToken))
            .Where(address => !address.IsDeleted)
            .ToLookup(address => address.TaskId);
        var assignmentsByTask = (await assignments.ListByTasksAsync(taskIds, cancellationToken))
            .Where(assignment => !assignment.IsDeleted)
            .ToLookup(assignment => assignment.TaskId);

        // Verkauf und Miete für die Artikelzeilen der Hindatei, Dienstleistung für den Bedarf im
        // Auftragstext (Entwurf 4.5); je Art eine gebündelte Abfrage über den Index der Etappe.
        var taskPositions = new List<OrderPosition>();
        foreach (var groupType in TabletTaskRules.ExportedGroupTypes)
        {
            taskPositions.AddRange((await positions.ListByTasksAsync(taskIds, groupType, cancellationToken))
                .Where(position => !position.IsDeleted && position.GroupTypeNumber == groupType));
        }

        var positionsByTask = taskPositions
            .OrderBy(position => position.Sequence)
            .ToLookup(position => position.TaskId);

        IReadOnlyList<TabletTaskExportDto> result = wanted
            .Where(id => found.ContainsKey(id) && ordersById.ContainsKey(found[id].OrderId))
            .Select(id =>
            {
                var task = found[id];
                var order = ordersById[task.OrderId];
                var source = order.SourceOrderId is { } sourceId && sourcesById.TryGetValue(sourceId, out var entry) ? entry : null;
                return TabletTaskMapping.ToExport(task, order, source, addressesByTask[id], assignmentsByTask[id], positionsByTask[id]);
            })
            .ToList();
        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Etappe zu ORDER_ID (FindTabletTask)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Etappe zu Auftrags- und Etappennummer im Mandanten (XR-18; berichtigt XF-17: das Original
/// sucht ohne Firma und nimmt den ersten Treffer), mit ihren Zuteilungen, Positionen und Ist-Zeilen;
/// <c>null</c>, wenn es sie nicht oder nur gelöscht gibt. Auftragsnummer und Etappennummer sind je
/// Mandant bzw. Auftrag eindeutig (Index), es gibt also höchstens einen Treffer.
/// </summary>
/// <param name="OrderNumber">Auftragsnummer ohne Bindestrich (z. B. 30000001).</param>
/// <param name="TaskNumber">Nummer der Etappe im Auftrag.</param>
public sealed record FindTabletTask(int OrderNumber, int TaskNumber) : IQuery<TabletTaskStateDto?>;

public sealed class FindTabletTaskValidator : AbstractValidator<FindTabletTask>
{
    public FindTabletTaskValidator()
    {
        RuleFor(query => query.OrderNumber).GreaterThan(0).WithMessage("Die Auftragsnummer fehlt.");
        RuleFor(query => query.TaskNumber).GreaterThan(0).WithMessage("Die Etappennummer fehlt.");
    }
}

public sealed class FindTabletTaskHandler(
    IOrderFeedbackReader reader,
    IOrderTaskRepository tasks,
    IOrderTaskAssignmentRepository assignments,
    IOrderPositionRepository positions,
    IOrderTaskReportRepository reports,
    ICurrentUser currentUser)
    : IQueryHandler<FindTabletTask, TabletTaskStateDto?>
{
    public async Task<Result<TabletTaskStateDto?>> Handle(FindTabletTask query, CancellationToken cancellationToken)
    {
        var access = TabletOrderAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        // Index (Mandant, Nummer) des Auftrags, dann (Auftrag, Nummer) der Etappe.
        var order = await reader.FindOrderByNumberAsync(query.OrderNumber, cancellationToken);
        if (order is null || order.IsDeleted)
        {
            return Result.Ok<TabletTaskStateDto?>(null);
        }

        var task = (await tasks.ListByOrderAsync(order.Id, cancellationToken))
            .SingleOrDefault(candidate => !candidate.IsDeleted && candidate.Number == query.TaskNumber);
        if (task is null)
        {
            return Result.Ok<TabletTaskStateDto?>(null);
        }

        var taskAssignments = (await assignments.ListByTaskAsync(task.Id, cancellationToken)).Where(assignment => !assignment.IsDeleted);
        var taskPositions = (await positions.ListByTaskAsync(task.Id, cancellationToken)).Where(position => !position.IsDeleted);
        var report = await reports.FindByTaskAsync(task.Id, cancellationToken);
        if (report is { IsDeleted: true })
        {
            report = null;
        }

        return Result.Ok<TabletTaskStateDto?>(new TabletTaskStateDto
        {
            TaskId = task.Id.Value,
            OrderId = order.Id.Value,
            OrderNumber = order.Number,
            TaskNumber = task.Number,
            TaskStatus = task.Status,
            TransferStatus = task.TransferStatus,
            DateFrom = task.DateFrom,
            DateTo = task.DateTo,
            CustomerId = order.CustomerId,
            CustomerAddressId = order.CustomerAddressId,
            DossierId = order.DossierId,
            IsReportable = FeedbackStatusWindow.IsReportable(task.Status),
            IsReportLocked = report?.IsLocked ?? false,
            ReportId = report?.Id.Value,
            Assignments = taskAssignments
                .OrderBy(assignment => assignment.DateFrom)
                .ThenBy(assignment => assignment.Id.Value)
                .Select(assignment => new TabletStateAssignmentDto(
                    assignment.Id.Value,
                    assignment.LegacyId,
                    assignment.ResourceKind,
                    assignment.ResourceId,
                    assignment.FunctionId,
                    assignment.IsLeader,
                    assignment.DateFrom,
                    assignment.DateTo))
                .ToList(),
            Positions = taskPositions
                .OrderBy(position => position.Sequence)
                .Select(position => new TabletStatePositionDto(
                    position.Id.Value,
                    position.LegacyId,
                    position.ItemId,
                    position.GroupTypeNumber,
                    position.IsWarehouseRent,
                    position.Quantity,
                    position.DeliveredQuantity,
                    OrderRecalculation.IsInvoiced(position)))
                .ToList(),
            ReportRows = (report?.Resources ?? [])
                .Where(row => !row.IsDeleted)
                .OrderBy(row => row.DateFrom)
                .ThenBy(row => row.Id.Value)
                .Select(row => new TabletStateReportRowDto(
                    row.Id.Value,
                    row.AssignmentId?.Value,
                    row.ResourceKind,
                    row.ResourceId,
                    row.DateFrom,
                    row.HoursWorked,
                    row.Kilometres,
                    row.BreakHours,
                    row.Origin,
                    row.IsLocked))
                .ToList(),
        });
    }
}

/// <summary>Abbildung der Etappe auf <see cref="TabletTaskExportDto"/>.</summary>
internal static class TabletTaskMapping
{
    public static TabletTaskExportDto ToExport(
        OrderTask task,
        OrderEntry order,
        OrderEntry? source,
        IEnumerable<OrderTaskAddress> taskAddresses,
        IEnumerable<OrderTaskAssignment> taskAssignments,
        IEnumerable<OrderPosition> taskPositions) => new()
        {
            TaskId = task.Id.Value,
            OrderId = order.Id.Value,
            OrderNumber = order.Number,
            TaskNumber = task.Number,
            TaskLegacyId = task.LegacyId,
            OrderStatus = order.Status,
            TaskStatus = task.Status,
            TransferStatus = task.TransferStatus,
            ShowInScheduling = task.ShowInScheduling,
            IsOpportunitySlip = task.IsOpportunitySlip,
            IsOption = task.IsOption,
            TaskName = task.Name,
            DateFrom = task.DateFrom,
            DateTo = task.DateTo,
            DepotTimeFrom = task.DepotTimeFrom,
            DepotTimeTo = task.DepotTimeTo,
            CustomerTimeFrom = task.CustomerTimeFrom,
            CustomerTimeTo = task.CustomerTimeTo,
            BreakHours = task.BreakHours,
            DateTimeText = task.DateTimeText,
            Description = task.Description,
            Freight = task.Freight,
            Volume = task.Volume,
            DispoRemarks = task.DispoRemarks,
            HeavyItems = task.HeavyItems,
            AuxiliaryMaterial = task.AuxiliaryMaterial,
            Assembly = task.Assembly,
            Packing = task.Packing,
            Instructions = task.Instructions,
            SchedulingDepartmentId = task.SchedulingDepartmentId,
            OrderTitle = order.Title,
            OrderLanguage = order.Language,
            DepartmentId = order.DepartmentId,
            DossierId = order.DossierId,
            CustomerId = order.CustomerId,
            CustomerAddressId = order.CustomerAddressId,
            AccountAddressId = order.AccountAddressId,
            SourceOrderCustomerId = source?.CustomerId,
            ResponsibleUserId = order.ResponsibleUserId,
            ExternalUserId = order.ExternalUserId,
            CustomerReference = order.CustomerReference,
            Contact = order.Contact1,
            ContactPhone = order.Phone1,
            ContactMobile = order.Mobile,
            ContactEmail = order.Email,
            OrderVolume = order.Volume,
            Addresses = taskAddresses
                .OrderBy(address => address.SortOrder)
                .Select(address => new TabletTaskAddressDto(
                    address.SortOrder,
                    address.Kind,
                    address.Company,
                    address.Name,
                    address.FirstName,
                    address.Street,
                    address.AddressLine2,
                    address.Zip,
                    address.City,
                    address.CountryId,
                    address.Floor,
                    address.Distance,
                    address.Elevator,
                    address.Remarks,
                    address.Phone1,
                    address.Phone2,
                    address.Mobile))
                .ToList(),
            Assignments = taskAssignments
                .OrderBy(assignment => assignment.DateFrom)
                .ThenBy(assignment => assignment.Id.Value)
                .Select(assignment => new TabletAssignmentDto(
                    assignment.Id.Value,
                    assignment.LegacyId,
                    assignment.ResourceKind,
                    assignment.ResourceId,
                    assignment.FunctionId,
                    assignment.IsLeader,
                    assignment.IsScheduled,
                    assignment.IsWish,
                    assignment.DateFrom,
                    assignment.DateTo,
                    assignment.DepotTimeFrom,
                    assignment.DepotTimeTo,
                    assignment.CustomerTimeFrom,
                    assignment.CustomerTimeTo))
                .ToList(),
            Positions = taskPositions
                .Select(position => new TabletPositionDto(
                    position.Id.Value,
                    position.LegacyId,
                    position.Sequence,
                    position.ItemId,
                    position.ItemNumber,
                    position.ItemName,
                    position.UnitNumber,
                    position.GroupTypeNumber,
                    position.IsWarehouseRent,
                    position.Quantity,
                    position.Factor,
                    position.DeliveredQuantity))
                .ToList(),
        };
}
