using FluentResults;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Printing;
using Helios.Modules.Disposition.Application.Printing.Ports;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Disposition.Tests.Printing;

/// <summary>Beispieldaten und Lesehilfen für die Tests der Drucklisten.</summary>
internal static class PrintSample
{
    public static readonly DateOnly Day = new(2026, 11, 26);

    public static readonly DateTime PrintedAt = new(2026, 11, 26, 14, 5, 0);

    public static ListTask Task(
        int order = 30000001,
        int number = 1,
        int status = 25,
        string customer = "Muster AG",
        int priority = 0,
        string? depot = "07:00-17:00",
        string? customerTime = "08:00-16:00",
        DateOnly? date = null,
        long? dossier = 1232611001,
        params ListAssignment[] assignments)
    {
        var (depotFrom, depotTo) = Window(depot);
        var (customerFrom, customerTo) = Window(customerTime);
        return new ListTask
        {
            TaskId = Guid.NewGuid(),
            OrderNumber = order,
            TaskNumber = number,
            TaskName = "Umzug",
            CustomerName = customer,
            CustomerPriority = priority,
            DossierNumber = dossier,
            Status = status,
            IsLocked = status >= 25,
            DateFrom = date ?? Day,
            DepotTimeFrom = depotFrom,
            DepotTimeTo = depotTo,
            CustomerTimeFrom = customerFrom,
            CustomerTimeTo = customerTo,
            Assignments = assignments,
        };
    }

    public static ListAssignment Person(
        string name,
        string function = "Zügelmann",
        string? time = null,
        bool scheduled = true,
        bool wish = false,
        bool leader = false,
        Guid? id = null,
        string mobile = "",
        int kind = DispositionListRules.EmployeeKind,
        int sort = 10)
    {
        var (from, to) = Window(time);
        return new ListAssignment
        {
            ResourceKind = kind,
            ResourceId = id ?? Guid.NewGuid(),
            ResourceName = name,
            FunctionName = function,
            FunctionSort = sort,
            DateFrom = Day,
            DateTo = Day,
            TimeFrom = from,
            TimeTo = to,
            IsLeader = leader,
            IsWish = wish,
            IsScheduled = scheduled,
            Mobile = mobile,
        };
    }

    public static ListAssignment Vehicle(string name, string function = "LKW 18 t", bool scheduled = true, bool wish = false, string? time = null) =>
        Person(name, function, time, scheduled, wish, kind: DispositionListRules.VehicleKind, sort: 1);

    public static DispositionListData Data(DispositionListKind kind, params ListTask[] tasks) => new()
    {
        Kind = kind,
        DepartmentName = "300 Umzug",
        DateFrom = Day,
        PrintedAt = PrintedAt,
        Tasks = tasks,
    };

    public static (TimeOnly? From, TimeOnly? To) Window(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return (null, null);
        }

        var parts = text.Split('-');
        return (TimeOnly.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), TimeOnly.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Alle Tabellen des Dokuments in ihrer Reihenfolge.</summary>
    public static List<PrintTable> Tables(DispositionListDocument list) => list.Document.Blocks.OfType<PrintTable>().ToList();

    /// <summary>Zeilen der ersten Tabelle.</summary>
    public static IReadOnlyList<PrintTableRow> Rows(DispositionListDocument list) => Tables(list)[0].Rows;

    /// <summary>Zeilen der ersten Tabelle ohne Gruppentitel.</summary>
    public static List<PrintTableRow> DataRows(DispositionListDocument list) =>
        Rows(list).Where(row => row.Style == PrintRowStyle.Normal).ToList();

    /// <summary>Gruppentitel der ersten Tabelle.</summary>
    public static List<string> Groups(DispositionListDocument list) =>
        Rows(list).Where(row => row.Style == PrintRowStyle.GroupHeader).Select(row => row.Cells[0]).ToList();

    /// <summary>Der ganze Text aller Tabellen, Überschriften und formatierten Texte.</summary>
    public static string Text(DispositionListDocument list) =>
        string.Join('\n', list.Document.Blocks.Select(block => block switch
        {
            PrintHeading heading => heading.Text,
            PrintRichText text => text.RichText,
            PrintTable table => string.Join('\n', table.Rows.Select(row => string.Join(" | ", row.Cells))),
            _ => string.Empty,
        }));
}

internal sealed class PrintTestOrderGateway : IDispositionOrderGateway
{
    public bool IsAvailable { get; set; } = true;

    public List<DispoTask> Tasks { get; } = [];

    public List<DispoTask> Untimed { get; } = [];

    public List<DispoTaskDetail> Details { get; } = [];

    public List<DispoBusy> Busy { get; } = [];

    public List<(DateOnly From, DateOnly To, Guid? DepartmentId)> ListCalls { get; } = [];

    public int? UntimedLimit { get; private set; }

    public int DetailCalls { get; private set; }

    public int ApplyCalls { get; private set; }

    public Task<Result<IReadOnlyList<DispoTask>>> ListTasksAsync(DateOnly from, DateOnly to, Guid? departmentId, CancellationToken cancellationToken)
    {
        ListCalls.Add((from, to, departmentId));
        return System.Threading.Tasks.Task.FromResult(Result.Ok<IReadOnlyList<DispoTask>>(Tasks));
    }

    public Task<Result<IReadOnlyList<DispoTask>>> ListUntimedTasksAsync(DateOnly upTo, Guid? departmentId, int limit, CancellationToken cancellationToken)
    {
        UntimedLimit = limit;
        return System.Threading.Tasks.Task.FromResult(Result.Ok<IReadOnlyList<DispoTask>>(Untimed));
    }

    public Task<Result<IReadOnlyList<DispoTaskDetail>>> GetTaskDetailsAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        DetailCalls++;
        return System.Threading.Tasks.Task.FromResult(Result.Ok<IReadOnlyList<DispoTaskDetail>>(Details.Where(detail => taskIds.Contains(detail.TaskId)).ToList()));
    }

    public Task<Result<IReadOnlyList<DispoBusy>>> ListBusyAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult(Result.Ok<IReadOnlyList<DispoBusy>>(Busy));

    public Task<Result> ApplyAsync(Guid taskId, uint? expectedVersion, DispoScheduling scheduling, CancellationToken cancellationToken)
    {
        ApplyCalls++;
        return System.Threading.Tasks.Task.FromResult(Result.Ok());
    }
}

internal sealed class PrintTestResources : IDispositionResourceDirectory
{
    public bool IsAvailable { get; set; } = true;

    public List<DispoStaff> Staff { get; } = [];

    public List<DispoVehicle> Vehicles { get; } = [];

    public List<DispoAgencyResource> AgencyResources { get; } = [];

    public List<DispoAbsence> Absences { get; } = [];

    public List<DispoFunction> Functions { get; } = [];

    public int AbsenceCalls { get; private set; }

    public Task<IReadOnlyList<DispoStaff>> ListStaffAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoStaff>>(Staff);

    public Task<IReadOnlyList<DispoVehicle>> ListVehiclesAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoVehicle>>(Vehicles);

    public Task<IReadOnlyList<DispoAgencyResource>> ListAgencyResourcesAsync(Guid departmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoAgencyResource>>(AgencyResources);

    public Task<IReadOnlyList<DispoAbsence>> ListAbsencesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        AbsenceCalls++;
        return System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoAbsence>>(Absences);
    }

    public Task<IReadOnlyList<DispoFunction>> ListFunctionsAsync(CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoFunction>>(Functions);

    public Task<IReadOnlyList<DispoAgency>> ListAgenciesAsync(Guid? departmentId, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoAgency>>([]);

    public Task<DispoAgencyContact?> GetAgencyContactAsync(Guid agencyId, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<DispoAgencyContact?>(null);
}

internal sealed class PrintTestNames : IDispositionNames
{
    public bool IsAvailable { get; set; } = true;

    public List<DispoCustomer> Customers { get; } = [];

    public List<DispoAddress> Addresses { get; } = [];

    public List<DispoDossier> Dossiers { get; } = [];

    public List<DispoUser> Users { get; } = [];

    public List<DispoDepartment> Departments { get; } = [];

    public Task<IReadOnlyList<DispoCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoCustomer>>(Customers.Where(customer => ids.Contains(customer.Id)).ToList());

    public Task<IReadOnlyList<DispoAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoAddress>>(Addresses.Where(address => ids.Contains(address.Id)).ToList());

    public Task<IReadOnlyList<DispoDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoDossier>>(Dossiers.Where(dossier => ids.Contains(dossier.Id)).ToList());

    public Task<DispoUser?> GetUserAsync(Guid userId, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult(Users.FirstOrDefault(user => user.Id == userId));

    public Task<IReadOnlyList<DispoDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoDepartment>>(Departments);
}

internal sealed class PrintTestItemFunctions : IDispositionItemFunctions
{
    public bool IsAvailable => true;

    public List<DispoItemFunctions> Items { get; } = [];

    public Task<IReadOnlyList<DispoItemFunctions>> GetAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyList<DispoItemFunctions>>(Items.Where(item => itemIds.Contains(item.ItemId)).ToList());
}

internal sealed class PrintTestLookups : IDispositionPrintLookups
{
    public bool IsAvailable => true;

    public Dictionary<int, Dictionary<int, string>> Types { get; } = [];

    public Dictionary<Guid, string> Locations { get; } = [];

    public Task<IReadOnlyDictionary<int, string>> GetTypeNamesAsync(int typeGroup, CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyDictionary<int, string>>(Types.TryGetValue(typeGroup, out var names) ? names : new Dictionary<int, string>());

    public Task<IReadOnlyDictionary<Guid, string>> GetLocationNamesAsync(CancellationToken cancellationToken) =>
        System.Threading.Tasks.Task.FromResult<IReadOnlyDictionary<Guid, string>>(Locations);
}

internal sealed class PrintTestRenderer : IPdfRenderer
{
    public PrintDocument? Last { get; private set; }

    public string? FailWith { get; set; }

    public Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default)
    {
        Last = document;
        return FailWith is null
            ? System.Threading.Tasks.Task.FromResult(new RenderedPdf([0x25, 0x50, 0x44, 0x46], 2))
            : throw new PrintDocumentException(FailWith);
    }
}

internal sealed class PrintTestUser(params string[] permissions) : ICurrentUser
{
    public UserId? Id { get; init; } = UserId.New();

    public string? UserName => "disponent";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => permissions;

    public bool HasPermission(string permission) => IsAuthenticated && permissions.Contains(permission);
}

internal sealed class PrintTestClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow => new(2026, 11, 26, 13, 5, 0, TimeSpan.Zero);

    public DateOnly Today => PrintSample.Day;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => new(2026, 11, 26, 14, 5, 0, TimeSpan.FromHours(1));
}

/// <summary>Alle Ports und der Lader für die Tests der Abfrage.</summary>
internal sealed class PrintTestWorld
{
    public static readonly Guid Department = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public PrintTestOrderGateway Orders { get; } = new();

    public PrintTestResources Resources { get; } = new();

    public PrintTestNames Names { get; } = new();

    public PrintTestItemFunctions ItemFunctions { get; } = new();

    public PrintTestLookups Lookups { get; } = new();

    public PrintTestRenderer Renderer { get; } = new();

    public DispositionOptions Options { get; set; } = new();

    public PrintTestWorld()
    {
        Names.Departments.Add(new DispoDepartment(Department, 300, "Umzug", true));
    }

    public DispositionListLoader Loader() => new(Orders, Resources, Names, ItemFunctions, Lookups, Options, new PrintTestClock());

    public BuildDispositionListHandler Handler(ICurrentUser user) => new(Loader(), Names, Renderer, user);

    public DispoTask AddTask(
        int order = 30000001,
        int number = 1,
        int status = 25,
        string? depot = "07:00-17:00",
        DateOnly? date = null,
        Guid? customerId = null,
        Guid? dossierId = null,
        bool untimedBacklog = false,
        params DispoAssignment[] assignments)
    {
        var (from, to) = PrintSample.Window(depot);
        var taskId = Guid.NewGuid();
        var task = new DispoTask
        {
            TaskId = taskId,
            OrderId = Guid.NewGuid(),
            OrderNumber = order,
            OrderTitle = "Umzug",
            OrderStatus = status,
            CustomerId = customerId,
            DossierId = dossierId,
            DepartmentId = Department,
            TaskNumber = number,
            Name = "Etappe",
            Status = status,
            IsLocked = status >= 25,
            IsTemporarilyScheduled = false,
            IsOption = false,
            DateFrom = date ?? PrintSample.Day,
            DepotTimeFrom = from,
            DepotTimeTo = to,
            SchedulingDepartmentId = Department,
            TransferStatus = 0,
            IsOpportunitySlip = false,
            DispoRemarks = string.Empty,
            Requirements = [],
            Assignments = assignments.Select(assignment => assignment with { TaskId = taskId }).ToList(),
            Version = 1,
        };
        (untimedBacklog ? Orders.Untimed : Orders.Tasks).Add(task);
        return task;
    }

    public static DispoAssignment Assignment(Guid resourceId, int kind = DispoResourceKinds.Employee, Guid? functionId = null, bool scheduled = true, bool wish = false, string? time = null)
    {
        var (from, to) = PrintSample.Window(time);
        return new DispoAssignment
        {
            Id = Guid.NewGuid(),
            TaskId = Guid.Empty,
            ResourceKind = kind,
            ResourceId = resourceId,
            FunctionId = functionId,
            DateFrom = PrintSample.Day,
            DateTo = PrintSample.Day,
            DepotTimeFrom = from,
            DepotTimeTo = to,
            IsWish = wish,
            IsLeader = false,
            IsScheduled = scheduled,
            ScheduleState = 0,
            IsDeletable = true,
            SmsStatus = 0,
            Version = 1,
        };
    }

    public DispoStaff AddStaff(string name, Guid? departmentId = null, bool active = true)
    {
        var member = new DispoStaff(Guid.NewGuid(), name, 0, departmentId ?? Department, 1, null, 0, 0, string.Empty, active);
        Resources.Staff.Add(member);
        return member;
    }
}
