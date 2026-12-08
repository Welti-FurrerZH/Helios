using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;

namespace Helios.Modules.Order.Tests.PaperLists;

/// <summary>
/// Gemeinsames der Tests der Masken rund um den Materialschein (Entwurf Materialschein 8.7, Paket M2):
/// Aufträge, Etappen, Material und Zuteilungen im Speicher, die Lesesicht darüber und die Attrappen
/// der Ports.
/// </summary>
public abstract class PaperListTestBase : OrderHandlerTestBase
{
    internal static readonly Guid Anna = OrderTestUser.AnnaId;
    internal static readonly Guid Beat = Guid.Parse("0a0a0000-0000-4000-8000-00000000a002");
    internal static readonly Guid Bern = Guid.Parse("0d0d0000-0000-4000-8000-000000000005");
    internal static readonly Guid Location1 = Guid.Parse("0f0f0000-0000-4000-8000-000000000001");
    internal static readonly DateOnly Day = new(2026, 12, 1);

    protected PaperListTestBase()
    {
        Reader = new InMemoryPaperListReader(Orders, Tasks, Positions, Assignments);
        Store = new InMemoryPaperTaskStore(Tasks);
        Builder = new FakePaperBuilder(Positions);
    }

    internal InMemoryPaperListReader Reader { get; }

    internal InMemoryPaperTaskStore Store { get; }

    internal FakePaperBuilder Builder { get; }

    internal FakePdfMerger Merger { get; } = new();

    internal FakePaperListUsers Users { get; } = new();

    internal FakeEmptySlipItemCatalog Catalog { get; } = new();

    internal static OrderTestUser User(params string[] permissions) => new(permissions);

    internal static OrderTestUser Administrator(params string[] permissions) =>
        new([.. permissions, OrderAdministratorPermission.Key]);

    /// <summary>Sachbearbeiterin mit beiden Rechten der Maske «Materialschein bearbeiten», ohne Recht der Tafel.</summary>
    internal static OrderTestUser Clerk() => User(PaperListPermissions.MaterialSlipsView, PaperListPermissions.MaterialSlipsEdit);

    /// <summary>Disponentin: dazu das Änderungsrecht der Tafel (R-02).</summary>
    internal static OrderTestUser Dispatcher() =>
        User(PaperListPermissions.MaterialSlipsView, PaperListPermissions.MaterialSlipsEdit, PaperListPermissions.SetLocation);

    /// <summary>Auftrag; die Nummer 30'500'012 schreibt sich «305-00012».</summary>
    internal async Task<OrderEntry> AddOrderAsync(int number, Guid? responsibleUserId = null, Guid? dossierId = null, Guid? customerAddressId = null)
    {
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            number,
            new OrderOrigin { DepartmentId = Zurich, DossierId = dossierId, ExchangeRate = 1m },
            new OrderHeaderData
            {
                OrderDate = Today,
                Title = "Umzug Muster",
                CustomerId = Guid.Parse("0e0e0000-0000-4000-8000-000000000001"),
                CustomerAddressId = customerAddressId,
                ResponsibleUserId = responsibleUserId ?? Anna,
            });
        await Orders.AddAsync(order);
        return order;
    }

    internal async Task<OrderTask> AddTaskAsync(
        OrderEntry order,
        int number = 1,
        int status = 15,
        DateOnly? date = null,
        Guid? departmentId = null,
        TimeOnly? depotTime = null,
        bool showInScheduling = true,
        Guid? locationId = null)
    {
        var task = OrderTask.Create(
            OrderTaskId.New(),
            order.Id,
            number,
            new OrderTaskData
            {
                Name = "Etappe " + number,
                DateFrom = date ?? Day,
                DepotTimeFrom = depotTime,
                ShowInScheduling = showInScheduling,
                SchedulingDepartmentId = departmentId,
                LocationId = locationId,
                InsuranceNumber = 2,
            },
            new OrderTaskState(status));
        await Tasks.AddAsync(task);
        return task;
    }

    /// <summary>Position; Vorgabe ist Verkaufsmaterial (Art 1) im Status 15 mit Liefermenge.</summary>
    internal async Task<OrderPosition> AddPositionAsync(
        OrderEntry order,
        OrderTask task,
        int groupType = 1,
        bool isWarehouseRent = false,
        int status = 15,
        decimal delivered = 2m,
        int sequence = 1)
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(Guid.NewGuid(), "V-100", "Kartonschachtel", 1, groupType, isWarehouseRent, true, false, null),
            new OrderPositionData { Quantity = 2m, UnitPrice = 3m, UnitPriceForeign = 3m, OrderTypeNumber = 3 });
        // Setzt den Status ausdrücklich, auch unter 15 (wie die Datenübernahme).
        position.SetInvoice(null, status);
        if (delivered != 0m)
        {
            position.SetDeliveredQuantity(delivered);
        }

        await Positions.AddAsync(position);
        return position;
    }

    /// <summary>Etappe mit einer Materialposition.</summary>
    internal async Task<OrderTask> AddMaterialTaskAsync(
        OrderEntry order,
        int number = 1,
        int status = 15,
        DateOnly? date = null,
        Guid? departmentId = null,
        int positionStatus = 15,
        TimeOnly? depotTime = null,
        bool showInScheduling = true)
    {
        var task = await AddTaskAsync(order, number, status, date, departmentId, depotTime, showInScheduling);
        await AddPositionAsync(order, task, status: positionStatus);
        return task;
    }

    internal async Task AddAssignmentAsync(OrderTask task)
    {
        await Assignments.AddAsync(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, new OrderTaskAssignmentData
        {
            ResourceKind = OrderResourceKinds.Employee,
            ResourceId = Guid.NewGuid(),
            DateFrom = task.DateFrom,
            DateTo = task.DateFrom,
        }));
    }
}
