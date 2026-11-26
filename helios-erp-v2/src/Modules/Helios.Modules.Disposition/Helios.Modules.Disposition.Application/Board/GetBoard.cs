using FluentResults;
using FluentValidation;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.Board;

/// <summary>
/// Lesemodell der Tafel (Entwurf Disposition 3.3, 5.1; Original <c>usp_ORDE_Scheduling</c>): die
/// Etappen eines Dispositionsbereichs für einen Tag oder eine Woche mit Bedarf und Zuteilungen, die
/// Etappen ohne Zeit, die Ressourcen mit Ausfällen und «Einsatz in Auftrag». Kein Schreibvorgang
/// (das Original schreibt bei jedem Laden Protokollzeilen).
/// </summary>
/// <remarks>
/// Recht <c>disposition.board.view</c>; einen fremden Bereich sieht nur ein Administrator (R-09).
/// Jede Abfrage läuft gebündelt über die Ports (Vertrag K-2): je Antwort ein Aufruf für die Etappen
/// des Zeitraums, einer für die Liste ohne Zeit (begrenzt), einer für die Einzelheiten, je einer für
/// Kunden, Adressen, Dossiers und Artikel.
/// </remarks>
/// <param name="Date">Der Tag bzw. der erste Tag der Woche.</param>
/// <param name="DepartmentId">Der Dispositionsbereich.</param>
/// <param name="Days">1 (Tagesansicht) oder 7 (Wochenansicht).</param>
public sealed record GetBoard(DateOnly Date, Guid DepartmentId, int Days = 1) : IQuery<BoardDto>;

public sealed class GetBoardValidator : AbstractValidator<GetBoard>
{
    public GetBoardValidator()
    {
        RuleFor(query => query.Date).NotEqual(default(DateOnly)).WithMessage(BoardRules.DateRequiredMessage);
        RuleFor(query => query.DepartmentId).NotEmpty().WithMessage("Bitte einen Bereich wählen.");
        RuleFor(query => query.Days).Must(days => days is 1 or 7).WithMessage("Die Tafel zeigt einen Tag oder eine Woche (1 oder 7 Tage).");
    }
}

public sealed class GetBoardHandler(
    IDispositionOrderGateway orders,
    IDispositionResourceDirectory resources,
    IDispositionItemFunctions itemFunctions,
    IDispositionNames names,
    DispositionOptions options,
    ICurrentUser currentUser)
    : IQueryHandler<GetBoard, BoardDto>
{
    /// <summary>Art der Funktion «Fahrzeugtyp» (Typ 1051).</summary>
    public const int VehicleTypeKind = 4;

    /// <summary>Art der Etappenadresse «Abladeadresse».</summary>
    public const int UnloadingAddressKind = 2;

    public async Task<Result<BoardDto>> Handle(GetBoard query, CancellationToken cancellationToken)
    {
        var permission = DispositionPermissions.EnsurePermission(currentUser, DispositionPermissions.BoardView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var userDepartment = await BoardAccess.UserDepartmentAsync(names, currentUser, cancellationToken);
        var allowed = BoardAccess.EnsureDepartment(names, currentUser, query.DepartmentId, userDepartment);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var from = query.Date;
        var to = from.AddDays(query.Days - 1);
        var partnerIds = options.PartnerDepartmentIds(query.DepartmentId, await names.GetDepartmentsAsync(cancellationToken));
        List<Guid> departmentIds = [query.DepartmentId, .. partnerIds];

        // ---- Etappen (R-01 bis R-03) ----------------------------------------------------------
        var listed = await orders.ListTasksAsync(from, to, query.DepartmentId, cancellationToken);
        if (listed.IsFailed)
        {
            return Result.Fail<BoardDto>(listed.Errors);
        }

        var limit = Math.Clamp(options.UntimedLimit, 1, DispositionOptions.UntimedLimitMax);
        var untimedListed = await orders.ListUntimedTasksAsync(to, query.DepartmentId, limit, cancellationToken);
        if (untimedListed.IsFailed)
        {
            return Result.Fail<BoardDto>(untimedListed.Errors);
        }

        var truncated = untimedListed.Value.Count > limit;
        var dossierIds = listed.Value.Concat(untimedListed.Value).Where(task => task.DossierId is not null).Select(task => task.DossierId!.Value).Distinct().ToList();
        var dossiers = dossierIds.Count == 0
            ? new Dictionary<Guid, DispoDossier>()
            : ToDictionary(await names.GetDossiersAsync(dossierIds, cancellationToken), dossier => dossier.Id);

        // Ohne Angabe zu einem Dossier gilt die Etappe als «Dossier aktiv» (G-7).
        bool DossierActive(DispoTask task) => task.DossierId is not { } id || !dossiers.TryGetValue(id, out var dossier) || dossier.IsActive;

        var untimed = untimedListed.Value.Take(limit).Where(DossierActive).ToList();
        var untimedIds = untimed.Select(task => task.TaskId).ToHashSet();
        var timed = listed.Value
            .Where(task => HasTime(task) && !untimedIds.Contains(task.TaskId) && DossierActive(task))
            .ToList();

        var taskIds = timed.Select(task => task.TaskId).Concat(untimedIds).Distinct().ToList();
        var details = new Dictionary<Guid, DispoTaskDetail>();
        if (taskIds.Count > 0)
        {
            var read = await orders.GetTaskDetailsAsync(taskIds, cancellationToken);
            if (read.IsFailed)
            {
                return Result.Fail<BoardDto>(read.Errors);
            }

            details = ToDictionary(read.Value, detail => detail.TaskId);
        }

        // ---- Ressourcen (2.2, R-05, R-27) ------------------------------------------------------
        var functions = ToDictionary(await resources.ListFunctionsAsync(cancellationToken), function => function.Id);
        var staff = await resources.ListStaffAsync(departmentIds, cancellationToken);
        var vehicles = await resources.ListVehiclesAsync(departmentIds, cancellationToken);
        var agency = await resources.ListAgencyResourcesAsync(query.DepartmentId, from, to, cancellationToken);

        var resourceNames = new Dictionary<(int Kind, Guid Id), string>();
        foreach (var entry in staff)
        {
            resourceNames[(DispoResourceKinds.Employee, entry.Id)] = entry.DisplayName;
        }

        foreach (var entry in vehicles)
        {
            resourceNames[(DispoResourceKinds.Vehicle, entry.Id)] = entry.DisplayName;
        }

        foreach (var entry in agency)
        {
            resourceNames[(entry.ResourceKind, entry.Id)] = entry.Name;
        }

        await AddForeignNamesAsync(timed.Concat(untimed), resourceNames, cancellationToken);

        var assignedOnBoard = timed
            .SelectMany(task => task.Assignments)
            .ToLookup(BoardMapping.KeyOf, assignment => assignment.IsBroken);
        var rows = BuildResources(query.DepartmentId, partnerIds, staff, vehicles, agency, functions, assignedOnBoard);
        var rowKeys = rows.Select(row => (row.ResourceKind, row.ResourceId)).ToHashSet();

        var absences = (await resources.ListAbsencesAsync(from, to, cancellationToken))
            .Where(absence => rowKeys.Contains((absence.ResourceKind, absence.ResourceId)))
            .Select(absence => new BoardAbsenceDto(absence.ResourceKind, absence.ResourceId, absence.Date, absence.TimeFrom, absence.TimeTo, absence.LeaveType))
            .ToList();

        // ---- «Einsatz in Auftrag» (R-23) -------------------------------------------------------
        var busy = await orders.ListBusyAsync(from, to, cancellationToken);
        if (busy.IsFailed)
        {
            return Result.Fail<BoardDto>(busy.Errors);
        }

        var timedIds = timed.Select(task => task.TaskId).ToHashSet();
        var outside = busy.Value
            .Where(entry => !timedIds.Contains(entry.OrderTaskId) && rowKeys.Contains((entry.ResourceKind, entry.ResourceId)))
            .ToList();
        var outsideMissing = outside.Select(entry => entry.OrderTaskId).Where(id => !details.ContainsKey(id)).Distinct().ToList();
        if (outsideMissing.Count > 0)
        {
            // Nur für die Beschriftung: Scheitert das Lesen, bleibt der Balken ohne Nummer.
            var read = await orders.GetTaskDetailsAsync(outsideMissing, cancellationToken);
            if (read.IsSuccess)
            {
                foreach (var detail in read.Value)
                {
                    details[detail.TaskId] = detail;
                }
            }
        }

        // ---- Namen (K-2: je Antwort einmal) ----------------------------------------------------
        var itemIds = taskIds
            .Where(details.ContainsKey)
            .SelectMany(id => details[id].ServicePositions)
            .Select(position => position.ItemId)
            .Distinct()
            .ToList();
        var itemDemand = itemIds.Count == 0
            ? new List<DemandItemFunctions>()
            : (await itemFunctions.GetAsync(itemIds, cancellationToken))
                .Select(entry => new DemandItemFunctions(entry.ItemId, entry.EmployeeFunctionId, entry.VehicleFunctionId))
                .ToList();

        var customerIds = timed.Concat(untimed).Where(task => task.CustomerId is not null).Select(task => task.CustomerId!.Value).Distinct().ToList();
        var customers = customerIds.Count == 0
            ? new Dictionary<Guid, DispoCustomer>()
            : ToDictionary(await names.GetCustomersAsync(customerIds, cancellationToken), customer => customer.Id);

        var addressIds = customers.Values
            .Where(customer => customer.AddressId is not null)
            .Select(customer => customer.AddressId!.Value)
            .Concat(details.Values.Where(detail => detail.OrderAddressId is not null).Select(detail => detail.OrderAddressId!.Value))
            .Distinct()
            .ToList();
        var addresses = addressIds.Count == 0
            ? new Dictionary<Guid, DispoAddress>()
            : ToDictionary(await names.GetAddressesAsync(addressIds, cancellationToken), address => address.Id);

        var context = new TaskContext(
            details,
            customers,
            addresses,
            dossiers,
            functions,
            itemDemand,
            functions.Values.Where(function => function.Kind == VehicleTypeKind).Select(function => function.Id).ToHashSet(),
            resourceNames);

        return Result.Ok(new BoardDto(
            from,
            query.Days,
            query.DepartmentId,
            partnerIds,
            timed.Select(task => ToDto(task, context)).OrderBy(TaskOrder).ThenBy(task => task.OrderNumber).ThenBy(task => task.TaskNumber).ToList(),
            untimed.Select(task => ToDto(task, context)).ToList(),
            truncated,
            rows,
            absences,
            outside
                .Select(entry => ToOutsideJob(entry, details, addresses))
                .OrderBy(job => job.ResourceKind)
                .ThenBy(job => job.ResourceId)
                .ThenBy(job => job.DateFrom)
                .ThenBy(job => job.TimeFrom ?? TimeOnly.MinValue)
                .ToList(),
            functions.Values
                .Select(function => new BoardFunctionDto(function.Id, function.Name, function.Kind, function.IsForVehicles, function.IsActive))
                .ToList()));
    }

    /// <summary>R-02: «mit Zeit» = Depot-Zeit oder Kundenzeit «von» vorhanden.</summary>
    internal static bool HasTime(DispoTask task) => task.DepotTimeFrom is not null || task.CustomerTimeFrom is not null;

    // R-04: Kundenpriorität, 0 (keine) zuletzt.
    private static int TaskOrder(BoardTaskDto task) => task.CustomerPriority <= 0 ? int.MaxValue : task.CustomerPriority;

    private static Dictionary<TKey, TValue> ToDictionary<TKey, TValue>(IEnumerable<TValue> values, Func<TValue, TKey> key)
        where TKey : notnull
    {
        var result = new Dictionary<TKey, TValue>();
        foreach (var value in values)
        {
            result[key(value)] = value;
        }

        return result;
    }

    // Namen zugeteilter Mitarbeiter und Fahrzeuge fremder Bereiche: nur gelesen, wenn einer fehlt.
    private async Task AddForeignNamesAsync(
        IEnumerable<DispoTask> tasks,
        Dictionary<(int Kind, Guid Id), string> resourceNames,
        CancellationToken cancellationToken)
    {
        var missing = tasks
            .SelectMany(task => task.Assignments)
            .Select(BoardMapping.KeyOf)
            .Where(key => !resourceNames.ContainsKey(key))
            .ToHashSet();
        if (missing.Any(key => key.Kind == DispoResourceKinds.Employee))
        {
            foreach (var entry in await resources.ListStaffAsync([], cancellationToken))
            {
                resourceNames.TryAdd((DispoResourceKinds.Employee, entry.Id), entry.DisplayName);
            }
        }

        if (missing.Any(key => key.Kind == DispoResourceKinds.Vehicle))
        {
            foreach (var entry in await resources.ListVehiclesAsync([], cancellationToken))
            {
                resourceNames.TryAdd((DispoResourceKinds.Vehicle, entry.Id), entry.DisplayName);
            }
        }
    }

    /// <summary>
    /// Die Ressourcen der Tafel (2.2): aktive Mitarbeiter der Art «fix» des Bereichs und der
    /// Partnerbereiche, «tmp» und «Partner» nur des Bereichs; aktive Fahrzeuge mit Fahrzeugtyp (R-27);
    /// aktive Agentur-Ressourcen des Bereichs, die im Zeitraum gültig sind. Reihenfolge nach R-05.
    /// </summary>
    private static List<BoardResourceDto> BuildResources(
        Guid departmentId,
        IReadOnlyList<Guid> partnerIds,
        IReadOnlyList<DispoStaff> staff,
        IReadOnlyList<DispoVehicle> vehicles,
        IReadOnlyList<DispoAgencyResource> agency,
        Dictionary<Guid, DispoFunction> functions,
        ILookup<(int Kind, Guid Id), bool> assignedOnBoard)
    {
        var rows = new List<(ResourceSortKey Key, BoardResourceDto Row)>();

        DispoFunction? FunctionOf(Guid? id) => id is { } value ? functions.GetValueOrDefault(value) : null;

        bool Notified(int kind, Guid id)
        {
            var marks = assignedOnBoard[(kind, id)].ToList();
            return marks.Count > 0 && marks.TrueForAll(mark => mark);
        }

        foreach (var entry in staff.Where(entry => entry.IsActive))
        {
            var own = entry.DepartmentId == departmentId;
            var partner = !own && entry.DepartmentId is { } other && partnerIds.Contains(other);
            var group = BoardColors.ForResource(DispoResourceKinds.Employee, entry.EmployeeType);
            if ((!own && !partner) || (partner && group != BoardColors.StaffFixed))
            {
                continue;
            }

            var function = FunctionOf(entry.MainFunctionId);
            rows.Add((
                new ResourceSortKey(group, partner, function?.Specification, function?.SortOrder, entry.MainFunctionPoints, entry.PersonnelNumber, entry.DisplayName),
                new BoardResourceDto(
                    DispoResourceKinds.Employee, entry.Id, entry.DisplayName, group, entry.DepartmentId, partner, entry.MainFunctionId,
                    entry.MainFunctionPoints, 0, entry.Mobile, Notified(DispoResourceKinds.Employee, entry.Id))));
        }

        foreach (var entry in vehicles.Where(entry => entry.IsActive))
        {
            var own = entry.DepartmentId == departmentId;
            var partner = !own && entry.DepartmentId is { } other && partnerIds.Contains(other);
            var function = FunctionOf(entry.FunctionId);
            if ((!own && !partner) || function is not { Kind: VehicleTypeKind })
            {
                continue;
            }

            rows.Add((
                new ResourceSortKey(BoardColors.Vehicle, partner, function.Specification, function.SortOrder, 0, entry.VehicleNumber, entry.DisplayName),
                new BoardResourceDto(
                    DispoResourceKinds.Vehicle, entry.Id, entry.DisplayName, BoardColors.Vehicle, entry.DepartmentId, partner, entry.FunctionId,
                    0, 0, string.Empty, Notified(DispoResourceKinds.Vehicle, entry.Id))));
        }

        foreach (var entry in agency.Where(entry => entry.IsActive && entry.Periods.Count > 0 && DispoResourceKinds.IsAgency(entry.ResourceKind)))
        {
            var group = BoardColors.ForResource(entry.ResourceKind);
            var function = FunctionOf(entry.FunctionId);
            rows.Add((
                new ResourceSortKey(group, false, function?.Specification, function?.SortOrder, 0, entry.Number, entry.Name),
                new BoardResourceDto(
                    entry.ResourceKind, entry.Id, entry.Name, group, entry.DepartmentId, false, entry.FunctionId,
                    0, 0, string.Empty, Notified(entry.ResourceKind, entry.Id))));
        }

        return rows
            .OrderBy(row => row.Key, ResourceOrdering.Comparer)
            .Select((row, index) => row.Row with { SortOrder = index + 1 })
            .ToList();
    }

    private static BoardTaskDto ToDto(DispoTask task, TaskContext context)
    {
        var detail = context.Details.GetValueOrDefault(task.TaskId);
        var customer = task.CustomerId is { } customerId ? context.Customers.GetValueOrDefault(customerId) : null;
        var customerAddress = customer?.AddressId is { } customerAddressId ? context.Addresses.GetValueOrDefault(customerAddressId) : null;
        var recipient = detail?.OrderAddressId is { } recipientId ? context.Addresses.GetValueOrDefault(recipientId) : null;
        var dossier = task.DossierId is { } dossierId ? context.Dossiers.GetValueOrDefault(dossierId) : null;

        var demand = DemandCalculator.Build(
            task.Requirements.Select(requirement => new DemandRequirement(requirement.FunctionId, requirement.LicenseTypeNumber, requirement.Quantity)),
            (detail?.ServicePositions ?? []).Select(position => new DemandServicePosition(position.ItemId, position.Quantity)),
            context.ItemFunctions,
            context.VehicleFunctionIds);
        var coverage = DemandCalculator.Coverage(demand, task.Assignments.Select(assignment => new DemandAssignment(assignment.ResourceKind, assignment.FunctionId)));
        var state = BoardTaskStates.From(task.Status, task.IsLocked, task.IsTemporarilyScheduled);
        var completeness = DemandCalculator.Completeness(coverage, state);

        return new BoardTaskDto
        {
            TaskId = task.TaskId,
            Version = task.Version,
            OrderId = task.OrderId,
            OrderNumber = task.OrderNumber,
            TaskNumber = task.TaskNumber,
            Name = task.Name,
            OrderTitle = task.OrderTitle,
            CustomerId = task.CustomerId,
            CustomerName = customer?.Name ?? string.Empty,
            CustomerPriority = customer?.Priority ?? 0,
            CustomerCity = customerAddress?.City ?? string.Empty,
            RecipientName = recipient?.Name ?? string.Empty,
            DossierId = task.DossierId,
            DossierNumber = dossier?.Number,
            CustomerReference = detail?.CustomerReference ?? string.Empty,
            CopiedFromLabel = detail?.SourceOrderNumber is { } sourceNumber ? BoardText.OrderNumber(sourceNumber) : string.Empty,
            DateFrom = task.DateFrom,
            DateTo = task.DateTo,
            DepotTimeFrom = task.DepotTimeFrom,
            DepotTimeTo = task.DepotTimeTo,
            CustomerTimeFrom = task.CustomerTimeFrom,
            CustomerTimeTo = task.CustomerTimeTo,
            Status = task.Status,
            OrderStatus = task.OrderStatus,
            State = state,
            IsLocked = task.IsLocked,
            IsTemporarilyScheduled = task.IsTemporarilyScheduled,
            IsOption = task.IsOption,
            IsOpportunitySlip = task.IsOpportunitySlip,
            TransferStatus = task.TransferStatus,
            DispoLocationId = task.DispoLocationId,
            Completeness = completeness,
            Color = BoardColors.ForTask(state, completeness),
            Demand = coverage
                .Select(line => new BoardDemandDto(
                    line.FunctionId,
                    line.FunctionId is { } functionId && context.Functions.TryGetValue(functionId, out var function) ? function.Name : string.Empty,
                    line.Kind,
                    line.LicenseTypeNumber,
                    line.Quantity,
                    line.Assigned,
                    line.Missing))
                .ToList(),
            Assignments = task.Assignments.Select(assignment => ToDto(assignment, context.ResourceNames)).ToList(),
            Addresses = (detail?.Addresses ?? [])
                .OrderBy(address => address.SortOrder)
                .Select(address => new BoardAddressDto(address.SortOrder, address.Kind, address.Company, address.Name, address.FirstName, address.Zip, address.City, address.Street, address.Floor))
                .ToList(),
            DispoRemarks = task.DispoRemarks,
            Volume = detail?.Volume ?? string.Empty,
            HeavyItems = detail?.HeavyItems ?? string.Empty,
            AuxiliaryMaterial = detail?.AuxiliaryMaterial ?? string.Empty,
            Assembly = detail?.Assembly ?? string.Empty,
            Packing = detail?.Packing ?? string.Empty,
            Instructions = detail?.Instructions ?? string.Empty,
            DateTimeText = detail?.DateTimeText ?? string.Empty,
            CanEdit = BoardTaskStates.CanEdit(state),
        };
    }

    private static BoardAssignmentDto ToDto(DispoAssignment assignment, Dictionary<(int Kind, Guid Id), string> resourceNames)
    {
        var time = BoardMapping.TimeOf(assignment);
        return new BoardAssignmentDto(
            assignment.Id,
            assignment.ResourceKind,
            assignment.ResourceId,
            resourceNames.GetValueOrDefault(BoardMapping.KeyOf(assignment)) ?? string.Empty,
            assignment.FunctionId,
            time.From,
            time.To,
            assignment.IsLeader,
            assignment.IsWish,
            assignment.IsScheduled,
            assignment.IsBroken,
            assignment.SmsStatus,
            assignment.SmsRemarks,
            assignment.Mobile,
            assignment.LocationId,
            assignment.AgencyOrderId,
            !assignment.IsDeletable);
    }

    // «Einsatz in Auftrag: Nr.-Etappe – Abladeadresse – Bezeichnung – Empfänger» (2.2).
    private static BoardOutsideJobDto ToOutsideJob(DispoBusy entry, Dictionary<Guid, DispoTaskDetail> details, Dictionary<Guid, DispoAddress> addresses)
    {
        var label = "Einsatz in Auftrag";
        if (details.TryGetValue(entry.OrderTaskId, out var detail))
        {
            var unloading = detail.Addresses.OrderBy(address => address.SortOrder).FirstOrDefault(address => address.Kind == UnloadingAddressKind);
            var recipient = detail.OrderAddressId is { } recipientId ? addresses.GetValueOrDefault(recipientId) : null;
            var parts = new[]
            {
                BoardText.TaskLabel(detail.OrderNumber, detail.TaskNumber),
                unloading is null ? string.Empty : $"{unloading.Zip} {unloading.City}".Trim(),
                detail.TaskName,
                recipient?.Name ?? string.Empty,
            };
            label = "Einsatz in Auftrag: " + string.Join(" – ", parts.Where(part => part.Length > 0));
        }

        return new BoardOutsideJobDto(
            entry.ResourceKind,
            entry.ResourceId,
            entry.OrderTaskId,
            entry.DateFrom,
            entry.DateTo,
            entry.TimeFrom,
            entry.TimeTo,
            !entry.IsScheduled,
            label);
    }

    private sealed record TaskContext(
        Dictionary<Guid, DispoTaskDetail> Details,
        Dictionary<Guid, DispoCustomer> Customers,
        Dictionary<Guid, DispoAddress> Addresses,
        Dictionary<Guid, DispoDossier> Dossiers,
        Dictionary<Guid, DispoFunction> Functions,
        IReadOnlyList<DemandItemFunctions> ItemFunctions,
        IReadOnlySet<Guid> VehicleFunctionIds,
        Dictionary<(int Kind, Guid Id), string> ResourceNames);
}
