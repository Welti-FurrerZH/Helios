using FluentResults;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Disposition.Tests.Board;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class BoardTestUser(params string[] permissions) : ICurrentUser
{
    public static readonly Guid UserGuid = Guid.Parse("0193a5c0-0000-7000-8000-0000000000b1");

    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => new UserId(UserGuid);

    public string? UserName => "dispo";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    public static BoardTestUser Dispatcher() => new(DispositionPermissions.BoardView, DispositionPermissions.BoardEdit);

    public static BoardTestUser Viewer() => new(DispositionPermissions.BoardView);

    public static BoardTestUser Administrator() => new(DispositionPermissions.BoardView, DispositionPermissions.BoardEdit, DispositionPermissions.Administrator);
}

/// <summary>Der Auftrag im Arbeitsspeicher: Etappen, Einzelheiten, Belegung; zeichnet Schreibaufrufe auf.</summary>
internal sealed class FakeOrders : IDispositionOrderGateway, IBoardTaskLookup
{
    public List<DispoTask> Tasks { get; } = [];

    public List<DispoTaskDetail> Details { get; } = [];

    public List<DispoBusy> Busy { get; } = [];

    public List<(Guid TaskId, uint? Version, DispoScheduling Scheduling)> Applied { get; } = [];

    /// <summary>Ergebnis von <see cref="ApplyAsync"/> je Etappe; ohne Eintrag Erfolg.</summary>
    public Dictionary<Guid, Result> ApplyResults { get; } = [];

    public (DateOnly UpTo, Guid? DepartmentId, int Limit)? UntimedCall { get; private set; }

    public (DateOnly From, DateOnly To, Guid? DepartmentId)? TasksCall { get; private set; }

    public int BusyCalls { get; private set; }

    public Result? ListFailure { get; set; }

    public bool IsAvailable { get; set; } = true;

    public Task<Result<IReadOnlyList<DispoTask>>> ListTasksAsync(DateOnly from, DateOnly to, Guid? departmentId, CancellationToken cancellationToken)
    {
        TasksCall = (from, to, departmentId);
        if (ListFailure is { } failure)
        {
            return Task.FromResult(Result.Fail<IReadOnlyList<DispoTask>>(failure.Errors));
        }

        IReadOnlyList<DispoTask> found = Tasks
            .Where(task => task.DateFrom <= to && (task.DateTo ?? task.DateFrom) >= from)
            .Where(task => departmentId is null || task.SchedulingDepartmentId == departmentId)
            .ToList();
        return Task.FromResult(Result.Ok(found));
    }

    public Task<Result<IReadOnlyList<DispoTask>>> ListUntimedTasksAsync(DateOnly upTo, Guid? departmentId, int limit, CancellationToken cancellationToken)
    {
        UntimedCall = (upTo, departmentId, limit);
        IReadOnlyList<DispoTask> found = Tasks
            .Where(task => task.DateFrom <= upTo && task.Status < 25 && task.DepotTimeFrom is null && task.CustomerTimeFrom is null)
            .Where(task => departmentId is null || task.SchedulingDepartmentId == departmentId)
            .OrderBy(task => task.DateFrom)
            .Take(limit + 1)
            .ToList();
        return Task.FromResult(Result.Ok(found));
    }

    public Task<Result<IReadOnlyList<DispoTaskDetail>>> GetTaskDetailsAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<DispoTaskDetail>>(Details.Where(detail => taskIds.Contains(detail.TaskId)).ToList()));

    public Task<Result<IReadOnlyList<DispoBusy>>> ListBusyAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        BusyCalls++;
        return Task.FromResult(Result.Ok<IReadOnlyList<DispoBusy>>(Busy.Where(entry => entry.DateFrom <= to && entry.DateTo >= from).ToList()));
    }

    public Task<Result> ApplyAsync(Guid taskId, uint? expectedVersion, DispoScheduling scheduling, CancellationToken cancellationToken)
    {
        Applied.Add((taskId, expectedVersion, scheduling));
        return Task.FromResult(ApplyResults.GetValueOrDefault(taskId) ?? Result.Ok());
    }

    public Task<Result<IReadOnlyList<DispoTask>>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<DispoTask>>(Tasks.Where(task => taskIds.Contains(task.TaskId)).ToList()));
}

/// <summary>Das Modul Mitarbeiter im Arbeitsspeicher.</summary>
internal sealed class FakeResources : IDispositionResourceDirectory
{
    public List<DispoStaff> Staff { get; } = [];

    public List<DispoVehicle> Vehicles { get; } = [];

    public List<DispoAgencyResource> Agency { get; } = [];

    public List<DispoAbsence> Absences { get; } = [];

    public List<DispoFunction> Functions { get; } = [];

    public int AllStaffCalls { get; private set; }

    public int AbsenceCalls { get; private set; }

    public bool IsAvailable { get; set; } = true;

    public Task<IReadOnlyList<DispoStaff>> ListStaffAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken)
    {
        if (departmentIds.Count == 0)
        {
            AllStaffCalls++;
        }

        return Task.FromResult<IReadOnlyList<DispoStaff>>(Staff
            .Where(entry => departmentIds.Count == 0 || (entry.DepartmentId is { } id && departmentIds.Contains(id)))
            .ToList());
    }

    public Task<IReadOnlyList<DispoVehicle>> ListVehiclesAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoVehicle>>(Vehicles
            .Where(entry => departmentIds.Count == 0 || (entry.DepartmentId is { } id && departmentIds.Contains(id)))
            .ToList());

    public Task<IReadOnlyList<DispoAgencyResource>> ListAgencyResourcesAsync(Guid departmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAgencyResource>>(Agency
            .Where(entry => entry.DepartmentId == departmentId)
            .Select(entry => entry with { Periods = entry.Periods.Where(period => period.DateFrom <= to && period.DateTo >= from).ToList() })
            .ToList());

    public Task<IReadOnlyList<DispoAbsence>> ListAbsencesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        AbsenceCalls++;
        return Task.FromResult<IReadOnlyList<DispoAbsence>>(Absences.Where(absence => absence.Date >= from && absence.Date <= to).ToList());
    }

    public Task<IReadOnlyList<DispoFunction>> ListFunctionsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoFunction>>(Functions);

    public Task<IReadOnlyList<DispoAgency>> ListAgenciesAsync(Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAgency>>([]);

    public Task<DispoAgencyContact?> GetAgencyContactAsync(Guid agencyId, CancellationToken cancellationToken) =>
        Task.FromResult<DispoAgencyContact?>(null);
}

/// <summary>Kunde, Adresse, Dossier und Systemverwaltung im Arbeitsspeicher.</summary>
internal sealed class FakeNames : IDispositionNames
{
    public List<DispoCustomer> Customers { get; } = [];

    public List<DispoAddress> Addresses { get; } = [];

    public List<DispoDossier> Dossiers { get; } = [];

    public List<DispoDepartment> Departments { get; } = [];

    public DispoUser? User { get; set; }

    public bool IsAvailable { get; set; } = true;

    public Task<IReadOnlyList<DispoCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoCustomer>>(Customers.Where(entry => ids.Contains(entry.Id)).ToList());

    public Task<IReadOnlyList<DispoAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAddress>>(Addresses.Where(entry => ids.Contains(entry.Id)).ToList());

    public Task<IReadOnlyList<DispoDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoDossier>>(Dossiers.Where(entry => ids.Contains(entry.Id)).ToList());

    public Task<DispoUser?> GetUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(User is { } user && user.Id == userId ? user : null);

    public Task<IReadOnlyList<DispoDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoDepartment>>(Departments);
}

internal sealed class FakeItemFunctions : IDispositionItemFunctions
{
    public List<DispoItemFunctions> Items { get; } = [];

    public bool IsAvailable => true;

    public Task<IReadOnlyList<DispoItemFunctions>> GetAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoItemFunctions>>(Items.Where(entry => itemIds.Contains(entry.ItemId)).ToList());
}

/// <summary>
/// Ein Dispositionsbereich mit Partnerbereich, zwei Mitarbeitern, einem Fahrzeug und einem
/// Disponenten; baut die Handler der Tafel wie der Container.
/// </summary>
internal sealed class BoardWorld
{
    public static readonly Guid Department = Guid.Parse("0193a5c0-0000-7000-8000-0000000000d4");
    public static readonly Guid Partner = Guid.Parse("0193a5c0-0000-7000-8000-000000000058");
    public static readonly Guid Foreign = Guid.Parse("0193a5c0-0000-7000-8000-000000000099");
    public static readonly Guid Mover = Guid.Parse("0193a5c0-0000-7000-8000-0000000000f1");
    public static readonly Guid Driver = Guid.Parse("0193a5c0-0000-7000-8000-0000000000f2");
    public static readonly Guid Truck = Guid.Parse("0193a5c0-0000-7000-8000-0000000000f4");
    public static readonly Guid Anna = Guid.Parse("0193a5c0-0000-7000-8000-00000000e001");
    public static readonly Guid Beat = Guid.Parse("0193a5c0-0000-7000-8000-00000000e002");
    public static readonly Guid Lorry = Guid.Parse("0193a5c0-0000-7000-8000-00000000f001");
    public static readonly DateOnly Day = new(2026, 12, 1);
    public static readonly TimeOnly Seven = new(7, 0);
    public static readonly TimeOnly Five = new(17, 0);

    private int _orderNumber = 400_000;

    public BoardWorld()
    {
        // Gekoppelt wird nach dem alten Schlüssel der Bereiche (4 und 58), nicht nach der Bereichsnummer.
        Names.Departments.Add(new DispoDepartment(Department, 300, "Umzug", true, LegacyId: 4));
        Names.Departments.Add(new DispoDepartment(Partner, 300, "Umzug Ost", true, LegacyId: 58));
        Names.Departments.Add(new DispoDepartment(Foreign, 500, "Lager", true, LegacyId: 99));
        Names.User = new DispoUser(BoardTestUser.UserGuid, "Dora Dispo", Department, string.Empty, string.Empty);
        Resources.Functions.Add(new DispoFunction(Mover, "Zügelmann", 1, null, 2, false, true));
        Resources.Functions.Add(new DispoFunction(Driver, "Chauffeur", 1, null, 1, false, true));
        Resources.Functions.Add(new DispoFunction(Truck, "Lastwagen", 4, 1, 1, true, true));
        Resources.Staff.Add(new DispoStaff(Anna, "Muster Anna", 11, Department, 1, Mover, 50, 80, "+41 79 111 11 11", true));
        Resources.Staff.Add(new DispoStaff(Beat, "Keller Beat", 12, Department, 1, Driver, 70, 90, string.Empty, true));
        Resources.Vehicles.Add(new DispoVehicle(Lorry, 7, "7 MAN", Department, Truck, null, true));
    }

    public FakeOrders Orders { get; } = new();

    public FakeResources Resources { get; } = new();

    public FakeNames Names { get; } = new();

    public FakeItemFunctions ItemFunctions { get; } = new();

    public DispositionOptions Options { get; set; } = new() { PartnerDepartments = [new DispositionDepartmentPair(4, 58)] };

    public ICurrentUser User { get; set; } = BoardTestUser.Dispatcher();

    // ---- Daten ---------------------------------------------------------------------------------

    public DispoTask AddTask(
        DateOnly? date = null,
        bool timed = true,
        int status = 15,
        bool locked = false,
        bool temporary = false,
        Guid? department = null,
        uint version = 7,
        params DispoAssignment[] assignments)
    {
        var id = Guid.NewGuid();
        var task = new DispoTask
        {
            TaskId = id,
            OrderId = Guid.NewGuid(),
            OrderNumber = ++_orderNumber,
            OrderTitle = "Umzug Muster",
            OrderStatus = 15,
            DepartmentId = Department,
            TaskNumber = 1,
            Name = "Umzug",
            Status = status,
            IsLocked = locked,
            IsTemporarilyScheduled = temporary,
            IsOption = false,
            DateFrom = date ?? Day,
            DepotTimeFrom = timed ? Seven : null,
            DepotTimeTo = timed ? Five : null,
            CustomerTimeFrom = timed ? new TimeOnly(8, 0) : null,
            CustomerTimeTo = timed ? new TimeOnly(16, 0) : null,
            SchedulingDepartmentId = department ?? Department,
            TransferStatus = 0,
            IsOpportunitySlip = false,
            DispoRemarks = string.Empty,
            Requirements = [],
            Assignments = assignments.Select(assignment => assignment with { TaskId = id }).ToList(),
            Version = version,
        };
        Orders.Tasks.Add(task);
        return task;
    }

    /// <summary>Ersetzt den Stand einer Etappe (die Datensätze sind unveränderlich).</summary>
    public DispoTask Replace(DispoTask task, Func<DispoTask, DispoTask> change)
    {
        var changed = change(task);
        Orders.Tasks[Orders.Tasks.FindIndex(entry => entry.TaskId == task.TaskId)] = changed;
        return changed;
    }

    public static DispoAssignment Assignment(
        int kind,
        Guid resourceId,
        Guid? functionId,
        bool wish = false,
        int scheduleState = 1,
        TimeOnly? from = null,
        TimeOnly? to = null) => new()
        {
            Id = Guid.NewGuid(),
            TaskId = Guid.Empty,
            ResourceKind = kind,
            ResourceId = resourceId,
            FunctionId = functionId,
            DateFrom = Day,
            DateTo = Day,
            DepotTimeFrom = from ?? Seven,
            DepotTimeTo = to ?? Five,
            CustomerTimeFrom = from ?? Seven,
            CustomerTimeTo = to ?? Five,
            IsWish = wish,
            IsLeader = false,
            IsScheduled = scheduleState >= 1,
            ScheduleState = scheduleState,
            IsDeletable = scheduleState < 2,
            SmsStatus = 0,
            Version = 3,
        };

    public static BoardResourceChange Change(int kind, Guid resourceId, Guid? functionId, TimeOnly? from = null, TimeOnly? to = null, bool leader = false) =>
        new(kind, resourceId, functionId, from, to, leader, false, 0, null, null, null);

    public static BoardTaskChange TaskChange(BoardTaskMode mode, DispoTask task, params BoardResourceChange[] resources) => new(
        mode,
        task.DateFrom,
        task.DateTo,
        task.DepotTimeFrom,
        task.DepotTimeTo,
        task.CustomerTimeFrom,
        task.CustomerTimeTo,
        task.DispoLocationId,
        task.TransferStatus,
        task.IsOpportunitySlip,
        resources);

    public DispoTaskDetail AddDetail(DispoTask task, Func<DispoTaskDetail, DispoTaskDetail>? change = null)
    {
        var detail = new DispoTaskDetail
        {
            TaskId = task.TaskId,
            OrderId = task.OrderId,
            OrderNumber = task.OrderNumber,
            TaskNumber = task.TaskNumber,
            TaskName = task.Name,
            CustomerReference = string.Empty,
            DateTimeText = string.Empty,
            Volume = string.Empty,
            HeavyItems = string.Empty,
            AuxiliaryMaterial = string.Empty,
            Assembly = string.Empty,
            Packing = string.Empty,
            Instructions = string.Empty,
            Addresses = [],
            ServicePositions = [],
        };
        detail = change is null ? detail : change(detail);
        Orders.Details.Add(detail);
        return detail;
    }

    public static string? RuleOf(IResultBase result) =>
        result.Errors
            .Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null)
            .FirstOrDefault(rule => rule is not null);

    // ---- Dienste -------------------------------------------------------------------------------

    public GetBoardHandler BoardHandler() => new(Orders, Resources, ItemFunctions, Names, Options, User);

    public SaveTaskSchedulingHandler SaveHandler() => new(Orders, Orders, Resources, Names, Options, User);

    public SetTasksStateHandler StateHandler() => new(Orders, Orders, Resources, Names, User);

    public CheckBoardConflictsHandler ConflictsHandler(IBoardTaskLookup? lookup = null) => new(Orders, lookup ?? Orders, Resources, Names, User);

    public Task<Result<BoardDto>> BoardAsync(int days = 1, Guid? department = null) =>
        BoardHandler().Handle(new GetBoard(Day, department ?? Department, days), CancellationToken.None);

    public Task<Result<TaskSchedulingSaved>> SaveAsync(DispoTask task, BoardTaskChange change, bool accept = false, uint? version = null) =>
        SaveHandler().Handle(new SaveTaskScheduling(task.TaskId, version ?? task.Version, change, accept), CancellationToken.None);
}
