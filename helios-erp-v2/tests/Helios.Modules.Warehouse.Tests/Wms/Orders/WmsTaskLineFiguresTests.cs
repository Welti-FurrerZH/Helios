using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.Extensions;

namespace Helios.Modules.Warehouse.Tests.Wms.Orders;

/// <summary>
/// Nachzug W6 (Paket WAZ): Dauer und «Verfügbar» der Kundenartikel-Zeilen in der Maske «Auftrag» und die Etappen eines
/// Lagerkunden im Zeitraum (Filter vor der Grenze). Alle Werte sind erfunden.
/// </summary>
public sealed class WmsTaskLineFiguresTests
{
    private static readonly DateOnly Day = new(2026, 12, 15);

    /// <summary>Höchstzahl der Ids je Aufruf im Auftragsmodul (<c>OrderWmsRules.MaxTaskIds</c>, dort nicht sichtbar).</summary>
    private const int OrderModuleMaxTaskIds = 2_000;

    private readonly WmsOrderTestKit _kit = new();
    private readonly IWmsAvailableStock _stock = Substitute.For<IWmsAvailableStock>();
    private int _taskNumber;

    public WmsTaskLineFiguresTests()
    {
        _kit.TaskInfoIs(WmsOrderTestKit.TaskId, Day);
        _kit.Serials.ListByLinesAsync(default!, default).ReturnsForAnyArgs(new List<WmsSerialRowDto>());
        _stock.GetAsync(default!, default).ReturnsForAnyArgs(new Dictionary<Guid, WmsItemStock>());
    }

    // ---- (a) Dauer ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Dauer_kommt_mit_der_Zeile_und_bleibt_beim_Aendern_der_Zeile()
    {
        var order = _kit.AddOrder((WmsOrderTestKit.SecondItemId, 2m, WmsLineTypes.Issue));
        var lineId = order.Lines[0].Id;
        // Das Portal setzt die Dauer (decHRPeriod).
        order.UpdateLine(lineId, new WmsLineInput(WmsItemId.From(WmsOrderTestKit.SecondItemId), 2m, WmsLineTypes.Issue, "Saal 1", 10m, 3.5m));

        var shown = (await GetTaskAsync()).Lines.Single().Line;
        shown.Duration.Should().Be(3.5m);

        // Die Maske ändert die Menge und schickt die gelesene Dauer zurück (FurnitureTab: furnitureCommit).
        var saved = await _kit.Service.SaveLinesAsync(
            WmsOrderTestKit.TaskId,
            [new WmsLineChangeDto(shown.LineId, new WmsLineInputDto(shown.ItemId, 4m, shown.LineTypeNumber, shown.Room, shown.UnitPrice, shown.Duration), false)],
            CancellationToken.None);

        saved.IsSuccess.Should().BeTrue();
        order.Lines.Single().Quantity.Should().Be(4m);
        order.Lines.Single().Duration.Should().Be(3.5m);
        (await GetTaskAsync()).Lines.Single().Line.Duration.Should().Be(3.5m);
    }

    [Fact]
    public async Task Zeile_ohne_Dauer_liefert_null()
    {
        _kit.AddOrder((WmsOrderTestKit.SecondItemId, 1m, WmsLineTypes.Receipt));

        (await GetTaskAsync()).Lines.Single().Line.Duration.Should().BeNull();
    }

    // ---- (b) Verfügbar -----------------------------------------------------------------------------------

    [Fact]
    public async Task Verfuegbar_ist_Bestand_minus_Reservierung_der_anderen_Zeilen()
    {
        // Bestand 10; reserviert 5 = eigene Zeile 2 + andere Aufträge 3.
        _kit.AddOrder((WmsOrderTestKit.SecondItemId, 2m, WmsLineTypes.Issue));
        StockIs(WmsOrderTestKit.SecondItemId, inStock: 10m, reserved: 5m);

        var line = (await GetTaskAsync()).Lines.Single().Line;

        line.Available.Should().Be(7m);
        await _stock.Received(1).GetAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { WmsOrderTestKit.SecondItemId })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Einlagerung_reserviert_nichts_eigenes_und_Artikel_ohne_Zahlen_hat_0()
    {
        _kit.AddOrder((WmsOrderTestKit.SecondItemId, 2m, WmsLineTypes.Receipt), (WmsOrderTestKit.ItemId, 1m, WmsLineTypes.Receipt));
        StockIs(WmsOrderTestKit.SecondItemId, inStock: 10m, reserved: 3m);

        var lines = (await GetTaskAsync()).Lines.Select(dto => dto.Line).ToList();

        lines.Single(line => line.ItemId == WmsOrderTestKit.SecondItemId).Available.Should().Be(7m);
        lines.Single(line => line.ItemId == WmsOrderTestKit.ItemId).Available.Should().Be(0m);
    }

    [Theory]
    [InlineData(WmsLineTypes.Issue, 2, 0, WmsProcessingState.Open, 2)]
    [InlineData(WmsLineTypes.Issue, 2, 0.5, WmsProcessingState.InProgress, 1.5)]
    [InlineData(WmsLineTypes.Issue, 2, 3, WmsProcessingState.Open, 0)]
    [InlineData(WmsLineTypes.Issue, 2, 0, WmsProcessingState.Completed, 0)]
    [InlineData(WmsLineTypes.Receipt, 2, 0, WmsProcessingState.Open, 0)]
    public void Eigener_offener_Rest_nur_bei_Auslagern_unter_Stand_25(int lineType, decimal quantity, decimal delivered, WmsProcessingState state, decimal expected)
    {
        WmsLineAvailability.OwnReserved(Line(lineType, quantity, delivered, state)).Should().Be(expected);
    }

    [Fact]
    public void Verfuegbar_zieht_nie_weniger_als_nichts_ab()
    {
        // Die Reservierung enthält die eigene Zeile nicht (z. B. Zahlen vor dem Speichern): andere = 0, nicht −2.
        WmsLineAvailability.Available(Line(WmsLineTypes.Issue, 2m, 0m, WmsProcessingState.Open), new WmsItemStock(4m, 0m)).Should().Be(4m);
        WmsLineAvailability.Available(Line(WmsLineTypes.Issue, 2m, 0m, WmsProcessingState.Open), new WmsItemStock(1m, 6m)).Should().Be(-3m);
    }

    // ---- (c) Etappen im Zeitraum: Filter vor der Grenze -------------------------------------------------

    [Fact]
    public async Task Etappen_geloeschter_Auftraege_verdraengen_keine_Treffer_vor_der_Grenze()
    {
        // Erster Block (200 Aufträge): der Port liefert seine Höchstzahl von 2'000 Etappen, alle aus gelöschten Aufträgen.
        // Zweiter Block: 3 Treffer. Vor dem Nachzug schnitt das Verzeichnis die ungefilterten Ids bei 2'000 ab.
        var deleted = AddClientOrders(WmsOrderLimits.MaxPortIds);
        var tasksPerOrder = WmsOrderLimits.MaxTasksPerPeriod / WmsOrderLimits.MaxPortIds;
        foreach (var orderId in deleted)
        {
            for (var index = 0; index < tasksPerOrder; index++)
            {
                AddTask(orderId, Day, isDeleted: true);
            }
        }

        var liveOrder = AddClientOrder();
        var live = Enumerable.Range(0, 3).Select(index => AddTask(liveOrder, Day.AddDays(-index % 2))).ToList();
        PortListsLikeTheOrderModule();

        var listed = await _kit.Directory.ListTasksAsync(WmsOrderTestKit.ClientId, Day.AddDays(-5), Day, false, CancellationToken.None);

        listed.Select(view => view.TaskId).Should().BeEquivalentTo(live);
        listed.Should().BeInAscendingOrder(view => view.DateFrom);
        _kit.DirectoryLog.Warnings.Should().ContainSingle(warning => warning.Contains("die Höchstzahl von 2000 Etappen", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Mehr_Treffer_als_die_Grenze_liefern_genau_die_Grenze_mit_Warnung()
    {
        // 2'000 Treffer im ersten Block (Höchstzahl des Ports), einer im zweiten: zusammen einer zu viel.
        var orders = AddClientOrders(WmsOrderLimits.MaxPortIds + 1);
        var tasksPerOrder = WmsOrderLimits.MaxTasksPerPeriod / WmsOrderLimits.MaxPortIds;
        foreach (var orderId in orders.Take(WmsOrderLimits.MaxPortIds))
        {
            for (var index = 0; index < tasksPerOrder; index++)
            {
                AddTask(orderId, Day);
            }
        }

        AddTask(orders[^1], Day);
        PortListsLikeTheOrderModule();

        var listed = await _kit.Directory.ListTasksAsync(WmsOrderTestKit.ClientId, Day, Day, false, CancellationToken.None);

        listed.Should().HaveCount(WmsOrderLimits.MaxTasksPerPeriod);
        listed.Select(view => view.TaskNumber).Should().BeInAscendingOrder();
        _kit.DirectoryLog.Warnings.Should().Contain(warning =>
            warning.Contains($"mehr als {WmsOrderLimits.MaxTasksPerPeriod} Etappen", StringComparison.Ordinal)
            && warning.Contains("aus den neuesten Lageraufträgen", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ids_mehrerer_Bloecke_werden_gemeinsam_aufgeloest()
    {
        // 401 Aufträge = drei Blöcke zu höchstens 200; je Block ein Treffer: drei Aufrufe «Ids», aber nur ein Aufruf
        // «Angaben der Etappen» am Port (vorher einer je Block).
        var orders = AddClientOrders((2 * WmsOrderLimits.MaxPortIds) + 1);
        var tasks = new[] { orders[0], orders[WmsOrderLimits.MaxPortIds], orders[^1] }.Select(orderId => AddTask(orderId, Day)).ToList();

        var listed = await _kit.Directory.ListTasksAsync(WmsOrderTestKit.ClientId, Day, Day, false, CancellationToken.None);

        listed.Select(view => view.TaskId).Should().BeEquivalentTo(tasks);
        _kit.WindowCalls.Should().HaveCount(3);
        await _kit.OrderGateway.ReceivedWithAnyArgs(1).GetTasksAsync(default!, default);
        await _kit.OrderGateway.Received(1).GetTasksAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 3), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Bis_zur_Grenze_ohne_Warnung()
    {
        var orderId = AddClientOrder();
        var tasks = Enumerable.Range(1, 3).Select(_ => AddTask(orderId, Day)).ToList();

        var listed = await _kit.Directory.ListTasksAsync(WmsOrderTestKit.ClientId, Day, Day, true, CancellationToken.None);

        listed.Select(view => view.TaskId).Should().Equal(tasks);
        _kit.DirectoryLog.Warnings.Should().BeEmpty();
    }

    // ---- Hilfen ----------------------------------------------------------------------------------------

    private async Task<WmsTaskDto> GetTaskAsync()
    {
        var handler = new GetWmsTaskHandler(_kit.Directory, _kit.Serials, _kit.ClientDirectory, _stock, new WmsOrderTestUser(WmsOrderTestKit.UserId, WmsPermissions.OrdersView));
        var result = await handler.Handle(new GetWmsTask(WmsOrderTestKit.TaskId), CancellationToken.None);
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        return result.Value;
    }

    private void StockIs(Guid itemId, decimal inStock, decimal reserved) =>
        _stock.GetAsync(default!, default).ReturnsForAnyArgs(new Dictionary<Guid, WmsItemStock> { [itemId] = new(inStock, reserved) });

    private static WmsTaskLineView Line(int lineType, decimal quantity, decimal delivered, WmsProcessingState state) =>
        new(Guid.NewGuid(), WmsOrderTestKit.TaskId, WmsOrderTestKit.ItemId, "A-100", "Vitrine", false, false, lineType, quantity, delivered, 0m, string.Empty, state, false, []);

    /// <summary>Ein weiterer Lagerauftrag des Lagerkunden ohne Etappen; liefert den Helios-Auftrag.</summary>
    private Guid AddClientOrder()
    {
        var orderId = Guid.NewGuid();
        _kit.Orders.Orders.Add(WmsOrder.Create(WmsOrderId.New(), orderId, WmsClientId.From(WmsOrderTestKit.ClientId), null, WmsOrderSource.QuickEntry, Guid.NewGuid()));
        return orderId;
    }

    /// <summary>Mehrere Lageraufträge des Lagerkunden ohne Etappen, in der Reihenfolge des Lesers.</summary>
    private List<Guid> AddClientOrders(int count) => Enumerable.Range(0, count).Select(_ => AddClientOrder()).ToList();

    /// <summary>Etappe im Lagerauftrag und beim Auftrag (Port); die Etappennummern laufen über den Test hoch.</summary>
    private Guid AddTask(Guid orderId, DateOnly dateFrom, bool isDeleted = false)
    {
        var taskId = Guid.NewGuid();
        _kit.Orders.Orders.Single(order => order.OrderId == orderId).AddTask(taskId);
        _kit.TaskInfoIs(taskId, dateFrom, isDeleted: isDeleted, orderNumber: 2_612_400, taskNumber: ++_taskNumber, orderId: orderId);
        return taskId;
    }

    /// <summary>
    /// Wie die Abfrage des Auftrags (<c>OrderWmsStore.TaskIdsQuery</c>): gelöschte Etappen fehlen (globaler Filter), Etappen
    /// gelöschter Aufträge nicht; nach Auftrag und Nummer, höchstens 2'000 je Aufruf (<c>OrderWmsRules.MaxTaskIds</c>).
    /// </summary>
    private void PortListsLikeTheOrderModule() =>
        _kit.OrderGateway.Configure().ListTaskIdsAsync(default!, default, default, default, default).ReturnsForAnyArgs(call =>
        {
            var orderIds = call.ArgAt<IReadOnlyCollection<Guid>>(0);
            var from = call.ArgAt<DateOnly>(1);
            var to = call.ArgAt<DateOnly>(2);
            return (IReadOnlyList<Guid>)_kit.TaskInfos.Values
                .Where(info => orderIds.Contains(info.OrderId) && info.DateFrom >= from && info.DateFrom <= to)
                .OrderBy(info => info.OrderId)
                .ThenBy(info => info.TaskNumber)
                .Take(OrderModuleMaxTaskIds)
                .Select(info => info.TaskId)
                .ToList();
        });
}

/// <summary>Hält die Meldungen ab «Warnung» fest (Protokoll des Verzeichnisses).</summary>
internal sealed class WmsTaskTestLogger<T> : ILogger<T>
{
    public List<string> Warnings { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        if (logLevel >= LogLevel.Warning)
        {
            Warnings.Add(formatter(state, exception));
        }
    }
}
