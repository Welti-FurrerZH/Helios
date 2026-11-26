using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Integration.Board;

// Angebote des Auftrags an die Tafel der Disposition (Entwurf Disposition 6.2 und 8.3): die Liste
// der Etappen ohne Zeit (G-3) und die Einzelheiten zu Etappen (G-2). Ohne Route, nur über ISender
// (Adapter der Disposition); verlangen deshalb nur eine Anmeldung (Vertrag M-9). Keine Beträge und
// keine fremden Namen (Vertrag 2.1).

/// <summary>Grenzen der Abfragen für die Tafel.</summary>
public static class SchedulingBoardLimits
{
    /// <summary>Grösste Zahl Etappen je Aufruf von <see cref="GetSchedulingTaskDetails"/> (Vertrag K-6).</summary>
    public const int MaxTaskIds = 200;

    /// <summary>Grösste Grenze von <see cref="ListUntimedSchedulableTasks"/>.</summary>
    public const int MaxUntimedLimit = 5000;

    public const string TaskIdsMessage = "Es sind höchstens 200 Ids erlaubt, keine davon leer.";
    public const string UntimedLimitMessage = "Die Grenze liegt zwischen 1 und 5000 Zeilen.";
}

// ---------------------------------------------------------------------------
// Etappen ohne Zeit (G-3)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Etappen ohne Zeit für die Liste «Überlappender Auftrag» der Tafel (Entwurf Disposition R-03;
/// Original <c>usp_ORDE_Scheduling</c>, <c>tblSchedulingOrderOverlap</c>): «In Disposition
/// anzeigen», «Datum von» ≤ <paramref name="UpTo"/> ohne untere Grenze, Status unter 25, weder
/// Depot- noch Kundenzeit; älteste zuerst. Geliefert werden höchstens <paramref name="Limit"/> + 1
/// Zeilen: Die überzählige Zeile zeigt dem Aufrufer, dass es mehr gibt.
/// </summary>
/// <param name="UpTo">Letzter Tag («Datum von» bis und mit diesem Tag).</param>
/// <param name="SchedulingDepartmentId">Nur dieser Dispositionsbereich, sonst alle.</param>
/// <param name="Limit">Grenze der Liste, 1 bis 5000.</param>
public sealed record ListUntimedSchedulableTasks(DateOnly UpTo, Guid? SchedulingDepartmentId, int Limit) : IQuery<IReadOnlyList<SchedulableTaskDto>>;

public sealed class ListUntimedSchedulableTasksValidator : AbstractValidator<ListUntimedSchedulableTasks>
{
    public ListUntimedSchedulableTasksValidator()
    {
        RuleFor(query => query.UpTo).NotEqual(default(DateOnly)).WithMessage(OrderTaskRules.DateRequiredMessage);
        RuleFor(query => query.Limit)
            .InclusiveBetween(1, SchedulingBoardLimits.MaxUntimedLimit)
            .WithMessage(SchedulingBoardLimits.UntimedLimitMessage);
    }
}

public sealed class ListUntimedSchedulableTasksHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    ICurrentUser currentUser)
    : IQueryHandler<ListUntimedSchedulableTasks, IReadOnlyList<SchedulableTaskDto>>
{
    public async Task<Result<IReadOnlyList<SchedulableTaskDto>>> Handle(ListUntimedSchedulableTasks query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Die Datenbank filtert und begrenzt (Limit + 1); hier wird nichts nachgefiltert, was die
        // Zahl der Zeilen verfälschen könnte, ausser der Löschmarke verfolgter Zeilen.
        var found = (await tasks.ListUntimedAsync(query.UpTo, query.SchedulingDepartmentId, query.Limit + 1, cancellationToken))
            .Where(task => !task.IsDeleted)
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
            .Select(task => SchedulingBoardMapping.ToSchedulable(task, ordersById[task.OrderId], requirementsByTask[task.Id], assignmentsByTask[task.Id]))
            .ToList();
        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Einzelheiten zu Etappen (G-2)
// ---------------------------------------------------------------------------

/// <summary>Eine Lade- oder Abladeadresse der Etappe in der Sicht der Tafel.</summary>
/// <param name="SortOrder">Reihenfolge in der Etappe.</param>
/// <param name="Kind">Art: 0 offen, 1 Ladeadresse, 2 Abladeadresse.</param>
/// <param name="Company">Firma.</param>
/// <param name="Name">Name.</param>
/// <param name="FirstName">Vorname.</param>
/// <param name="Street">Strasse.</param>
/// <param name="Zip">Postleitzahl.</param>
/// <param name="City">Ort.</param>
/// <param name="CountryId">Land (Id der Systemverwaltung) oder leer.</param>
/// <param name="Floor">Stockwerk.</param>
public sealed record SchedulingTaskAddressDto(
    int SortOrder,
    int Kind,
    string Company,
    string Name,
    string FirstName,
    string Street,
    string Zip,
    string City,
    Guid? CountryId,
    string Floor);

/// <summary>
/// Eine Dienstleistungs-Position der Etappe (Art der Artikelgruppe 2): Aus Funktion und
/// Fahrzeugtyp ihres Artikels und ihrer Menge bildet die Disposition den Bedarf (Entwurf
/// Disposition R-08; Original <c>usp_ORDE_Scheduling</c>).
/// </summary>
/// <param name="ItemId">Der Artikel (Modul Artikel).</param>
/// <param name="Quantity">Menge der Position.</param>
public sealed record SchedulingServicePositionDto(Guid ItemId, decimal Quantity);

/// <summary>
/// Einzelheiten einer Etappe für Zeilenkopf, Detailspalte, Bedarf und Listen der Tafel (Entwurf
/// Disposition 8.3). Ergänzt <see cref="SchedulableTaskDto"/>; Namen von Kunde, Empfänger und
/// Dossier holt die Disposition über ihre eigenen Ports.
/// </summary>
public sealed record SchedulingTaskDetailDto
{
    public required Guid TaskId { get; init; }
    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required int TaskNumber { get; init; }
    public required string TaskName { get; init; }

    /// <summary>Adresse des Auftrags (Empfänger; <c>CustomerAddressId</c> des Kopfs) oder leer.</summary>
    public Guid? OrderAddressId { get; init; }

    /// <summary>Referenz des Kunden aus dem Kopf.</summary>
    public required string CustomerReference { get; init; }

    /// <summary>«Kopie von»: Auftrag des auftraggebenden Bereichs (<c>SourceOrderId</c> des Kopfs).</summary>
    public Guid? SourceOrderId { get; init; }

    /// <summary>Nummer des Auftrags aus <see cref="SourceOrderId"/>; leer, wenn es ihn nicht (mehr) gibt.</summary>
    public int? SourceOrderNumber { get; init; }

    /// <summary>Dossier des Auftrags aus <see cref="SourceOrderId"/>.</summary>
    public Guid? SourceDossierId { get; init; }

    public required string DateTimeText { get; init; }
    public required string Volume { get; init; }
    public required string HeavyItems { get; init; }
    public required string AuxiliaryMaterial { get; init; }
    public required string Assembly { get; init; }
    public required string Packing { get; init; }
    public required string Instructions { get; init; }

    /// <summary>Lade- und Abladeadressen in ihrer Reihenfolge.</summary>
    public required IReadOnlyList<SchedulingTaskAddressDto> Addresses { get; init; }

    /// <summary>Nicht gelöschte Positionen der Art «Dienstleistung» in der Reihenfolge der Erfassung.</summary>
    public required IReadOnlyList<SchedulingServicePositionDto> ServicePositions { get; init; }
}

/// <summary>
/// Einzelheiten zu höchstens 200 Etappen in einem Aufruf (Vertrag K-6); unbekannte oder gelöschte
/// Etappen fehlen im Ergebnis. Die Reihenfolge folgt <paramref name="TaskIds"/>.
/// </summary>
/// <param name="TaskIds">Ids der Etappen, höchstens 200, keine leer; eine leere Liste liefert nichts.</param>
public sealed record GetSchedulingTaskDetails(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<SchedulingTaskDetailDto>>;

public sealed class GetSchedulingTaskDetailsValidator : AbstractValidator<GetSchedulingTaskDetails>
{
    public GetSchedulingTaskDetailsValidator()
    {
        RuleFor(query => query.TaskIds)
            .Must(ids => ids is { Count: <= SchedulingBoardLimits.MaxTaskIds } && ids.All(id => id != Guid.Empty))
            .WithMessage(SchedulingBoardLimits.TaskIdsMessage);
    }
}

public sealed class GetSchedulingTaskDetailsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAddressRepository addresses,
    IOrderPositionRepository positions,
    ICurrentUser currentUser)
    : IQueryHandler<GetSchedulingTaskDetails, IReadOnlyList<SchedulingTaskDetailDto>>
{
    public async Task<Result<IReadOnlyList<SchedulingTaskDetailDto>>> Handle(GetSchedulingTaskDetails query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var wanted = query.TaskIds.Distinct().Select(OrderTaskId.From).ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<SchedulingTaskDetailDto>>([]);
        }

        var found = (await tasks.ListByIdsAsync(wanted, cancellationToken))
            .Where(task => !task.IsDeleted)
            .ToDictionary(task => task.Id);
        if (found.Count == 0)
        {
            return Result.Ok<IReadOnlyList<SchedulingTaskDetailDto>>([]);
        }

        var taskIds = found.Keys.ToList();
        var ordersById = (await orders.ListByIdsAsync(found.Values.Select(task => task.OrderId).Distinct().ToList(), cancellationToken))
            .ToDictionary(order => order.Id);

        // «Kopie von»: die Aufträge der auftraggebenden Bereiche in einer zweiten gebündelten Abfrage.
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
        var servicesByTask = (await positions.ListByTasksAsync(taskIds, ApplySchedulingHandler.ServiceGroupType, cancellationToken))
            .Where(position => !position.IsDeleted && position.GroupTypeNumber == ApplySchedulingHandler.ServiceGroupType)
            .ToLookup(position => position.TaskId);

        IReadOnlyList<SchedulingTaskDetailDto> result = wanted
            .Where(id => found.ContainsKey(id) && ordersById.ContainsKey(found[id].OrderId))
            .Select(id =>
            {
                var task = found[id];
                var order = ordersById[task.OrderId];
                var source = order.SourceOrderId is { } sourceId && sourcesById.TryGetValue(sourceId, out var entry) ? entry : null;
                return new SchedulingTaskDetailDto
                {
                    TaskId = task.Id.Value,
                    OrderId = order.Id.Value,
                    OrderNumber = order.Number,
                    TaskNumber = task.Number,
                    TaskName = task.Name,
                    OrderAddressId = order.CustomerAddressId,
                    CustomerReference = order.CustomerReference,
                    SourceOrderId = order.SourceOrderId?.Value,
                    SourceOrderNumber = source?.Number,
                    SourceDossierId = source?.DossierId,
                    DateTimeText = task.DateTimeText,
                    Volume = task.Volume,
                    HeavyItems = task.HeavyItems,
                    AuxiliaryMaterial = task.AuxiliaryMaterial,
                    Assembly = task.Assembly,
                    Packing = task.Packing,
                    Instructions = task.Instructions,
                    Addresses = addressesByTask[task.Id]
                        .OrderBy(address => address.SortOrder)
                        .Select(address => new SchedulingTaskAddressDto(
                            address.SortOrder, address.Kind, address.Company, address.Name, address.FirstName,
                            address.Street, address.Zip, address.City, address.CountryId, address.Floor))
                        .ToList(),
                    ServicePositions = servicesByTask[task.Id]
                        .OrderBy(position => position.Sequence)
                        .Select(position => new SchedulingServicePositionDto(position.ItemId, position.Quantity))
                        .ToList(),
                };
            })
            .ToList();
        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Etappen nach Ids (Stand einer Etappe vor dem Speichern der Tafel)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Etappen mit diesen Ids in der Sicht der Disposition, gleich wie <see cref="ListSchedulableTasks"/>
/// (mit Bedarf und Zuteilungen), aber ohne Zeitraum: Die Tafel liest damit den heutigen Stand einer
/// Etappe, bevor sie speichert (Bereich, Status, Datum, Zuteilungen), auch wenn die Etappe gerade auf
/// einen anderen Tag verschoben wird. Unbekannte und gelöschte Etappen fehlen; auch Etappen ohne «In
/// Disposition anzeigen» kommen mit (der Aufrufer entscheidet). Reihenfolge wie
/// <paramref name="TaskIds"/>.
/// </summary>
/// <param name="TaskIds">Ids der Etappen, höchstens 200, keine leer; eine leere Liste liefert nichts.</param>
public sealed record ListSchedulableTasksByIds(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<SchedulableTaskDto>>;

public sealed class ListSchedulableTasksByIdsValidator : AbstractValidator<ListSchedulableTasksByIds>
{
    public ListSchedulableTasksByIdsValidator()
    {
        RuleFor(query => query.TaskIds)
            .Must(ids => ids is { Count: <= SchedulingBoardLimits.MaxTaskIds } && ids.All(id => id != Guid.Empty))
            .WithMessage(SchedulingBoardLimits.TaskIdsMessage);
    }
}

public sealed class ListSchedulableTasksByIdsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    ICurrentUser currentUser)
    : IQueryHandler<ListSchedulableTasksByIds, IReadOnlyList<SchedulableTaskDto>>
{
    public async Task<Result<IReadOnlyList<SchedulableTaskDto>>> Handle(ListSchedulableTasksByIds query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var wanted = query.TaskIds.Distinct().Select(OrderTaskId.From).ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<SchedulableTaskDto>>([]);
        }

        var found = (await tasks.ListByIdsAsync(wanted, cancellationToken))
            .Where(task => !task.IsDeleted)
            .ToDictionary(task => task.Id);
        if (found.Count == 0)
        {
            return Result.Ok<IReadOnlyList<SchedulableTaskDto>>([]);
        }

        var taskIds = found.Keys.ToList();
        var ordersById = (await orders.ListByIdsAsync(found.Values.Select(task => task.OrderId).Distinct().ToList(), cancellationToken))
            .ToDictionary(order => order.Id);
        var requirementsByTask = (await requirements.ListByTasksAsync(taskIds, cancellationToken))
            .Where(requirement => !requirement.IsDeleted)
            .ToLookup(requirement => requirement.TaskId);
        var assignmentsByTask = (await assignments.ListByTasksAsync(taskIds, cancellationToken))
            .Where(assignment => !assignment.IsDeleted)
            .ToLookup(assignment => assignment.TaskId);

        IReadOnlyList<SchedulableTaskDto> result = wanted
            .Where(id => found.ContainsKey(id) && ordersById.ContainsKey(found[id].OrderId))
            .Select(id => SchedulingBoardMapping.ToSchedulable(found[id], ordersById[found[id].OrderId], requirementsByTask[id], assignmentsByTask[id]))
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>Abbildung der Etappe auf <see cref="SchedulableTaskDto"/>, gleich wie <see cref="ListSchedulableTasksHandler"/>.</summary>
internal static class SchedulingBoardMapping
{
    public static SchedulableTaskDto ToSchedulable(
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
