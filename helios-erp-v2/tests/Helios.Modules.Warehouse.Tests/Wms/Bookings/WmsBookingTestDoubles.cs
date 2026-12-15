using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;

namespace Helios.Modules.Warehouse.Tests.Wms.Bookings;

/// <summary>Seriennummern und Artikelcodes im Speicher.</summary>
internal sealed class FakeSerialNumbers : ISerialNumberRepository
{
    public List<SerialNumber> All { get; } = [];

    public List<SerialNumber> Added { get; } = [];

    /// <summary>Grösste Zahl Nummern in einem Aufruf von <see cref="FindByNumbersAsync"/>.</summary>
    public int MaxNumbersPerCall { get; private set; }

    public int ItemCodeReads { get; private set; }

    public Task<SerialNumber?> GetAsync(SerialNumberId id, CancellationToken cancellationToken) =>
        Task.FromResult(All.Find(serial => serial.Id == id));

    public Task<IReadOnlyList<SerialNumber>> GetManyAsync(IReadOnlyCollection<SerialNumberId> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SerialNumber>>(All.Where(serial => ids.Contains(serial.Id)).ToList());

    public Task<IReadOnlyList<SerialNumber>> FindByNumbersAsync(DataOrigin origin, IReadOnlyCollection<string> numbers, CancellationToken cancellationToken)
    {
        MaxNumbersPerCall = Math.Max(MaxNumbersPerCall, numbers.Count);
        return Task.FromResult<IReadOnlyList<SerialNumber>>(All.Where(serial => serial.Origin == origin && numbers.Contains(serial.Number)).ToList());
    }

    public Task<SerialNumber?> FindItemCodeAsync(Guid itemId, CancellationToken cancellationToken)
    {
        ItemCodeReads++;
        return Task.FromResult(All.Find(serial => serial.Kind == SerialKind.ItemCode && serial.ItemId == itemId));
    }

    public Task<IReadOnlyList<SerialNumber>> ListAtLocationsAsync(IReadOnlyCollection<StorageLocationId> locationIds, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SerialNumber>>(All.Where(serial => serial.LocationId is { } at && locationIds.Contains(at)).Take(take).ToList());

    public Task<IReadOnlyList<SerialJournalEntry>> ListByRentLinesAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SerialJournalEntry>>([]);

    public Task<IReadOnlyList<SerialJournalEntry>> ListJournalAsync(SerialNumberId id, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SerialJournalEntry>>(All.Where(serial => serial.Id == id).SelectMany(serial => serial.JournalEntries).Take(take).ToList());

    public Task<bool> AnyForItemAsync(Guid itemId, CancellationToken cancellationToken) =>
        Task.FromResult(All.Exists(serial => serial.ItemId == itemId));

    public void Add(SerialNumber serialNumber)
    {
        All.Add(serialNumber);
        Added.Add(serialNumber);
    }

    public void Update(SerialNumber serialNumber)
    {
    }

    public void AddJournal(SerialJournalEntry entry) => throw new InvalidOperationException("Journalzeilen werden mit der Seriennummer gespeichert.");
}

/// <summary>Vorgänge im Speicher.</summary>
internal sealed class FakeWmsBookings : IWmsBookingRepository
{
    public List<WmsBooking> All { get; } = [];

    public Task<WmsBooking?> FindAsync(Guid bookingId, CancellationToken cancellationToken) =>
        Task.FromResult(All.Find(booking => booking.BookingId == bookingId));

    public void Add(WmsBooking booking) => All.Add(booking);
}

/// <summary>Umlagerungen im Speicher.</summary>
internal sealed class FakeWmsRelocations : IWmsRelocationRepository
{
    public List<WmsRelocation> All { get; } = [];

    public Task<IReadOnlyList<WmsRelocation>> ListOpenAsync(Guid itemId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsRelocation>>(All.Where(relocation => relocation.ItemId == itemId && relocation.State == WmsRelocationState.Open).ToList());

    public Task<WmsRelocation?> FindOpenBySerialAsync(SerialNumberId serialNumberId, CancellationToken cancellationToken) =>
        Task.FromResult(All.Find(relocation => relocation.SerialNumberId == serialNumberId && relocation.State == WmsRelocationState.Open));

    public void Add(WmsRelocation relocation) => All.Add(relocation);
}

/// <summary>Lageraufträge im Speicher (nur was der Buchungsdienst braucht).</summary>
internal sealed class FakeWmsOrders : IWmsOrderRepository
{
    public List<WmsOrder> All { get; } = [];

    public Task<WmsOrder?> GetAsync(WmsOrderId id, CancellationToken cancellationToken) => Task.FromResult(All.Find(order => order.Id == id));

    public Task<WmsOrder?> GetByOrderAsync(Guid orderId, CancellationToken cancellationToken) => Task.FromResult(All.Find(order => order.OrderId == orderId));

    public Task<WmsOrder?> GetByTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(All.Find(order => order.Tasks.Any(task => task.TaskId == taskId)));

    public Task<WmsOrder?> FindByRequestAsync(Guid requestId, CancellationToken cancellationToken) => Task.FromResult<WmsOrder?>(null);

    public Task<IReadOnlyList<WmsTask>> ListLockedByAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTask>>([]);

    public Task<IReadOnlyList<WmsTask>> ListPendingStatusSyncAsync(int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTask>>([]);

    public void Add(WmsOrder order) => All.Add(order);

    public void Update(WmsOrder order)
    {
    }

    public void Remove(WmsOrder order) => All.Remove(order);

    public Task<IReadOnlyList<WmsLineType>> ListLineTypesAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<WmsLineType>>([]);

    public Task<WmsLineType?> GetLineTypeAsync(int number, CancellationToken cancellationToken) => Task.FromResult<WmsLineType?>(null);

    public void AddLineType(WmsLineType lineType)
    {
    }

    public Task<WmsTaskDocument?> GetDocumentAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult<WmsTaskDocument?>(null);

    public Task<IReadOnlyList<WmsTaskDocument>> ListDocumentsAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsTaskDocument>>([]);

    public void AddDocument(WmsTaskDocument document)
    {
    }
}

/// <summary>Kundenartikel für den Buchungsdienst.</summary>
internal sealed class FakeWmsItemReader : IWmsItemReader
{
    public Dictionary<Guid, WmsItemSummary> Items { get; } = [];

    public int MaxIdsPerCall { get; private set; }

    public Task<IReadOnlyList<WmsItemSummary>> GetManyAsync(IReadOnlyCollection<Guid> ids, string language, CancellationToken cancellationToken)
    {
        MaxIdsPerCall = Math.Max(MaxIdsPerCall, ids.Count);
        return Task.FromResult<IReadOnlyList<WmsItemSummary>>(ids.Where(Items.ContainsKey).Select(id => Items[id]).ToList());
    }
}

/// <summary>Platzcodes (WR-33).</summary>
internal sealed class FakeWmsLocationReader : IWmsLocationReader
{
    public Dictionary<string, WmsBinRef> Codes { get; } = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<WmsBinRef>> ResolveCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsBinRef>>(codes
            .Select(code => Codes.TryGetValue(code, out var bin) ? bin : new WmsBinRef(code, null, WmsRuleNames.LocationUnknown))
            .ToList());
}

/// <summary>Tracking-Grundstufen (TRK).</summary>
internal sealed class FakeTrackingJournal : IWmsTrackingJournal
{
    public List<WmsBaseStageInput> Stages { get; } = [];

    /// <summary>Gesetzt: <see cref="RecordBaseStagesAsync"/> wirft diese Ausnahme (Fehler nach der Lagerbuchung).</summary>
    public Exception? Failure { get; set; }

    public Task<int> RecordBaseStagesAsync(IReadOnlyList<WmsBaseStageInput> inputs, CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        Stages.AddRange(inputs);
        return Task.FromResult(inputs.Count);
    }

    public Task<int> CancelBaseStagesAsync(
        Guid taskId,
        TrackingDirection direction,
        IReadOnlyCollection<Guid> itemIds,
        IReadOnlyCollection<Guid> serialNumberIds,
        Guid? userId,
        CancellationToken cancellationToken) =>
        Task.FromResult(0);
}

/// <summary>Sichtbereich der Lagerkunden; <c>null</c> = alle.</summary>
internal sealed class FakeClientDirectory : IWmsClientDirectory
{
    public HashSet<Guid>? Visible { get; set; }

    /// <summary>Bekannte Lagerkunden (<see cref="GetAsync"/>); andere fehlen.</summary>
    public Dictionary<Guid, WmsClientInfo> Clients { get; } = [];

    /// <summary>Ein erfundener Lagerkunde.</summary>
    public FakeClientDirectory With(Guid clientId, bool deleted = false)
    {
        Clients[clientId] = new WmsClientInfo(
            clientId, 4711, "MUS", "Museum Muster", string.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), string.Empty, true, deleted, null);
        return this;
    }

    public Task<WmsClientInfo?> GetAsync(Guid clientId, CancellationToken cancellationToken) =>
        Task.FromResult(Clients.GetValueOrDefault(clientId));

    public Task<IReadOnlyList<WmsClientInfo>> GetManyAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsClientInfo>>([]);

    public Task<WmsClientInfo?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken) => Task.FromResult<WmsClientInfo?>(null);

    public Task<IReadOnlyList<WmsClientOption>> ListForDevicesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsClientOption>>([]);

    public Task<IReadOnlySet<Guid>?> GetVisibleClientIdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>?>(Visible);

    public Task<WmsClientPaperFacts?> GetPaperFactsAsync(Guid clientId, string language, CancellationToken cancellationToken) =>
        Task.FromResult<WmsClientPaperFacts?>(null);
}

/// <summary>Lesesicht im Speicher für die Abfragen.</summary>
internal sealed class FakeWmsBookingReadStore : IWmsBookingReadStore
{
    public List<WmsBookingView> Bookings { get; } = [];

    public List<WmsRelocationView> Relocations { get; } = [];

    public List<WmsStockView> Stock { get; } = [];

    public Dictionary<(Guid ItemId, Guid LocationId), int> SerialCounts { get; } = [];

    public List<WmsReservedView> Reserved { get; } = [];

    public (IReadOnlyCollection<Guid>? Clients, DateTimeOffset? Before, Guid? User, int Skip, int Take)? LastRelocationQuery { get; private set; }

    public Task<WmsBookingView?> FindBookingAsync(Guid bookingId, CancellationToken cancellationToken) =>
        Task.FromResult(Bookings.Find(booking => booking.BookingId == bookingId));

    public Task<(IReadOnlyList<WmsRelocationView> Rows, int Total)> ListOpenRelocationsAsync(
        IReadOnlyCollection<Guid>? clientIds,
        DateTimeOffset? startedBefore,
        Guid? userId,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        LastRelocationQuery = (clientIds, startedBefore, userId, skip, take);
        var rows = Relocations
            .Where(row => clientIds is null || (row.ClientId is { } client && clientIds.Contains(client)))
            .Where(row => startedBefore is null || row.StartedAt <= startedBefore)
            .Where(row => userId is null || row.StartedByUserId == userId)
            .OrderBy(row => row.StartedAt)
            .ToList();
        return Task.FromResult<(IReadOnlyList<WmsRelocationView>, int)>((rows.Skip(skip).Take(take).ToList(), rows.Count));
    }

    public Task<(IReadOnlyList<WmsStockView> Rows, int Total)> ListStockAsync(
        Guid clientId,
        Guid? itemId,
        Guid? locationId,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var rows = Stock
            .Where(row => itemId is null || row.ItemId == itemId)
            .Where(row => locationId is null || row.LocationId == locationId)
            .ToList();
        return Task.FromResult<(IReadOnlyList<WmsStockView>, int)>((rows.Skip(skip).Take(take).ToList(), rows.Count));
    }

    public Task<IReadOnlyDictionary<(Guid ItemId, Guid LocationId), int>> CountSerialsAsync(
        IReadOnlyCollection<Guid> itemIds,
        IReadOnlyCollection<Guid> locationIds,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<(Guid ItemId, Guid LocationId), int>>(SerialCounts
            .Where(pair => itemIds.Contains(pair.Key.ItemId) && locationIds.Contains(pair.Key.LocationId))
            .ToDictionary(pair => pair.Key, pair => pair.Value));

    public Task<IReadOnlyList<WmsReservedView>> ListReservedAsync(Guid clientId, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WmsReservedView>>(Reserved.Take(take).ToList());
}
