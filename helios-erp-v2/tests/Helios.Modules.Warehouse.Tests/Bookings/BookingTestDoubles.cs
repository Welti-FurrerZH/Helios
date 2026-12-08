using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>
/// Bestände und Bewegungen im Speicher für die Buchungen (Paket LB). Wie bei EF (verfolgt) liefern die Abfragen
/// dieselben Instanzen; Hinzugefügtes ist sofort sichtbar. Prüft die Grenze von 500 Ids je Aufruf.
/// </summary>
internal sealed class BookingStock : IStockRepository
{
    public List<StockBalance> Balances { get; } = [];

    public List<StockMovement> Movements { get; } = [];

    public List<StockBalance> Removed { get; } = [];

    public int MaxIdsPerCall { get; private set; }

    public StockBalance Put(StorageLocation location, Guid itemId, decimal quantity)
    {
        var balance = StockBalance.Open(StockBalanceId.New(), location.Id, itemId, quantity, new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero));
        Balances.Add(balance);
        return balance;
    }

    public decimal QuantityAt(StorageLocation location, Guid itemId) =>
        Balances.Where(balance => balance.LocationId == location.Id && balance.ItemId == itemId).Sum(balance => balance.Quantity);

    public Task<IReadOnlyList<StockBalance>> ListAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default)
    {
        Track(locationIds.Count);
        return Task.FromResult<IReadOnlyList<StockBalance>>(Balances.Where(balance => locationIds.Contains(balance.LocationId)).ToList());
    }

    public Task<IReadOnlyList<StockBalance>> ListOfItemAsync(Guid itemId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockBalance>>(Balances.Where(balance => balance.ItemId == itemId).ToList());

    public Task<IReadOnlyList<StockBalance>> ListOfItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default)
    {
        Track(itemIds.Count);
        return Task.FromResult<IReadOnlyList<StockBalance>>(Balances.Where(balance => itemIds.Contains(balance.ItemId)).ToList());
    }

    public Task<StockBalance?> FindAsync(StorageLocationId locationId, Guid itemId, CancellationToken ct = default) =>
        Task.FromResult(Balances.FirstOrDefault(balance => balance.LocationId == locationId && balance.ItemId == itemId));

    public Task<bool> BookingExistsAsync(Guid bookingId, CancellationToken ct = default) =>
        Task.FromResult(Movements.Any(movement => movement.BookingId == bookingId));

    public Task<IReadOnlyList<StockMovement>> ListBookingAsync(Guid bookingId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StockMovement>>(Movements.Where(movement => movement.BookingId == bookingId).OrderBy(movement => movement.LineNumber).ToList());

    public Task<IReadOnlyList<StockMovement>> ListPendingSyncAsync(int take, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, 500);
        return Task.FromResult<IReadOnlyList<StockMovement>>(Movements
            .Where(movement => movement.OrderSync == SyncState.Pending)
            .OrderBy(movement => movement.BookedAt)
            .ThenBy(movement => movement.Id.Value)
            .Take(take)
            .ToList());
    }

    public void Add(StockBalance balance) => Balances.Add(balance);

    public void Remove(StockBalance balance)
    {
        if (!balance.IsEmpty)
        {
            throw new InvalidOperationException("Nur ein leerer Bestand wird entfernt.");
        }

        Balances.Remove(balance);
        Removed.Add(balance);
    }

    public void Add(StockMovement movement) => Movements.Add(movement);

    private void Track(int count)
    {
        if (count > 500)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Höchstens 500 je Aufruf.");
        }

        MaxIdsPerCall = Math.Max(MaxIdsPerCall, count);
    }
}

/// <summary>
/// Warteschlange des Abgleichs im Speicher, mit denselben Regeln wie <c>StockSyncQueue</c>: nur offene, fällige
/// Bewegungen (<see cref="StockSyncRules.IsDue"/>), die wenigsten Versuche zuerst, darin die ältesten.
/// </summary>
internal sealed class FakeSyncQueue(BookingStock stock) : IStockSyncQueue
{
    /// <summary>Was jeder Aufruf geliefert hat.</summary>
    public List<IReadOnlyList<StockMovement>> Batches { get; } = [];

    public Task<IReadOnlyList<StockMovement>> ListDueAsync(int take, DateTimeOffset now, bool includeWaiting, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, 500);
        IReadOnlyList<StockMovement> batch = stock.Movements
            .Where(movement => movement.OrderSync == SyncState.Pending)
            .Where(movement => includeWaiting || StockSyncRules.IsDue(movement.SyncAttempts, movement.LastSyncAttemptAt, now))
            .OrderBy(movement => movement.SyncAttempts)
            .ThenBy(movement => movement.BookedAt)
            .ThenBy(movement => movement.BookingId)
            .ThenBy(movement => movement.LineNumber)
            .Take(take)
            .ToList();
        Batches.Add(batch);
        return Task.FromResult(batch);
    }

    public Task<SyncBacklog> CountAsync(CancellationToken ct = default)
    {
        var open = stock.Movements.Where(movement => movement.OrderSync == SyncState.Pending).ToList();
        return Task.FromResult(new SyncBacklog(
            open.Count,
            open.Count(movement => movement.SyncAttempts > 0 && !StockSyncRules.IsStalled(movement.SyncAttempts)),
            open.Count(movement => StockSyncRules.IsStalled(movement.SyncAttempts))));
    }

    public Task<IReadOnlyList<SyncBacklogReason>> ListReasonsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SyncBacklogReason>>(stock.Movements
            .Where(movement => movement.OrderSync == SyncState.Pending && movement.SyncAttempts > 0)
            .GroupBy(movement => movement.SyncNote)
            .Select(group => new SyncBacklogReason(group.Key, group.Count(), group.Count(movement => StockSyncRules.IsStalled(movement.SyncAttempts))))
            .OrderByDescending(reason => reason.Count)
            .ThenBy(reason => reason.Reason, StringComparer.Ordinal)
            .Take(BookingLimits.MaxSyncReasons)
            .ToList());

    /// <summary>So oft wurde sofort gespeichert (nach einem unerwartet gescheiterten Aufruf).</summary>
    public int Saves { get; private set; }

    public Task SaveAsync(CancellationToken ct = default)
    {
        Saves++;
        return Task.CompletedTask;
    }
}

/// <summary>Der Auftrag im Speicher (P-L1) mit den Regeln der Angebote LZ, soweit das Lager sie sieht.</summary>
internal sealed class FakeOrderGateway : IWarehouseOrderGateway
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, WarehousePosition> Positions { get; } = [];

    public List<WarehouseTaskRef> Tasks { get; } = [];

    public List<WarehouseIssueTask> IssueTasks { get; } = [];

    /// <summary>Alle Aufrufe der Nachmeldung.</summary>
    public List<IReadOnlyList<WarehouseDelivery>> Calls { get; } = [];

    /// <summary>Schon erfasste Bewegungen (eindeutiger Index im Auftrag).</summary>
    public HashSet<Guid> Recorded { get; } = [];

    /// <summary>Regel, mit der der Auftrag eine Meldung ablehnt; <c>null</c> = anwenden.</summary>
    public Func<WarehouseDelivery, string?> Reject { get; set; } = _ => null;

    /// <summary>Ein gesetzter Fehler lässt jeden Aufruf der Nachmeldung scheitern.</summary>
    public IError? Failure { get; set; }

    /// <summary>
    /// Fehler einer einzelnen Meldung, an dem der ganze Aufruf scheitert (wie <c>RecordWarehouseDeliveries</c> bei
    /// Preisermittlung, Katalog oder Geschäftsregel); <c>null</c> = die Meldung ist in Ordnung.
    /// </summary>
    public Func<WarehouseDelivery, IError?> FailOn { get; set; } = _ => null;

    /// <summary>
    /// Ausnahme, mit der der Aufruf an einer einzelnen Meldung abbricht (ein Fehler im Befehl des Auftrags oder
    /// in seiner Speicherung); <c>null</c> = keine.
    /// </summary>
    public Func<WarehouseDelivery, Exception?> ThrowOn { get; set; } = _ => null;

    /// <summary>Wird bei jedem Aufruf der Nachmeldung vor der Antwort gerufen (Speichern der Klammer).</summary>
    public Action? OnRecord { get; set; }

    public (Guid? Department, string? Search, int Page, int PageSize)? LastIssueQuery { get; private set; }

    public Task<Result<PagedResult<WarehouseIssueTask>>> ListIssueTasksAsync(Guid? schedulingDepartmentId, string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        LastIssueQuery = (schedulingDepartmentId, search, page, pageSize);
        var rows = IssueTasks.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult(Result.Ok(PagedResult<WarehouseIssueTask>.Create(rows, page, pageSize, IssueTasks.Count)));
    }

    public Task<Result<IReadOnlyList<WarehousePosition>>> ListIssuePositionsAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<WarehousePosition>>(Positions.Values
            .Where(position => position.TaskId == taskId && position.Status == 20 && !position.IsDeleted)
            .ToList()));

    public Task<WarehouseTaskRef?> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Tasks.FirstOrDefault(task => task.OrderNumber == orderNumber && task.TaskNumber == taskNumber));

    public Task<Guid?> FindOrderAsync(int orderNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Tasks.Where(task => task.OrderNumber == orderNumber).Select(task => (Guid?)task.OrderId).FirstOrDefault());

    /// <summary>Gelesene Arbeitsschritte (<see cref="GetTaskAsync"/>).</summary>
    public List<Guid> TaskReads { get; } = [];

    /// <summary>Arbeitsschritte, die es beim Lesen der Etappe nicht mehr gibt (zwischen zwei Aufrufen gelöscht).</summary>
    public HashSet<Guid> GoneTasks { get; } = [];

    public Task<WarehouseTaskRef?> GetTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        TaskReads.Add(taskId);
        return Task.FromResult(GoneTasks.Contains(taskId) ? null : Tasks.FirstOrDefault(task => task.TaskId == taskId));
    }

    public Task<Result<IReadOnlyList<WarehousePosition>>> ListReturnPositionsAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var task = Tasks.FirstOrDefault(row => row.TaskId == taskId);
        if (task is null)
        {
            return Task.FromResult(Result.Fail<IReadOnlyList<WarehousePosition>>(new NotFoundError("Etappe", taskId)));
        }

        return Task.FromResult(Result.Ok<IReadOnlyList<WarehousePosition>>(Positions.Values
            .Where(position => position.OrderId == task.OrderId && (task.IsReturn || position.TaskId == taskId))
            .Where(position => position.Status > 15 && position.DeliveredQuantity > 0m && !position.IsDeleted)
            .OrderBy(position => position.TaskNumber)
            .ToList()));
    }

    public Task<IReadOnlyList<WarehousePosition>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehousePosition>>(Positions.Values.Where(position => positionIds.Contains(position.PositionId)).ToList());

    public Task<Result<IReadOnlyList<WarehouseDeliveryResult>>> RecordDeliveriesAsync(IReadOnlyList<WarehouseDelivery> deliveries, CancellationToken cancellationToken)
    {
        Calls.Add(deliveries.ToList());
        if (Failure is not null)
        {
            return Task.FromResult(Result.Fail<IReadOnlyList<WarehouseDeliveryResult>>(Failure));
        }

        // Der Befehl des Auftrags geht die Meldungen der Reihe nach durch: Die erste, die scheitert, bestimmt das Ergebnis.
        foreach (var delivery in deliveries)
        {
            if (ThrowOn(delivery) is { } thrown)
            {
                throw thrown;
            }

            if (FailOn(delivery) is { } failure)
            {
                return Task.FromResult(Result.Fail<IReadOnlyList<WarehouseDeliveryResult>>(failure));
            }
        }

        OnRecord?.Invoke();
        var results = new List<WarehouseDeliveryResult>();
        foreach (var delivery in deliveries)
        {
            if (!Recorded.Add(delivery.MovementId))
            {
                results.Add(new WarehouseDeliveryResult(delivery.MovementId, delivery.PositionId, false, null));
                continue;
            }

            if (Reject(delivery) is { } rule)
            {
                Recorded.Remove(delivery.MovementId);
                results.Add(new WarehouseDeliveryResult(delivery.MovementId, delivery.PositionId, false, rule));
                continue;
            }

            results.Add(new WarehouseDeliveryResult(delivery.MovementId, delivery.PositionId, true, null));
        }

        return Task.FromResult(Result.Ok<IReadOnlyList<WarehouseDeliveryResult>>(results));
    }
}

/// <summary>Das Mietkonto im Speicher (<see cref="IRentLedger"/>).</summary>
internal sealed class FakeRentLedger : IRentLedger
{
    public List<OpenRentQuantity> Open { get; } = [];

    public List<RentLedgerMovement> Recorded { get; } = [];

    /// <summary>Regel, mit der das Mietkonto eine Bewegung ablehnt; <c>null</c> = buchen.</summary>
    public Func<RentLedgerMovement, string?> Reject { get; set; } = _ => null;

    /// <summary>Der Auftrag ist für das Mietkonto nicht erreichbar.</summary>
    public bool Fails { get; set; }

    /// <summary>Bewegungen, die das Mietkonto übergeht (R-03: keine offene Menge; <c>Applied = false</c> ohne Regel).</summary>
    public Func<RentLedgerMovement, bool> Skip { get; set; } = _ => false;

    /// <summary>«Fakturiert bis» der gebuchten Position, wenn die Valuta der Bewegung davor liegt; sonst <c>null</c>.</summary>
    public Func<RentLedgerMovement, DateOnly?> BilledThrough { get; set; } = _ => null;

    public Task<IReadOnlyList<OpenRentQuantity>> ListOpenAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OpenRentQuantity>>(Open.Where(row => row.OrderId == orderId).ToList());

    public Task<Result<IReadOnlyList<RentLedgerOutcome>>> RecordAsync(IReadOnlyList<RentLedgerMovement> movements, CancellationToken cancellationToken)
    {
        if (Fails)
        {
            return Task.FromResult(Result.Fail<IReadOnlyList<RentLedgerOutcome>>(IntegrationErrors.Unavailable("rent_order_directory")));
        }

        var outcomes = new List<RentLedgerOutcome>();
        foreach (var movement in movements)
        {
            if (Reject(movement) is { } rule)
            {
                outcomes.Add(new RentLedgerOutcome(movement.MovementId, false, [], rule));
                continue;
            }

            if (Skip(movement))
            {
                outcomes.Add(new RentLedgerOutcome(movement.MovementId, false, [], null));
                continue;
            }

            Recorded.Add(movement);
            outcomes.Add(new RentLedgerOutcome(movement.MovementId, true, [Guid.NewGuid()], null, BilledThrough(movement)));
        }

        return Task.FromResult(Result.Ok<IReadOnlyList<RentLedgerOutcome>>(outcomes));
    }
}

/// <summary>Blick auf die Klammer: Stand der Bewegungen nach Wahl des Tests.</summary>
internal sealed class FakeBookingSession : IStockBookingSession
{
    public MovementSaveState State { get; set; } = MovementSaveState.Pending;

    public int Discards { get; private set; }

    /// <summary>Wird beim Verwerfen gerufen (z. B. um hinzugefügte Bewegungen zu entfernen).</summary>
    public Action? OnDiscard { get; set; }

    public MovementSaveState StateOf(StockMovement movement) => State;

    public int DiscardUnsavedChanges()
    {
        Discards++;
        OnDiscard?.Invoke();
        return 0;
    }
}
