#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Wms.Reports;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Reports;

/// <summary>Lesespeicher der Listen im Speicher; rechnet wie die Abfragen (Filter, Gruppen, Grenze + 1). Alle Werte erfunden.</summary>
internal sealed class FakeReportStore : IWmsReportStore
{
    public List<WmsReportClientRow> Clients { get; } = [];

    public Dictionary<Guid, List<WmsReportItemRow>> Items { get; } = [];

    public List<(Guid ClientId, WmsReportSerialRow Serial, SerialKind Kind)> Serials { get; } = [];

    public List<(Guid ClientId, Guid ItemId, SerialMove Move, SerialState State, WmsBookingKind? Booking, DateTimeOffset At)> Journal { get; } = [];

    public List<(Guid ItemId, StockMovementKind Kind, WmsBookingKind? Booking, int RelocationText, decimal Quantity, DateOnly ValueDate, bool Inventory)> Movements { get; } = [];

    public Dictionary<Guid, decimal> Stock { get; } = [];

    public List<(Guid ClientId, WmsReportRelocationCount Count)> Relocations { get; } = [];

    public List<WmsReportJournalRow> JournalRows { get; } = [];

    public List<(Guid ClientId, WmsReportSerialStatusRow Row)> Status { get; } = [];

    public Dictionary<Guid, Guid> LineTasks { get; } = [];

    public List<(Guid ClientId, WmsReportIssuedRow Row)> Issued { get; } = [];

    public List<(Guid ClientId, WmsReportOpenLineRow Row)> OpenLines { get; } = [];

    public int JournalSumCalls { get; private set; }

    public Task<IReadOnlyList<WmsReportClientRow>> ClientsAsync(IReadOnlyCollection<Guid>? clientIds, CancellationToken cancellationToken) =>
        Done<WmsReportClientRow>(Clients.Where(client => clientIds is null || clientIds.Contains(client.Id)).OrderBy(client => client.Number));

    public Task<IReadOnlyList<WmsReportItemRow>> ItemsAsync(Guid clientId, bool includeDeleted, CancellationToken cancellationToken) =>
        Done<WmsReportItemRow>(Items.GetValueOrDefault(clientId, []).Where(item => includeDeleted || !item.IsDeleted));

    public Task<IReadOnlyList<WmsReportSerialGroupRow>> SerialGroupsAsync(Guid clientId, IReadOnlyCollection<SerialState> states, int limit, CancellationToken cancellationToken) =>
        Done<WmsReportSerialGroupRow>(Serials
            .Where(entry => entry.ClientId == clientId && entry.Kind == SerialKind.Serial && states.Contains(entry.Serial.State))
            .GroupBy(entry => (entry.Serial.ItemId, entry.Serial.LocationId))
            .Select(group => new WmsReportSerialGroupRow(group.Key.ItemId, group.Key.LocationId, group.Count()))
            .Take(limit + 1));

    public Task<IReadOnlyList<WmsReportSerialRow>> SerialsAsync(Guid clientId, IReadOnlyCollection<SerialState>? states, bool withLocationOnly, int limit, CancellationToken cancellationToken) =>
        Done<WmsReportSerialRow>(Serials
            .Where(entry => entry.ClientId == clientId && entry.Kind == SerialKind.Serial)
            .Where(entry => states is not { Count: > 0 } || states.Contains(entry.Serial.State))
            .Where(entry => !withLocationOnly || entry.Serial.LocationId is not null)
            .Select(entry => entry.Serial)
            .Take(limit + 1));

    public Task<IReadOnlyList<WmsReportSerialRow>> SerialsByIdAsync(IReadOnlyCollection<Guid> serialIds, CancellationToken cancellationToken) =>
        Done<WmsReportSerialRow>(Serials.Where(entry => serialIds.Contains(entry.Serial.SerialId)).Select(entry => entry.Serial));

    public Task<IReadOnlyList<WmsReportJournalSum>> JournalSumsAsync(Guid clientId, DateTimeOffset? fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        JournalSumCalls++;
        return Done<WmsReportJournalSum>(Journal
            .Where(entry => entry.ClientId == clientId && entry.At < toUtc && (fromUtc is null || entry.At >= fromUtc))
            .GroupBy(entry => (entry.ItemId, entry.Move, entry.State, entry.Booking))
            .Select(group => new WmsReportJournalSum(group.Key.ItemId, group.Key.Move, group.Key.State, group.Key.Booking, group.Count())));
    }

    public Task<IReadOnlyList<WmsReportMovementSum>> MovementSumsAsync(IReadOnlyCollection<Guid> itemIds, DateOnly? from, DateOnly to, CancellationToken cancellationToken) =>
        Done<WmsReportMovementSum>(Movements
            .Where(entry => itemIds.Contains(entry.ItemId) && entry.ValueDate <= to && (from is null || entry.ValueDate >= from))
            .GroupBy(entry => (entry.ItemId, entry.Kind, entry.Booking, entry.RelocationText, entry.Inventory))
            .Select(group => new WmsReportMovementSum(group.Key.ItemId, group.Key.Kind, group.Key.Booking, group.Key.RelocationText, group.Sum(entry => entry.Quantity), group.Key.Inventory)));

    public Task<IReadOnlyDictionary<Guid, decimal>> StockAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(Stock.Where(entry => itemIds.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value));

    public Task<IReadOnlyList<WmsReportRelocationCount>> RelocationCountsAsync(Guid clientId, int limit, CancellationToken cancellationToken) =>
        Done<WmsReportRelocationCount>(Relocations.Where(entry => entry.ClientId == clientId && entry.Count.Count % 2 != 0).Select(entry => entry.Count).Take(limit + 1));

    public Task<IReadOnlyList<WmsReportJournalRow>> JournalOfSerialsAsync(IReadOnlyCollection<Guid> serialIds, int limit, CancellationToken cancellationToken) =>
        Done<WmsReportJournalRow>(JournalRows.Where(row => serialIds.Contains(row.SerialId)).OrderBy(row => row.SerialId).ThenBy(row => row.CreatedAt).Take(limit + 1));

    public Task<IReadOnlyList<WmsReportSerialStatusRow>> SerialStatusAsync(Guid clientId, int limit, CancellationToken cancellationToken) =>
        Done<WmsReportSerialStatusRow>(Status.Where(entry => entry.ClientId == clientId).Select(entry => entry.Row).Take(limit + 1));

    public Task<IReadOnlyDictionary<Guid, Guid>> TasksOfLinesAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(LineTasks.Where(entry => lineIds.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value));

    public Task<IReadOnlyDictionary<Guid, Guid>> LinesOfTasksAsync(IReadOnlyCollection<Guid> taskIds, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(LineTasks.Where(entry => taskIds.Contains(entry.Value)).Take(limit + 1).ToDictionary(entry => entry.Key, entry => entry.Value));

    public Task<IReadOnlyList<WmsReportIssuedRow>> IssuedSerialsAsync(Guid clientId, IReadOnlyCollection<Guid> lineIds, int limit, CancellationToken cancellationToken) =>
        Done<WmsReportIssuedRow>(Issued.Where(entry => entry.ClientId == clientId && lineIds.Contains(entry.Row.OrderLineId)).Select(entry => entry.Row).Take(limit + 1));

    public Task<IReadOnlyList<WmsReportOpenLineRow>> OpenIssueLinesAsync(Guid clientId, IReadOnlyCollection<Guid> itemIds, int limit, CancellationToken cancellationToken) =>
        Done<WmsReportOpenLineRow>(OpenLines
            .Where(entry => entry.ClientId == clientId && itemIds.Contains(entry.Row.ItemId) && entry.Row.Quantity > entry.Row.DeliveredQuantity)
            .Select(entry => entry.Row)
            .Take(limit + 1));

    private static Task<IReadOnlyList<T>> Done<T>(IEnumerable<T> rows) => Task.FromResult<IReadOnlyList<T>>(rows.ToList());
}

/// <summary>Erfundene Daten und Hilfen der Listen-Tests.</summary>
internal static class ReportTestData
{
    public static readonly Guid ClientK = Guid.Parse("0e000000-0000-4000-8000-0000000000c1");
    public static readonly Guid ClientL = Guid.Parse("0e000000-0000-4000-8000-0000000000c2");

    public static Guid Id(int value) => new(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"0e000000-0000-4000-8000-{value:D12}"));

    public static WmsReportItemRow ItemRow(int id, string number, bool serials = true, bool accessories = false, bool deleted = false) =>
        new(Id(id), number, "Artikel " + number, serials, accessories, deleted, "rot", "Holz", 40m, 120m, 75.5m);

    public static WmsReportSerialRow Serial(int id, int item, SerialState state, int? location) =>
        new(Id(id), "SN" + id, Id(item), state, location is { } bin ? Id(bin) : null);

    public static WmsReportFilter Client(Guid? clientId = null) => new(clientId ?? ClientK, false, null, null, null, null, null, null);

    public static WmsReportFilter AtDate(DateOnly date) => Client() with { Date = date };

    public static WmsReportFilter Period(DateOnly from, DateOnly to) => Client() with { From = from, To = to };

    /// <summary>Pfade der Fächer «‹Id›» → Pfad; der Benutzer sieht alles (Bereiche nicht angeschlossen).</summary>
    public static WmsReportLocations LocationPaths(params (int Bin, string Path)[] bins)
    {
        var codes = Substitute.For<IWmsLocationCodes>();
        codes.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var wanted = call.Arg<IReadOnlyCollection<Guid>>();
            IReadOnlyDictionary<Guid, WmsLocationCodeInfo> found = bins
                .Where(bin => wanted.Contains(Id(bin.Bin)))
                .ToDictionary(bin => Id(bin.Bin), bin => new WmsLocationCodeInfo(Id(bin.Bin), StorageLocationKind.Bin, bin.Path, "01-00", string.Empty, bin.Path, null, true, false));
            return Task.FromResult(found);
        });
        var names = Substitute.For<IWarehouseNames>();
        names.IsAvailable.Returns(false);
        return new WmsReportLocations(codes, Substitute.For<IWarehouseTreeReader>(), names, Substitute.For<ICurrentUser>());
    }

    public static WmsTaskView TaskView(int id, int orderNumber, int taskNumber, DateOnly date, bool deleted = false, string title = "Umzug", long dossier = 555L) => new(
        Id(id), Id(id + 1000), orderNumber, taskNumber, "Etappe " + taskNumber, date, true, 1, title, string.Empty, string.Empty,
        null, null, dossier, "Gebäude Nord", deleted, ClientK, "Museum Muster", null, null, null, null);

    public static IWmsTaskDirectory Tasks(params WmsTaskView[] tasks)
    {
        var directory = Substitute.For<IWmsTaskDirectory>();
        directory.GetTasksAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Views(tasks.Where(task => call.Arg<IReadOnlyCollection<Guid>>().Contains(task.TaskId))));
        directory.ListTasksAsync(Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => Views(tasks.Where(task => !task.IsDeleted
                && task.ClientId == call.ArgAt<Guid>(0)
                && task.DateFrom >= call.ArgAt<DateOnly>(1)
                && task.DateFrom <= call.ArgAt<DateOnly>(2)
                && (!call.ArgAt<bool>(3) || task.ShowInScheduling))));
        directory.ListLineTypesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WmsLineTypeView>>([new WmsLineTypeView(1, "A", "Auslagern", true, false), new WmsLineTypeView(2, "E", "Einlagern", false, true)]));
        return directory;
    }

    public static WmsReportSettings Settings(int maxRows = 100_000) => new() { MaxExportRows = maxRows };

    public static IDateTimeProvider Clock() => new Rental.Integration.RentTestClock();

    private static Task<IReadOnlyList<WmsTaskView>> Views(IEnumerable<WmsTaskView> rows) => Task.FromResult<IReadOnlyList<WmsTaskView>>(rows.ToList());
}
#endif
