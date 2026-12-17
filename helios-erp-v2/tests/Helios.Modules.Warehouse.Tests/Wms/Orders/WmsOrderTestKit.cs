using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>Angemeldeter Benutzer mit festen Rechten (erfundene Werte).</summary>
internal sealed class WmsOrderTestUser(Guid id, params string[] permissions) : ICurrentUser
{
    public UserId? Id { get; } = new UserId(id);

    public string? UserName => "muster";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions { get; } = permissions;

    public bool HasPermission(string permission) => Permissions.Contains(permission);
}

/// <summary>Lageraufträge im Speicher (verfolgt wie der Kontext: dieselben Objekte).</summary>
internal sealed class MemoryWmsOrders : IWmsOrderRepository
{
    public List<WmsOrder> Orders { get; } = [];

    public List<WmsOrder> Removed { get; } = [];

    public List<WmsLineType> LineTypes { get; } =
    [
        WmsLineType.Create(Guid.NewGuid(), WmsLineTypes.Issue, "A", "Auslagern", null, true, false),
        WmsLineType.Create(Guid.NewGuid(), WmsLineTypes.Receipt, "E", "Einlagern", """{"fr":{"Name":"Entrée"}}""", false, true),
    ];

    public List<WmsTaskDocument> Documents { get; } = [];

    public int Updates { get; private set; }

    public Task<WmsOrder?> GetAsync(WmsOrderId id, CancellationToken cancellationToken) =>
        Task.FromResult(Orders.Find(order => order.Id == id));

    public Task<WmsOrder?> GetByOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Orders.Find(order => order.OrderId == orderId));

    public Task<WmsOrder?> GetByTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Orders.Find(order => order.Tasks.Any(task => task.TaskId == taskId)));

    public Task<WmsOrder?> FindByRequestAsync(Guid requestId, CancellationToken cancellationToken) =>
        Task.FromResult(Orders.Find(order => order.RequestId == requestId));

    public Task<IReadOnlyList<WmsTask>> ListLockedByAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTask>>(Orders.SelectMany(order => order.Tasks).Where(task => task.LockedByUserId == userId).ToList());

    public Task<IReadOnlyList<WmsTask>> ListPendingStatusSyncAsync(int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTask>>(Orders.SelectMany(order => order.Tasks)
            .Where(task => task.TaskStatusSync == SyncState.Pending)
            .Take(take)
            .ToList());

    public void Add(WmsOrder order) => Orders.Add(order);

    public void Update(WmsOrder order) => Updates++;

    public void Remove(WmsOrder order)
    {
        Orders.Remove(order);
        Removed.Add(order);
    }

    public Task<IReadOnlyList<WmsLineType>> ListLineTypesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsLineType>>(LineTypes);

    public Task<WmsLineType?> GetLineTypeAsync(int number, CancellationToken cancellationToken) =>
        Task.FromResult(LineTypes.Find(type => type.Number == number));

    public void AddLineType(WmsLineType lineType) => LineTypes.Add(lineType);

    public Task<WmsTaskDocument?> GetDocumentAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Documents.Find(document => document.Id == id));

    public Task<IReadOnlyList<WmsTaskDocument>> ListDocumentsAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTaskDocument>>(Documents.Where(document => document.OrderId == orderId).ToList());

    public void AddDocument(WmsTaskDocument document) => Documents.Add(document);
}

/// <summary>Kundenartikel im Speicher.</summary>
internal sealed class MemoryWmsItems : IWmsItemReader
{
    public List<WmsItemSummary> Items { get; } = [];

    public Task<IReadOnlyList<WmsItemSummary>> GetManyAsync(IReadOnlyCollection<Guid> ids, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsItemSummary>>(Items.Where(item => ids.Contains(item.ItemId)).ToList());
}

/// <summary>Leser über die Aufträge im Speicher (wie die Abfragen der Infrastruktur).</summary>
internal sealed class MemoryWmsOrderReader(MemoryWmsOrders orders, Func<Guid, string> clientName, MemoryWmsItems items) : IWmsOrderReader
{
    public List<WmsItemStockRow> Stock { get; } = [];

    public Dictionary<Guid, string> OrderGroups { get; } = new();

    public Task<IReadOnlyList<WmsTaskPart>> GetTaskPartsAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTaskPart>>(orders.Orders
            .SelectMany(order => order.Tasks.Select(task => (order, task)))
            .Where(pair => taskIds.Contains(pair.task.TaskId))
            .Select(pair => new WmsTaskPart(
                pair.task.TaskId,
                pair.order.OrderId,
                pair.order.Id.Value,
                pair.order.ClientId.Value,
                clientName(pair.order.ClientId.Value),
                pair.order.ClientBranchId?.Value,
                pair.task.LockedByUserId,
                pair.task.LockedDirection,
                pair.task.LockedAt,
                pair.task.ClosedAt))
            .ToList());

    public Task<WmsOrderPartView?> GetOrderPartAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = orders.Orders.Find(candidate => candidate.OrderId == orderId);
        return Task.FromResult(order is null
            ? null
            : new WmsOrderPartView(
                order.Id.Value,
                order.OrderId,
                order.ClientId.Value,
                clientName(order.ClientId.Value),
                order.ClientBranchId?.Value,
                order.Source,
                order.RequestId,
                order.PortalAccountId,
                order.LegacyOrderUserId,
                order.Tasks.Select(task => task.TaskId).ToList()));
    }

    public Task<IReadOnlyList<WmsLineRow>> ListLinesAsync(Guid taskId, WmsDirection? direction, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsLineRow>>(orders.Orders
            .SelectMany(order => order.Lines)
            .Where(line => line.TaskId == taskId && (direction is null || line.Direction == direction))
            .OrderBy(line => line.Sequence)
            .Select(line =>
            {
                var item = items.Items.Find(candidate => candidate.ItemId == line.ItemId.Value);
                return new WmsLineRow(
                    line.Id.Value,
                    line.TaskId,
                    line.Sequence,
                    line.ItemId.Value,
                    item?.Number ?? string.Empty,
                    item?.Name ?? string.Empty,
                    item?.HasSerialNumbers ?? false,
                    item?.HasAssetNumber ?? false,
                    line.LineTypeNumber,
                    line.Quantity,
                    line.DeliveredQuantity,
                    line.UnitPrice,
                    line.Duration,
                    line.Room,
                    line.ProcessingState,
                    line.IsAdditional);
            })
            .ToList());

    public int OpenLimit { get; private set; }

    public Task<IReadOnlyList<WmsOpenTask>> ListOpenTasksAsync(WmsDirection direction, IReadOnlyCollection<Guid> clientIds, int limit, CancellationToken cancellationToken)
    {
        // Jüngste zuerst wie die Abfrage der Infrastruktur (zuletzt angelegte Aufträge zuerst).
        OpenLimit = limit;
        return Task.FromResult<IReadOnlyList<WmsOpenTask>>(orders.Orders.AsEnumerable().Reverse()
            .Where(order => clientIds.Contains(order.ClientId.Value))
            .SelectMany(order => order.Tasks
                .Where(task => task.LockedByUserId is null && task.ClosedAt is null
                    && order.LinesOf(task.TaskId, direction).Any(line => line.ProcessingState < WmsProcessingState.Completed))
                .Select(task => new WmsOpenTask(task.TaskId, order.OrderId)))
            .Take(limit)
            .ToList());
    }

    public Task<IReadOnlyList<Guid>> ListLockedTaskIdsAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(orders.Orders.SelectMany(order => order.Tasks)
            .Where(task => task.LockedByUserId == userId)
            .Select(task => task.TaskId)
            .Take(limit)
            .ToList());

    public Task<IReadOnlyList<Guid>> ListClientIdsByOrderGroupAsync(string orderGroup, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(OrderGroups
            .Where(pair => string.Equals(pair.Value, orderGroup, StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Key)
            .Take(limit)
            .ToList());

    /// <summary>Inhaltsart und Grösse der Dateien (wie <c>wms_files</c> ohne Inhalt).</summary>
    public Dictionary<WmsFileId, (string ContentType, long Size)> Files { get; } = new();

    public Task<IReadOnlyList<WmsTaskDocumentInfo>> ListDocumentsAsync(Guid orderId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTaskDocumentInfo>>(orders.Documents
            .Where(document => document.OrderId == orderId && !document.IsDeleted)
            .OrderBy(document => document.CreatedAt)
            .Take(limit)
            .Select(document => new WmsTaskDocumentInfo(
                document.Id,
                document.OrderId,
                document.TaskId,
                document.Kind,
                document.FileName,
                Files.TryGetValue(document.FileId, out var file) ? file.ContentType : string.Empty,
                Files.TryGetValue(document.FileId, out var sized) ? sized.Size : 0L,
                document.CreatedAt))
            .ToList());

    public Task<IReadOnlyList<Guid>> ListOrderIdsAsync(Guid clientId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(orders.Orders.Where(order => order.ClientId.Value == clientId).Select(order => order.OrderId).Take(limit).ToList());

    public Task<IReadOnlyList<WmsItemStockRow>> ListStockAsync(IReadOnlyCollection<Guid> itemIds, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsItemStockRow>>(Stock.Where(row => itemIds.Contains(row.ItemId)).Take(limit).ToList());
}

/// <summary>Gemeinsamer Aufbau der Tests der Lageraufträge (erfundene Werte).</summary>
internal sealed class WmsOrderTestKit
{
    public static readonly Guid ClientId = Guid.Parse("7a1f0000-0000-4000-8000-000000000001");
    public static readonly Guid OtherClientId = Guid.Parse("7a1f0000-0000-4000-8000-000000000002");
    public static readonly Guid CustomerId = Guid.Parse("7a1f0000-0000-4000-8000-000000000010");
    public static readonly Guid DepartmentId = Guid.Parse("7a1f0000-0000-4000-8000-000000000011");
    public static readonly Guid BranchId = Guid.Parse("7a1f0000-0000-4000-8000-000000000012");
    public static readonly Guid ResponsibleId = Guid.Parse("7a1f0000-0000-4000-8000-000000000021");
    public static readonly Guid ConsultantId = Guid.Parse("7a1f0000-0000-4000-8000-000000000022");
    public static readonly Guid SalesId = Guid.Parse("7a1f0000-0000-4000-8000-000000000023");
    public static readonly Guid UserId = Guid.Parse("7a1f0000-0000-4000-8000-000000000031");
    public static readonly Guid OtherUserId = Guid.Parse("7a1f0000-0000-4000-8000-000000000032");
    public static readonly Guid ItemId = Guid.Parse("7a1f0000-0000-4000-8000-000000000041");
    public static readonly Guid SecondItemId = Guid.Parse("7a1f0000-0000-4000-8000-000000000042");
    public static readonly Guid ForeignItemId = Guid.Parse("7a1f0000-0000-4000-8000-000000000043");
    public static readonly Guid OrderId = Guid.Parse("7a1f0000-0000-4000-8000-000000000051");
    public static readonly Guid TaskId = Guid.Parse("7a1f0000-0000-4000-8000-000000000052");
    public static readonly Guid DossierId = Guid.Parse("7a1f0000-0000-4000-8000-000000000061");
    public static readonly Guid ChecklistId = Guid.Parse("7a1f0000-0000-4000-8000-000000000071");

    public WmsOrderTestKit(bool withResponsibles = true, Guid? clientChecklistId = null)
    {
        Client = WmsClient.Create(
            WmsClientId.From(ClientId),
            new WmsClientData(
                4711,
                "MUS",
                "Museum Muster",
                CustomerId,
                DepartmentId,
                BranchId,
                withResponsibles ? ResponsibleId : null,
                withResponsibles ? ConsultantId : null,
                withResponsibles ? SalesId : null,
                clientChecklistId,
                "lager@example.test",
                WmsClientTexts.Empty,
                "ZH",
                null,
                string.Empty));
        Items.Items.Add(new WmsItemSummary(ItemId, ClientId, "A-100", "Vitrine", true));
        Items.Items.Add(new WmsItemSummary(SecondItemId, ClientId, "A-200", "Sockel", false));
        Items.Items.Add(new WmsItemSummary(ForeignItemId, OtherClientId, "X-1", "Fremd", false));
        Clients.GetAsync(WmsClientId.From(ClientId), Arg.Any<CancellationToken>()).Returns(Client);
        ClientDirectory.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);
        OrderGateway.IsAvailable.Returns(true);
        DossierGateway.IsAvailable.Returns(true);
        WarehouseOrders.IsAvailable.Returns(true);
        Names.IsAvailable.Returns(true);
        Names.GetUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<WarehouseUserName>)call.Arg<IReadOnlyCollection<Guid>>()
                .Select(id => new WarehouseUserName(id, id == OtherUserId ? "Beispiel Bea" : "Muster Max", "MM", null, null))
                .ToList());
        LocationCodes.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, WmsLocationCodeInfo>());
        OrderGateway.GetTasksAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<WmsTaskInfo>)TaskInfos.Values.Where(info => call.Arg<IReadOnlyCollection<Guid>>().Contains(info.TaskId)).ToList());
        OrderGateway.ListTaskIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var orderIds = call.ArgAt<IReadOnlyCollection<Guid>>(0);
                var from = call.ArgAt<DateOnly>(1);
                var to = call.ArgAt<DateOnly>(2);
                var shownOnly = call.ArgAt<bool>(3);
                WindowCalls.Add((orderIds.Count, from, to, shownOnly));
                return (IReadOnlyList<Guid>)TaskInfos.Values
                    .Where(info => orderIds.Contains(info.OrderId) && !info.IsDeleted && info.DateFrom >= from && info.DateFrom <= to)
                    .Where(info => !shownOnly || info.ShowInScheduling)
                    .Select(info => info.TaskId)
                    .ToList();
            });
        Clock.UtcNow.Returns(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        Reader = new MemoryWmsOrderReader(Orders, id => id == ClientId ? "Museum Muster" : "Andere", Items);
        Directory = new WmsTaskDirectory(Reader, Orders, OrderGateway, WarehouseOrders, Names, LocationCodes, Items, DirectoryLog);
        DeviceOrders = new WmsDeviceOrders(
            Reader,
            Orders,
            Directory,
            OrderGateway,
            UserSettings,
            Engine,
            Tracking,
            ReleaseHook,
            Names,
            WmsSettings.Default,
            Clock,
            NullLogger<WmsDeviceOrders>.Instance);
        Service = new WmsOrderService(Orders, Clients, Items, OrderGateway, DossierGateway, WmsSettings.Default);
    }

    public WmsClient Client { get; }

    public MemoryWmsOrders Orders { get; } = new();

    public MemoryWmsItems Items { get; } = new();

    public MemoryWmsOrderReader Reader { get; }

    public IWmsClientRepository Clients { get; } = Substitute.For<IWmsClientRepository>();

    public IWmsClientDirectory ClientDirectory { get; } = Substitute.For<IWmsClientDirectory>();

    public IWmsOrderGateway OrderGateway { get; } = Substitute.For<IWmsOrderGateway>();

    public IWmsDossierGateway DossierGateway { get; } = Substitute.For<IWmsDossierGateway>();

    public IWarehouseOrderGateway WarehouseOrders { get; } = Substitute.For<IWarehouseOrderGateway>();

    public IWarehouseNames Names { get; } = Substitute.For<IWarehouseNames>();

    public IWmsLocationCodes LocationCodes { get; } = Substitute.For<IWmsLocationCodes>();

    public IWmsUserSettings UserSettings { get; } = Substitute.For<IWmsUserSettings>();

    public IWmsBookingEngine Engine { get; } = Substitute.For<IWmsBookingEngine>();

    public IWmsTrackingReader Tracking { get; } = Substitute.For<IWmsTrackingReader>();

    public IWmsTaskReleaseHook ReleaseHook { get; } = Substitute.For<IWmsTaskReleaseHook>();

    public IWmsSerialReader Serials { get; } = Substitute.For<IWmsSerialReader>();

    public IDateTimeProvider Clock { get; } = Substitute.For<IDateTimeProvider>();

    public WmsTaskDirectory Directory { get; }

    /// <summary>Protokoll des Verzeichnisses (Warnung bei mehr Etappen als <see cref="WmsOrderLimits.MaxTasksPerPeriod"/>).</summary>
    public WmsTaskTestLogger<WmsTaskDirectory> DirectoryLog { get; } = new();

    public WmsDeviceOrders DeviceOrders { get; }

    public WmsOrderService Service { get; }

    /// <summary>Etappen aus Sicht des Auftrags (Port <c>GetTasksAsync</c>, <c>ListTaskIdsAsync</c>).</summary>
    public Dictionary<Guid, WmsTaskInfo> TaskInfos { get; } = new();

    /// <summary>Aufrufe von <c>ListTaskIdsAsync</c>: Zahl der Aufträge, Fenster, nur «in Disposition».</summary>
    public List<(int Orders, DateOnly From, DateOnly To, bool ShownOnly)> WindowCalls { get; } = [];

    /// <summary>Ein bestehender Lagerauftrag mit Etappe 1 und den Zeilen (Artikel, Menge, Auftragsart).</summary>
    public WmsOrder AddOrder(params (Guid ItemId, decimal Quantity, int LineType)[] lines)
    {
        var order = WmsOrder.Create(WmsOrderId.New(), OrderId, WmsClientId.From(ClientId), null, WmsOrderSource.QuickEntry, Guid.NewGuid());
        order.AddTask(TaskId);
        foreach (var (itemId, quantity, lineType) in lines)
        {
            order.AddLine(TaskId, new WmsLineInput(WmsItemId.From(itemId), quantity, lineType, "Saal 1", 10m, null));
        }

        Orders.Orders.Add(order);
        return order;
    }

    /// <summary>Angaben des Auftrags zur Etappe über den Port.</summary>
    public void TaskInfoIs(
        Guid taskId,
        DateOnly dateFrom,
        bool showInScheduling = true,
        bool isDeleted = false,
        int orderNumber = 2_612_345,
        int taskNumber = 1,
        Guid? orderId = null) =>
        TaskInfos[taskId] = new WmsTaskInfo(taskId, orderId ?? OrderId, orderNumber, taskNumber, "Etappe 1", dateFrom, showInScheduling, 10, "Ausstellung", "3 m3",
            "Vorsicht", CustomerId, DossierId, 2_261_104_005, "Museum Muster", isDeleted);

    /// <summary>Ein weiterer Lagerauftrag des Lagerkunden mit einer Auslagerungszeile (eigener Auftrag und eigene Etappe).</summary>
    public (Guid OrderId, Guid TaskId) AddOpenIssueOrder()
    {
        var orderId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        var order = WmsOrder.Create(WmsOrderId.New(), orderId, WmsClientId.From(ClientId), null, WmsOrderSource.QuickEntry, Guid.NewGuid());
        order.AddTask(taskId);
        order.AddLine(taskId, new WmsLineInput(WmsItemId.From(ItemId), 1m, WmsLineTypes.Issue, string.Empty, 0m, null));
        Orders.Orders.Add(order);
        return (orderId, taskId);
    }

    /// <summary>Eingabe eines Lagerauftrags mit Ausführungsdatum.</summary>
    public static WmsOrderInput Input(DateOnly dateFrom, string title = "Ausstellung") =>
        new(
            title,
            dateFrom,
            "REF-1",
            null,
            null,
            string.Empty,
            new WmsTaskDraft("Etappe 1", dateFrom, null, null, null, string.Empty, "3 m3", "Vorsicht", string.Empty, string.Empty, true),
            [],
            []);

    /// <summary>Ein Ergebnis des Ports «Auftrag angelegt».</summary>
    public void OrderCreatedIs(bool wasCreated = true) =>
        OrderGateway.CreateOrderAsync(Arg.Any<WmsOrderDraft>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new WmsOrderCreated(OrderId, TaskId, 2_612_345, 1, wasCreated)));
}
