using FluentResults;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Integration;
using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Assignments;
using Helios.Modules.Order.Tests.Feedback.Tasks;
using Helios.Modules.Order.Tests.Integration.Board;
using Helios.Modules.Order.Tests.Tasks;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Integration.Tablet;

/// <summary>Auswahl der markierten Etappen im Arbeitsspeicher mit denselben Bedingungen wie <c>OrderTabletStore</c>.</summary>
internal sealed class MemoryTabletStore(TaskReportWorld world) : IOrderTabletStore
{
    public Task<IReadOnlyList<Guid>> ListMarkedTaskIdsAsync(int take, CancellationToken cancellationToken = default) =>
        Task.FromResult(Marked(null, take));

    public Task<IReadOnlyList<Guid>> ListAutoCloseTaskIdsAsync(DateOnly upTo, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult(Marked(upTo, take));

    public Task<IReadOnlyList<OrderTask>> LoadTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTask>>(world.Base.Tasks.Alive.Where(task => taskIds.Contains(task.Id.Value)).ToList());

    private IReadOnlyList<Guid> Marked(DateOnly? upTo, int take) =>
        world.Base.Tasks.Alive
            .Where(task => task.TransferStatus == OrderTask.TransferStatusScheduled
                && task.ShowInScheduling
                && task.Status is >= OrderStatusRules.Dispatched and <= OrderStatusRules.MarkedInvoiced
                && world.Base.Orders.Alive.Any(order => order.Id == task.OrderId)
                && world.Assignments.Alive.Any(assignment => assignment.TaskId == task.Id)
                && (upTo is null || task.DateFrom <= upTo))
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.Id.Value)
            .Take(take)
            .Select(task => task.Id.Value)
            .ToList();
}

/// <summary>Lesesicht mit der Suche nach Auftragsnummer.</summary>
internal sealed class NumberFeedbackReader(MemoryOrders orders) : IOrderFeedbackReader
{
    public Task<OrderEntry?> FindOrderByNumberAsync(int orderNumber, CancellationToken cancellationToken = default) =>
        Task.FromResult(orders.Alive.SingleOrDefault(order => order.Number == orderNumber));

    public Task<FeedbackTaskPage> SearchTasksAsync(FeedbackTaskCriteria criteria, int skip, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<FeedbackPositionRow>> ListMaterialPositionsAsync(FeedbackPositionCriteria criteria, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<AmortizationLine>> ListAmortizationLinesAsync(AmortizationFilter filter, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

/// <summary>
/// Ein Auftrag mit Etappen, Zuteilungen und Rückmeldungen im Arbeitsspeicher (aus
/// <see cref="TaskReportWorld"/>) mit den Angeboten an die Schnittstelle zum Tablet. Alle Namen und
/// Ids sind erfunden.
/// </summary>
internal sealed class TabletTestWorld
{
    public TabletTestWorld()
    {
        Store = new MemoryTabletStore(Inner);
        QueryTasks = new BoardTasks(Inner.Base.Tasks);
        QueryPositions = new BoardPositions(Inner.Base.Positions);
        QueryOrders = new SchedulingOrders(Inner.Base.Orders);
        Inner.User = new TaskTestUser(TabletOrderAccess.RunPermission);
    }

    public TaskReportWorld Inner { get; } = new();

    public TaskWorld Base => Inner.Base;

    public MemoryTabletStore Store { get; }

    public BoardTasks QueryTasks { get; }

    public BoardPositions QueryPositions { get; }

    public SchedulingOrders QueryOrders { get; }

    public TaskTestUser User
    {
        get => Inner.User;
        set => Inner.User = value;
    }

    /// <summary>Disponierte, markierte Etappe (Status 25, Übertragungsstatus 1).</summary>
    public OrderTask AddMarkedTask(OrderEntry order, int number = 1, DateOnly? date = null, int transferStatus = OrderTask.TransferStatusScheduled)
    {
        var task = Inner.AddTask(order, number, status: OrderStatusRules.Dispatched, date: date);
        task.SetTransferStatus(transferStatus);
        return task;
    }

    /// <summary>Artikelkatalog mit genau diesem Artikel (Art 1, Verkauf) und einem Preis von 12.50.</summary>
    public Guid CatalogKnows(string number = "K-10", bool withPrice = true)
    {
        var itemId = Guid.NewGuid();
        var catalog = Substitute.For<IItemCatalog>();
        catalog.IsAvailable.Returns(true);
        catalog.GetAsync(itemId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ItemSnapshot(itemId, number, "Karton " + number, 1, false, true, false, true, UnitNumber: 3));
        Base.Catalog = catalog;

        var prices = Substitute.For<IOrderPriceSource>();
        prices.IsAvailable.Returns(true);
        prices.FindPriceAsync(Arg.Any<OrderPriceRequest>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(withPrice ? new OrderPriceQuote(true, 12.5m) : OrderPriceQuote.None));
        Base.Prices = prices;
        return itemId;
    }

    // ---- Dienste -------------------------------------------------------------------------------

    public ApplyTabletReturnHandler ReturnHandler() => new(
        Base.Orders,
        Inner.Tasks,
        Base.Positions,
        Inner.Assignments,
        Inner.Reports,
        Inner.Writer(),
        Inner.Resources,
        Base.Catalog,
        Base.Prices,
        Base.Customers,
        Base.Recalculator(),
        Base.Sync,
        User);

    public Task<Result<TabletReturnResultDto>> Book(
        OrderTask task,
        IReadOnlyList<TabletResourceRow> resources,
        IReadOnlyList<TabletMaterialRow>? materials = null,
        bool raiseStatus = false) =>
        ReturnHandler().Handle(new ApplyTabletReturn(new TabletReturnInput(task.Id.Value, resources, materials ?? [], raiseStatus)), CancellationToken.None);

    public GetTabletTaskExportsHandler ExportsHandler() =>
        new(QueryOrders, QueryTasks, Base.Addresses, Inner.Assignments, QueryPositions, User);

    public FindTabletTaskHandler FindHandler() =>
        new(new NumberFeedbackReader(Base.Orders), Inner.Tasks, Inner.Assignments, Base.Positions, Inner.Reports, User);

    public ListTabletMarkedTasksHandler MarkedHandler() => new(Store, User);

    public ListTabletAutoCloseTasksHandler AutoCloseHandler() => new(Store, User);

    public SetTaskTransferStatusHandler StatusHandler() => new(Store, Inner.Tasks, User);

    /// <summary>Person mit Stunden (und Pause) aus der Rückdatei.</summary>
    public static TabletResourceRow Person(
        Guid resourceId,
        decimal hours,
        decimal? breakHours = null,
        Guid? assignmentId = null,
        int kind = OrderResourceKinds.Employee) =>
        new(assignmentId, kind, resourceId, null, default, null, new TimeOnly(7, 30), new TimeOnly(16, 0), hours, null, breakHours);

    /// <summary>Fahrzeug mit Kilometern aus der Rückdatei.</summary>
    public static TabletResourceRow Vehicle(Guid resourceId, decimal kilometres, Guid? assignmentId = null) =>
        new(assignmentId, OrderResourceKinds.Vehicle, resourceId, null, default, null, null, null, null, kilometres, null);
}
