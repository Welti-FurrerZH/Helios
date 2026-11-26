using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Employees;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Tablet.Tests.Outbound.Fakes;

// Ersatz für Datenbank und Ports in den Tests des Ausgangs (Paket X3). Die Speicher im Arbeitsspeicher
// verhalten sich wie die Repositories von X1: verfolgte Objekte sind dieselben Instanzen, Abfragen
// nach Zustand sehen den aktuellen Stand.

/// <summary>Uhr, die der Test stellt.</summary>
public sealed class FakeClock : IDateTimeProvider
{
    private static readonly TimeZoneInfo _swiss = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public FakeClock(DateTime utcNow) => Now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);

    public DateTime Now { get; set; }

    public DateTimeOffset UtcNow => new(DateTime.SpecifyKind(Now, DateTimeKind.Utc));

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);

    public TimeZoneInfo SwissTimeZone => _swiss;

    public DateTimeOffset NowInSwitzerland => TimeZoneInfo.ConvertTime(UtcNow, _swiss);

    public void Advance(TimeSpan span) => Now = Now.Add(span);
}

/// <summary>Angemeldeter Benutzer mit festen Rechten.</summary>
public sealed class FakeCurrentUser(params string[] permissions) : ICurrentUser
{
    public UserId? Id { get; } = new UserId(Guid.Parse("0f0f0f0f-0000-4000-8000-000000000001"));

    public string? UserName => "test";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions { get; } = permissions;

    public bool HasPermission(string permission) => Permissions.Contains(permission);
}

/// <summary>Mandant des Scopes, den der Test stellt.</summary>
public sealed class FakeTenantContext(Guid tenantId) : ITenantContext
{
    public Guid Tenant { get; set; } = tenantId;

    public TenantId CurrentTenant => HasTenant ? new TenantId(Tenant) : throw new InvalidOperationException("Kein Mandant gesetzt.");

    public bool HasTenant => Tenant != Guid.Empty;

    public IDisposable BeginScope(TenantId tenantId)
    {
        var previous = Tenant;
        Tenant = tenantId.Value;
        return new Restore(() => Tenant = previous);
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}

/// <summary>
/// Ein Speicher, dessen neue Zeilen wie verfolgte Zeilen eines <c>DbContext</c> erst mit dem Speichern
/// gelten (<see cref="FakeUnitOfWork.Tracked"/>).
/// </summary>
public interface IFakeTrackedStore
{
    /// <summary>Verletzt eine ungespeicherte Zeile einen eindeutigen Index?</summary>
    bool ViolatesUniqueIndex();

    /// <summary>Gespeichert: Die neuen Zeilen gelten.</summary>
    void AcceptChanges();

    /// <summary>Verworfen (<c>ChangeTracker.Clear</c>): Die neuen Zeilen entfallen.</summary>
    void RejectChanges();
}

/// <summary>
/// Zählt die Speichervorgänge. Ahmt auf Wunsch einen <c>DbContext</c> mit einer fehlerhaften, verfolgten
/// Zeile nach: Ist <see cref="FailWhen"/> einmal erfüllt oder verletzt ein Speicher aus
/// <see cref="Tracked"/> einen eindeutigen Index, scheitert jedes Speichern, bis
/// <see cref="DiscardUnsaved"/> die Änderungen verwirft (dann läuft <see cref="OnDiscard"/>).
/// </summary>
public sealed class FakeUnitOfWork : ITabletUnitOfWork, IOutboundChangeReset
{
    /// <summary>Speicher, deren neue Zeilen erst mit dem Speichern gelten.</summary>
    public List<IFakeTrackedStore> Tracked { get; } = [];

    public int Saves { get; private set; }

    public int Discards { get; private set; }

    public Func<bool>? FailWhen { get; set; }

    public Action? OnDiscard { get; set; }

    public bool Poisoned { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        if (!Poisoned && (FailWhen?.Invoke() == true || Tracked.Any(store => store.ViolatesUniqueIndex())))
        {
            Poisoned = true;
            FailWhen = null;
        }

        if (Poisoned)
        {
            throw new InvalidOperationException("Speichern gescheitert (Test): doppelter Schlüssel im eindeutigen Index.");
        }

        foreach (var store in Tracked)
        {
            store.AcceptChanges();
        }

        Saves++;
        return Task.FromResult(0);
    }

    public int DiscardUnsaved()
    {
        Discards++;
        foreach (var store in Tracked)
        {
            store.RejectChanges();
        }

        if (Poisoned)
        {
            Poisoned = false;
            OnDiscard?.Invoke();
        }

        return 0;
    }
}

public sealed class InMemoryRuns : ITabletRunRepository
{
    private int _next = 200_000;

    public List<TabletRun> Items { get; } = [];

    public Task<int> NextRunNumberAsync(CancellationToken cancellationToken) => Task.FromResult(_next++);

    public Task AddAsync(TabletRun run, CancellationToken cancellationToken)
    {
        Items.Add(run);
        return Task.CompletedTask;
    }

    public void Update(TabletRun run)
    {
    }

    public Task<TabletRun?> FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Items.FirstOrDefault(run => run.Id == id));

    public Task<TabletRun?> FindScheduledAsync(int kind, DateOnly businessDate, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(run => run.Trigger == TabletRunTriggers.Schedule && run.Kind == kind && run.BusinessDate == businessDate));

    public Task<IReadOnlyList<TabletRun>> ListByStateAsync(int state, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletRun>>(Items.Where(run => run.State == state).ToList());

    public Task<IReadOnlyDictionary<Guid, int>> GetRunNumbersAsync(IReadOnlyList<Guid> runIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(Items.Where(run => runIds.Contains(run.Id)).ToDictionary(run => run.Id, run => run.RunNumber));

    public Task<TabletPage<TabletRun>> ListAsync(TabletRunFilter filter, int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult(new TabletPage<TabletRun>(Items.Skip(skip).Take(take).ToList(), Items.Count));
}

public sealed class InMemoryFiles : ITabletOutboundFileRepository
{
    private int _next = 200_001;

    public List<TabletOutboundFile> Items { get; } = [];

    public Task<int> NextFileNumberAsync(CancellationToken cancellationToken) => Task.FromResult(_next++);

    public Task AddAsync(TabletOutboundFile file, CancellationToken cancellationToken)
    {
        Items.Add(file);
        return Task.CompletedTask;
    }

    public void Update(TabletOutboundFile file)
    {
    }

    public Task<TabletOutboundFile?> FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Items.FirstOrDefault(file => file.Id == id));

    public Task<TabletOutboundFile?> FindByNameAsync(string fileName, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(file => file.FileName == fileName));

    public Task<IReadOnlyList<TabletOutboundFile>> ListByStateAsync(IReadOnlyList<int> states, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletOutboundFile>>(Items.Where(file => states.Contains(file.State)).OrderBy(file => file.FileNumber).ToList());

    public Task<IReadOnlyList<string>> ListOpenFileNamesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(Items
            .Where(file => !file.IsDryRun && file.State is TabletOutboundFileStates.Written or TabletOutboundFileStates.Stuck)
            .Select(file => file.FileName)
            .ToList());

    public Task<int> ClearContentAsync(DateTime writtenBefore, CancellationToken cancellationToken)
    {
        var old = Items.Where(file => file.Content is not null && file.WrittenAt is { } at && at < writtenBefore).ToList();
        foreach (var file in old)
        {
            file.ClearContent();
        }

        return Task.FromResult(old.Count);
    }

    public Task<TabletPage<TabletOutboundFileSummary>> ListSummariesAsync(IReadOnlyList<int>? states, int skip, int take, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

public sealed class InMemoryTransfers : ITabletTaskTransferRepository
{
    public List<TabletTaskTransfer> Items { get; } = [];

    public Task AddAsync(TabletTaskTransfer transfer, CancellationToken cancellationToken)
    {
        Items.Add(transfer);
        return Task.CompletedTask;
    }

    public void Update(TabletTaskTransfer transfer)
    {
    }

    public Task<TabletTaskTransfer?> FindByTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(transfer => transfer.TaskId == taskId));

    public Task<TabletTaskTransfer?> FindByExternalOrderIdAsync(string externalOrderId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(transfer => transfer.ExternalOrderId == externalOrderId));

    public Task<IReadOnlyList<TabletTaskTransfer>> ListByTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletTaskTransfer>>(Items.Where(transfer => taskIds.Contains(transfer.TaskId)).ToList());

    public Task<IReadOnlyList<TabletTaskTransfer>> ListPendingAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletTaskTransfer>>(Items.Where(transfer => transfer.IsPending).ToList());
}

public sealed class InMemoryEvents : ITabletEventRepository
{
    public List<TabletTransferEvent> Items { get; } = [];

    public Task AddAsync(TabletTransferEvent transferEvent, CancellationToken cancellationToken)
    {
        Items.Add(transferEvent);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TabletTransferEvent>> ListByTaskAsync(Guid taskId, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TabletTransferEvent>>(Items.Where(entry => entry.TaskId == taskId).Reverse().Take(take).ToList());

    public Task<TabletPage<TabletTransferEvent>> ListByRunAsync(Guid runId, int skip, int take, CancellationToken cancellationToken)
    {
        var items = Items.Where(entry => entry.RunId == runId).ToList();
        return Task.FromResult(new TabletPage<TabletTransferEvent>(items.Skip(skip).Take(take).ToList(), items.Count));
    }

    public IReadOnlyList<TabletTransferEvent> OfKind(int kind) => Items.Where(entry => entry.Kind == kind).ToList();
}

/// <summary>
/// Wie <c>KnownEmployeeNumberStore</c> über einem <c>DbContext</c>: Neue Nummern gelten erst nach dem
/// Speichern (<see cref="FakeUnitOfWork.Tracked"/>), beide Methoden sehen nur gespeicherte Nummern. Liegt
/// eine Nummer beim Speichern doppelt vor, scheitert es wie am eindeutigen Index (tenant_id, number).
/// Bewusst strenger als ein Store, der auch <c>Local</c> prüft: Der Ausgang darf sich darauf nicht verlassen.
/// </summary>
public sealed class InMemoryKnownNumbers : IKnownEmployeeNumbers, IFakeTrackedStore
{
    private readonly List<KnownEmployeeNumber> _added = [];

    /// <summary>Gespeicherte Nummern.</summary>
    public Dictionary<int, KnownEmployeeNumber> Items { get; } = [];

    /// <summary>Angelegte, noch nicht gespeicherte Nummern (auch doppelte).</summary>
    public IReadOnlyList<KnownEmployeeNumber> Added => _added;

    public Task<IReadOnlyList<int>> FindUnknownAsync(IReadOnlyCollection<int> numbers, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<int>>(numbers.Where(number => number > 0 && !Items.ContainsKey(number)).Distinct().Order().ToList());

    public Task MarkSentAsync(IReadOnlyCollection<int> numbers, DateTime sentAt, CancellationToken cancellationToken)
    {
        foreach (var number in numbers.Where(number => number > 0).Distinct())
        {
            if (Items.TryGetValue(number, out var known))
            {
                known.Touch(sentAt);
            }
            else
            {
                _added.Add(KnownEmployeeNumber.Create(Guid.NewGuid(), number, sentAt));
            }
        }

        return Task.CompletedTask;
    }

    public bool ViolatesUniqueIndex() =>
        _added.GroupBy(entry => entry.Number).Any(group => group.Count() > 1) || _added.Any(entry => Items.ContainsKey(entry.Number));

    public void AcceptChanges()
    {
        foreach (var entry in _added)
        {
            Items[entry.Number] = entry;
        }

        _added.Clear();
    }

    public void RejectChanges() => _added.Clear();
}

/// <summary>Schlüsselspeicher wie <c>ExternalKeyStore</c>: alter Schlüssel, sonst Zähler; ohne Zähler eine Ausnahme mit Regelname.</summary>
public sealed class InMemoryExternalKeys : IExternalKeys, IExternalKeyLookup
{
    public Dictionary<(int Kind, Guid EntityId), (int Key, bool IsLegacy)> Keys { get; } = [];

    public Dictionary<int, int> Counters { get; } = [];

    public Task<int> ResolveAsync(int kind, Guid entityId, int? legacyId, CancellationToken cancellationToken)
    {
        if (Keys.TryGetValue((kind, entityId), out var existing))
        {
            return Task.FromResult(existing.Key);
        }

        int key;
        var isLegacy = legacyId is > 0;
        if (isLegacy)
        {
            key = legacyId!.Value;
        }
        else if (Counters.TryGetValue(kind, out var next))
        {
            key = next;
            Counters[kind] = next + 1;
        }
        else
        {
            throw new InvalidOperationException($"{TabletRules.KeysCounterMissing}: Für die Schlüsselart {kind} ist kein Zähler eingerichtet.");
        }

        if (!ExternalKeyRules.IsValidKey(kind, key))
        {
            throw new InvalidOperationException($"{TabletRules.KeysVehicleRange}: Der Schlüssel passt nicht zur Art {kind}.");
        }

        Keys[(kind, entityId)] = (key, isLegacy);
        return Task.FromResult(key);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ResolveManyAsync(int kind, IReadOnlyList<(Guid EntityId, int? LegacyId)> entities, CancellationToken cancellationToken)
    {
        if (entities.Count > 200)
        {
            throw new ArgumentException("Höchstens 200 je Aufruf.", nameof(entities));
        }

        var result = new Dictionary<Guid, int>();
        foreach (var (entityId, legacyId) in entities)
        {
            result[entityId] = await ResolveAsync(kind, entityId, legacyId, cancellationToken);
        }

        return result;
    }

    public Task<IReadOnlyDictionary<Guid, int>> FindKeysAsync(int kind, IReadOnlyList<Guid> entityIds, CancellationToken cancellationToken)
    {
        if (entityIds.Count > 200)
        {
            throw new ArgumentException("Höchstens 200 je Aufruf.", nameof(entityIds));
        }

        return Task.FromResult<IReadOnlyDictionary<Guid, int>>(Keys
            .Where(entry => entry.Key.Kind == kind && entityIds.Contains(entry.Key.EntityId))
            .ToDictionary(entry => entry.Key.EntityId, entry => entry.Value.Key));
    }

    public Task<Guid?> FindEntityAsync(int kind, int externalKey, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(Keys.Where(entry => entry.Key.Kind == kind && entry.Value.Key == externalKey).Select(entry => (Guid?)entry.Key.EntityId).FirstOrDefault());

    public Task<IReadOnlyDictionary<int, Guid>> FindEntitiesAsync(int kind, IReadOnlyList<int> externalKeys, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<int, Guid>>(Keys
            .Where(entry => entry.Key.Kind == kind && externalKeys.Contains(entry.Value.Key))
            .ToDictionary(entry => entry.Value.Key, entry => entry.Key.EntityId));

    public Task<IReadOnlyDictionary<int, int>> GetCountersAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>(Counters));

    public Task SetCounterAsync(int kind, int nextValue, CancellationToken cancellationToken)
    {
        if ((kind is ExternalKeyKinds.Vehicle or ExternalKeyKinds.AgencyVehicle) && nextValue >= ExternalKeyRules.VehicleKeyLimit)
        {
            throw new InvalidOperationException($"{TabletRules.KeysVehicleRange}: Fahrzeugschlüssel bleiben unter 100000.");
        }

        Counters[kind] = Math.Max(nextValue, Counters.GetValueOrDefault(kind));
        return Task.CompletedTask;
    }

    /// <summary>Richtet alle Zähler ein (Einführung erfolgt).</summary>
    public InMemoryExternalKeys WithCounters()
    {
        Counters[ExternalKeyKinds.Vehicle] = 900;
        Counters[ExternalKeyKinds.AgencyVehicle] = 500;
        Counters[ExternalKeyKinds.Item] = 60_000;
        Counters[ExternalKeyKinds.Assignment] = 8_000_000;
        return this;
    }
}

/// <summary>Etappen des Auftrags im Arbeitsspeicher.</summary>
public sealed class FakeOrderSource : ITabletOrderSource
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, TabletTaskSource> Tasks { get; } = [];

    public bool FailReads { get; set; }

    public void Put(TabletTaskSource task) => Tasks[task.TaskId] = task;

    public void SetStatus(Guid taskId, int transferStatus) => Tasks[taskId] = Tasks[taskId] with { TransferStatus = transferStatus };

    public Task<Result<IReadOnlyList<Guid>>> ListMarkedTaskIdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(FailReads
            ? Result.Fail<IReadOnlyList<Guid>>(IntegrationErrors.Unavailable("test"))
            : Result.Ok<IReadOnlyList<Guid>>(Tasks.Values.Where(task => task.TransferStatus == TabletTransferStatuses.Marked).Select(task => task.TaskId).ToList()));

    public Task<Result<IReadOnlyList<TabletTaskSource>>> GetTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count > 200)
        {
            throw new ArgumentException("Höchstens 200 je Aufruf.", nameof(taskIds));
        }

        return Task.FromResult(FailReads
            ? Result.Fail<IReadOnlyList<TabletTaskSource>>(IntegrationErrors.Unavailable("test"))
            : Result.Ok<IReadOnlyList<TabletTaskSource>>(taskIds.Where(Tasks.ContainsKey).Select(id => Tasks[id]).ToList()));
    }

    public Task<Result<TabletTaskState?>> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken)
    {
        var task = Tasks.Values.FirstOrDefault(candidate => candidate.OrderNumber == orderNumber && candidate.TaskNumber == taskNumber);
        return Task.FromResult(Result.Ok<TabletTaskState?>(task is null
            ? null
            : new TabletTaskState(task.TaskId, task.OrderNumber, task.TaskNumber, task.DateFrom, task.DateTo, task.TransferStatus, task.Customer.Name, [], [], [])));
    }

    public Task<Result<IReadOnlyList<Guid>>> ListAutoCloseTaskIdsAsync(DateOnly upTo, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<Guid>>(Tasks.Values
            .Where(task => task.TransferStatus == TabletTransferStatuses.Marked && task.DateFrom <= upTo)
            .Select(task => task.TaskId)
            .ToList()));
}

/// <summary>Schreibt den Übertragungsstatus in die Etappen von <see cref="FakeOrderSource"/>.</summary>
public sealed class FakeOrderWriter(FakeOrderSource source) : ITabletOrderWriter
{
    public bool IsAvailable { get; set; } = true;

    public bool Fail { get; set; }

    public List<TabletStatusChange> Changes { get; } = [];

    public Task<Result<int>> SetTransferStatusAsync(IReadOnlyList<TabletStatusChange> changes, CancellationToken cancellationToken)
    {
        if (Fail)
        {
            return Task.FromResult(Result.Fail<int>(IntegrationErrors.Unavailable("test")));
        }

        if (changes.Count > 200)
        {
            throw new ArgumentException("Höchstens 200 je Aufruf.", nameof(changes));
        }

        var changed = 0;
        foreach (var change in changes)
        {
            Changes.Add(change);
            if (!source.Tasks.TryGetValue(change.TaskId, out var task))
            {
                continue;
            }

            if (change.OnlyIfIn is { Count: > 0 } allowed && !allowed.Contains(task.TransferStatus))
            {
                continue;
            }

            source.SetStatus(change.TaskId, change.NewStatus);
            changed++;
        }

        return Task.FromResult(Result.Ok(changed));
    }

    public Task<Result<TabletBookingResult>> ApplyReturnAsync(TabletBooking booking, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

public sealed class FakeResourceSource : ITabletResourceSource
{
    public bool IsAvailable { get; set; } = true;

    public List<TabletEmployeeSource> Employees { get; } = [];

    public List<TabletVehicleSource> Vehicles { get; } = [];

    public Task<Result<IReadOnlyList<TabletEmployeeSource>>> ListEmployeesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletEmployeeSource>>(Employees.ToList()));

    public Task<Result<IReadOnlyList<TabletVehicleSource>>> ListVehiclesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletVehicleSource>>(Vehicles.ToList()));

    public Task<Result<TabletResourceMatches>> FindAsync(TabletResourceLookup lookup, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(TabletResourceMatches.None));
}

public sealed class FakeItemSource : ITabletItemSource
{
    public bool IsAvailable { get; set; } = true;

    public List<TabletItemSource> Items { get; } = [];

    public Task<Result<IReadOnlyList<TabletItemSource>>> ListItemsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletItemSource>>(Items.ToList()));

    public Task<Result<IReadOnlyList<TabletItemSource>>> FindAsync(IReadOnlyList<int> legacyIds, IReadOnlyList<string> numbers, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletItemSource>>([]));
}

/// <summary>Ordner, dessen nächstes Schreiben bzw. Löschen scheitern kann (sonst wie der innere Ordner).</summary>
public sealed class FlakyTabletFolder(ITabletFolder inner) : ITabletFolder
{
    public Exception? FailNextWrite { get; set; }

    public Exception? FailNextDelete { get; set; }

    /// <summary>
    /// Abbruch des Dienstes gleich nachdem eine <c>*.xml</c> sichtbar wurde (Schreiben oder Umbenennen
    /// gelungen, Zustand noch nicht gespeichert).
    /// </summary>
    public bool CancelAfterVisibleXml { get; set; }

    public int Writes { get; private set; }

    public Task<IReadOnlyList<TabletFolderEntry>> ListAsync(TabletFolderKind folder, CancellationToken cancellationToken) =>
        inner.ListAsync(folder, cancellationToken);

    public Task WriteAtomicAsync(TabletFolderKind folder, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (FailNextWrite is { } failure)
        {
            FailNextWrite = null;
            throw failure;
        }

        Writes++;
        return VisibleAsync(inner.WriteAtomicAsync(folder, fileName, content, cancellationToken), fileName);
    }

    public Task<byte[]?> TryReadStableAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken) =>
        inner.TryReadStableAsync(folder, fileName, cancellationToken);

    public Task MoveAsync(TabletFolderKind from, string fileName, TabletFolderKind to, string targetName, CancellationToken cancellationToken) =>
        VisibleAsync(inner.MoveAsync(from, fileName, to, targetName, cancellationToken), targetName);

    public Task DeleteAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken)
    {
        if (FailNextDelete is { } failure)
        {
            FailNextDelete = null;
            throw failure;
        }

        return inner.DeleteAsync(folder, fileName, cancellationToken);
    }

    private async Task VisibleAsync(Task operation, string name)
    {
        await operation;
        if (CancelAfterVisibleXml && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            CancelAfterVisibleXml = false;
            throw new OperationCanceledException("Der Dienst wird beendet (Test).");
        }
    }
}
