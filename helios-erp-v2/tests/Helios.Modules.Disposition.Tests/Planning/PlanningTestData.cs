using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Planning;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Disposition.Tests.Planning;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class PlanningTestUser(params string[] permissions) : ICurrentUser
{
    public UserId? Id { get; init; } = UserId.New();

    public string? UserName => "planer";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => permissions;

    public bool HasPermission(string permission) => IsAuthenticated && permissions.Contains(permission);
}

/// <summary>Beispieldaten der Planung: ein Bereich, zwei Funktionen, zwei Fahrzeugtypen.</summary>
internal static class PlanningSample
{
    public static readonly Guid Department = Guid.Parse("d4000000-0000-4000-8000-0000000000d1");
    public static readonly Guid OtherDepartment = Guid.Parse("d4000000-0000-4000-8000-0000000000d2");

    public static readonly Guid Packer = Guid.Parse("d4000000-0000-4000-8000-0000000000f1");
    public static readonly Guid Leader = Guid.Parse("d4000000-0000-4000-8000-0000000000f2");
    public static readonly Guid Truck = Guid.Parse("d4000000-0000-4000-8000-0000000000f4");
    public static readonly Guid Skill = Guid.Parse("d4000000-0000-4000-8000-0000000000f5");
    public static readonly Guid Retired = Guid.Parse("d4000000-0000-4000-8000-0000000000f6");

    /// <summary>Montag, 30.11.2026.</summary>
    public static readonly DateOnly Monday = new(2026, 11, 30);

    public static TimeOnly T(int hour, int minute = 0) => new(hour, minute);

    /// <summary>Funktionen in der Reihenfolge der Maske: Packer (2), Teamleiter (1), Lastwagen, eine Fähigkeit, eine nicht aktive.</summary>
    public static IReadOnlyList<DispoFunction> Functions { get; } =
    [
        new(Packer, "Packer", 1, null, 2, false, true),
        new(Leader, "Teamleiter", 1, null, 1, false, true),
        new(Truck, "Lastwagen", 4, 3, 1, true, true),
        new(Skill, "Klaviertransport", 2, null, 1, false, true),
        new(Retired, "Lagerist (alt)", 1, null, 9, false, false),
    ];

    public static DispoStaff Staff(Guid? function, Guid? department = null, int? type = 1, bool active = true, string name = "Muster Hans", Guid? id = null) =>
        new(id ?? Guid.NewGuid(), name, 0, department ?? Department, type, function, 10, 10, string.Empty, active);

    public static DispoVehicle Vehicle(Guid? function, Guid? department = null, bool active = true, string name = "12 Lastwagen", Guid? id = null) =>
        new(id ?? Guid.NewGuid(), 12, name, department ?? Department, function, null, active);

    public static DispoAgencyResource AgencyEmployee(Guid? function, DateOnly from, DateOnly to, bool active = true, Guid? id = null) =>
        new(DispoResourceKinds.AgencyEmployee, id ?? Guid.NewGuid(), 1, "Temp Tom", null, "Agentur", function, false, active, Department, [new DispoPeriod(from, to)]);

    public static DispoAssignment Assignment(
        int kind,
        Guid resourceId,
        Guid? function,
        DateOnly date,
        TimeOnly? from = null,
        TimeOnly? to = null,
        bool wish = false,
        DateOnly? dateTo = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            TaskId = Guid.Empty,
            ResourceKind = kind,
            ResourceId = resourceId,
            FunctionId = function,
            DateFrom = date,
            DateTo = dateTo ?? date,
            DepotTimeFrom = from,
            DepotTimeTo = to,
            IsWish = wish,
            IsLeader = false,
            IsScheduled = !wish,
            ScheduleState = wish ? 0 : 1,
            IsDeletable = true,
            SmsStatus = 0,
            Version = 1,
        };

    public static DispoTask Task(
        int order = 30000001,
        int number = 1,
        DateOnly? date = null,
        DateOnly? dateTo = null,
        TimeOnly? depotFrom = null,
        TimeOnly? depotTo = null,
        TimeOnly? customerFrom = null,
        TimeOnly? customerTo = null,
        int status = 15,
        int orderStatus = 15,
        bool locked = false,
        bool temporary = false,
        Guid? customer = null,
        Guid? dossier = null,
        IReadOnlyList<DispoRequirement>? requirements = null,
        IReadOnlyList<DispoAssignment>? assignments = null,
        Guid? id = null) =>
        new()
        {
            TaskId = id ?? Guid.NewGuid(),
            OrderId = Guid.NewGuid(),
            OrderNumber = order,
            OrderTitle = "Umzug Büro",
            OrderStatus = orderStatus,
            CustomerId = customer,
            DossierId = dossier,
            DepartmentId = Department,
            TaskNumber = number,
            Name = "Umzug",
            Status = status,
            IsLocked = locked,
            IsTemporarilyScheduled = temporary,
            IsOption = false,
            DateFrom = date ?? Monday,
            DateTo = dateTo,
            DepotTimeFrom = depotFrom,
            DepotTimeTo = depotTo,
            CustomerTimeFrom = customerFrom,
            CustomerTimeTo = customerTo,
            SchedulingDepartmentId = Department,
            TransferStatus = 0,
            IsOpportunitySlip = false,
            DispoRemarks = string.Empty,
            Requirements = requirements ?? [],
            Assignments = assignments ?? [],
            Version = 7,
        };

    public static DispoTaskDetail Detail(DispoTask task, Guid? orderAddress = null, int? sourceOrderNumber = null, params DispoServicePosition[] positions) =>
        new()
        {
            TaskId = task.TaskId,
            OrderId = task.OrderId,
            OrderNumber = task.OrderNumber,
            TaskNumber = task.TaskNumber,
            TaskName = task.Name,
            OrderAddressId = orderAddress,
            CustomerReference = "REF-7",
            SourceOrderNumber = sourceOrderNumber,
            DateTimeText = string.Empty,
            Volume = "30 m3",
            HeavyItems = string.Empty,
            AuxiliaryMaterial = string.Empty,
            Assembly = string.Empty,
            Packing = string.Empty,
            Instructions = string.Empty,
            Addresses = [new DispoTaskAddress(1, 1, "Muster AG", "Meier", "Eva", "Hauptstrasse 1", "8000", "Zürich", null, "3")],
            ServicePositions = positions,
        };

    public static DispoRequirement Need(Guid function, decimal quantity) => new(function, 0, quantity);
}

/// <summary>Die vier Ports der Planung als Attrappen; ohne Vorgabe liefern sie leere Listen.</summary>
internal sealed class PlanningPorts
{
    public IDispositionOrderGateway Orders { get; } = Substitute.For<IDispositionOrderGateway>();

    public IDispositionResourceDirectory Resources { get; } = Substitute.For<IDispositionResourceDirectory>();

    public IDispositionItemFunctions ItemFunctions { get; } = Substitute.For<IDispositionItemFunctions>();

    public IDispositionNames Names { get; } = Substitute.For<IDispositionNames>();

    public PlanningPorts()
    {
        Orders.ListTasksAsync(default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok<IReadOnlyList<DispoTask>>([]));
        Orders.GetTaskDetailsAsync(default!, default)
            .ReturnsForAnyArgs(Result.Ok<IReadOnlyList<DispoTaskDetail>>([]));
        Resources.ListFunctionsAsync(default).ReturnsForAnyArgs(PlanningSample.Functions);
        Resources.ListStaffAsync(default!, default).ReturnsForAnyArgs(Array.Empty<DispoStaff>());
        Resources.ListVehiclesAsync(default!, default).ReturnsForAnyArgs(Array.Empty<DispoVehicle>());
        Resources.ListAgencyResourcesAsync(default, default, default, default).ReturnsForAnyArgs(Array.Empty<DispoAgencyResource>());
        Resources.ListAbsencesAsync(default, default, default).ReturnsForAnyArgs(Array.Empty<DispoAbsence>());
        ItemFunctions.GetAsync(default!, default).ReturnsForAnyArgs(Array.Empty<DispoItemFunctions>());
        Names.GetDossiersAsync(default!, default).ReturnsForAnyArgs(Array.Empty<DispoDossier>());
        Names.GetCustomersAsync(default!, default).ReturnsForAnyArgs(Array.Empty<DispoCustomer>());
        Names.GetAddressesAsync(default!, default).ReturnsForAnyArgs(Array.Empty<DispoAddress>());
    }

    public void Tasks(params DispoTask[] tasks) =>
        Orders.ListTasksAsync(default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok<IReadOnlyList<DispoTask>>(tasks));

    public void Details(params DispoTaskDetail[] details) =>
        Orders.GetTaskDetailsAsync(default!, default)
            .ReturnsForAnyArgs(Result.Ok<IReadOnlyList<DispoTaskDetail>>(details));

    public GetPlanningHandler Handler(ICurrentUser user) => new(Orders, Resources, ItemFunctions, Names, user);

    public GetPlanningDayPartsHandler DayPartsHandler(ICurrentUser user) => new(Orders, Resources, ItemFunctions, Names, user);
}
