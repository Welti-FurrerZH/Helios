using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Application.Rental.Jobs;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Integration;

/// <summary>Feste Uhr (Paket MA).</summary>
internal sealed class RentTestClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);

    public TimeZoneInfo SwissTimeZone => RentalValues.SwissTime;

    public DateTimeOffset NowInSwitzerland => TimeZoneInfo.ConvertTime(UtcNow, SwissTimeZone);

    /// <summary>Setzt die Uhr auf eine Schweizer Ortszeit.</summary>
    public void SetSwiss(DateTime local) =>
        UtcNow = new DateTimeOffset(local, SwissTimeZone.GetUtcOffset(local)).ToUniversalTime();
}

internal static class RentTestUsers
{
    public static ICurrentUser SignedIn(params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    public static ICurrentUser Anonymous()
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(false);
        return user;
    }

    public static ICurrentUser JobUser() => SignedIn(RentalJobPermissions.Run);
}

/// <summary>
/// Gespeicherter Stand im Speicher: Was Repositories hinzufügen, liegt bis <see cref="Save"/> in
/// <see cref="Pending"/> und ist für die Lesesicht und die Läufe unsichtbar – wie bei EF. Wie die EF-Repositories
/// (<c>Local</c>) finden die Abfragen nach Id und das Konto des Kunden auch Hinzugefügtes; eine gescheiterte
/// Speicherung verwirft <see cref="Pending"/>.
/// </summary>
internal sealed class RentTestDatabase
{
    public List<RentAccount> Accounts { get; } = [];

    public List<RentAccountLine> Lines { get; } = [];

    public List<RentHistoryRun> Runs { get; } = [];

    public List<object> Pending { get; } = [];

    public long NextExportKey { get; set; } = 5_000;

    public int SaveCount { get; private set; }

    /// <summary>So viele der nächsten Speicherungen scheitern.</summary>
    public int FailingSaves { get; set; }

    public void Save()
    {
        foreach (var item in Pending)
        {
            switch (item)
            {
                case RentAccount account:
                    Accounts.Add(account);
                    break;
                case RentAccountLine line:
                    Lines.Add(line);
                    break;
                case RentHistoryRun run:
                    Runs.Add(run);
                    break;
            }
        }

        Pending.Clear();
        SaveCount++;
    }

    public RentAccount Account(Guid customerId, RentAccountKind kind = RentAccountKind.Rent)
    {
        var account = RentAccount.Create(customerId, kind, RentTestData.DepartmentId);
        Accounts.Add(account);
        return account;
    }

    public RentAccountKind KindOf(RentAccountId accountId) =>
        Accounts.Single(account => account.Id == accountId).Kind;

    public Guid CustomerOf(RentAccountId accountId) =>
        Accounts.Single(account => account.Id == accountId).CustomerId;
}

internal sealed class RentTestCheckpoint(RentTestDatabase database) : IRentJobCheckpoint
{
    public int Commits { get; private set; }

    public int Discards { get; private set; }

    public Task<Result> CommitAsync(CancellationToken cancellationToken)
    {
        Commits++;
        if (database.FailingSaves > 0)
        {
            database.FailingSaves--;
            database.Pending.Clear();
            return Task.FromResult(Result.Fail(new BusinessRuleError("warehouse.rent.job_checkpoint_failed", "Test")));
        }

        database.Save();
        return Task.FromResult(Result.Ok());
    }

    public void Discard()
    {
        Discards++;
        database.Pending.Clear();
    }
}

internal sealed class RentTestAccounts(RentTestDatabase database) : IRentAccountRepository
{
    public Task<RentAccount?> FindAsync(Guid customerId, RentAccountKind kind, CancellationToken cancellationToken = default) =>
        Task.FromResult(database.Pending.OfType<RentAccount>().Concat(database.Accounts)
            .FirstOrDefault(account => account.CustomerId == customerId && account.Kind == kind));

    public Task<IReadOnlyList<RentAccount>> ListAsync(IReadOnlyCollection<RentAccountId> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RentAccount>>(database.Accounts.Where(account => ids.Contains(account.Id)).ToList());

    public Task<RentAccount?> GetByIdAsync(RentAccountId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(database.Accounts.FirstOrDefault(account => account.Id == id));

    public Task AddAsync(RentAccount entity, CancellationToken cancellationToken = default)
    {
        database.Pending.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(RentAccount entity)
    {
    }

    public void Remove(RentAccount entity) => database.Accounts.Remove(entity);

    public Task<bool> ExistsAsync(RentAccountId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(database.Accounts.Exists(account => account.Id == id));
}

internal sealed class RentTestLines(RentTestDatabase database) : IRentAccountLineRepository
{
    public int ListCalls { get; private set; }

    public Task<RentAccountLine?> GetWithEntriesAsync(RentAccountLineId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Tracked().FirstOrDefault(line => line.Id == id));

    public Task<IReadOnlyList<RentAccountLine>> ListWithEntriesAsync(IReadOnlyCollection<RentAccountLineId> ids, CancellationToken cancellationToken = default)
    {
        ListCalls++;
        ids.Count.Should().BeLessThanOrEqualTo(RentIntegrationSupport.MaxIds);
        return Task.FromResult<IReadOnlyList<RentAccountLine>>(Tracked().Where(line => ids.Contains(line.Id)).ToList());
    }

    public Task<IReadOnlyList<RentAccountLine>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, bool openOnly, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RentAccountLine>>(database.Lines.Where(line => orderIds.Contains(line.OrderId) && (!openOnly || !line.IsClosed)).ToList());

    public Task<RentAccountLine?> FindAsync(RentAccountId accountId, Guid itemId, Guid taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(database.Lines.FirstOrDefault(line => line.AccountId == accountId && line.ItemId == itemId && line.TaskId == taskId));

    public Task<IReadOnlyList<RentAccountLine>> ListReturnableAsync(Guid orderId, Guid itemId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Der Ledger liest die Rücknahme über die Lesesicht.");

    public Task<IReadOnlyList<RentAccountLine>> ListAutoCloseCandidatesAsync(int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RentAccountLine>> ListForHistoryAsync(RentAccountLineId? after, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RentAccountLine>> ListWithUnrecordedSalesAsync(int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RentAccountLine>> ListOpenForRefreshAsync(RentAccountLineId? after, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RentAccountLine>>(database.Lines
            .Where(line => !line.IsClosed && (after is null || line.Id.Value.CompareTo(after.Value.Value) > 0))
            .OrderBy(line => line.Id.Value)
            .Take(take)
            .ToList());

    public Task<bool> HasEntryAsync(RentJournalEntryId entryId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Tracked().Any(line => line.Entries.Any(entry => entry.Id == entryId)));

    public Task<RentAccountLine?> GetByIdAsync(RentAccountLineId id, CancellationToken cancellationToken = default) =>
        GetWithEntriesAsync(id, cancellationToken);

    public Task AddAsync(RentAccountLine entity, CancellationToken cancellationToken = default)
    {
        database.Pending.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(RentAccountLine entity)
    {
    }

    public void Remove(RentAccountLine entity) => database.Lines.Remove(entity);

    public Task<bool> ExistsAsync(RentAccountLineId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(database.Lines.Exists(line => line.Id == id));

    /// <summary>Gespeicherte und noch nicht gespeicherte Positionen (wie <c>Local</c> der EF-Umsetzung).</summary>
    private IEnumerable<RentAccountLine> Tracked() => database.Lines.Concat(database.Pending.OfType<RentAccountLine>());
}

internal sealed class RentTestHistory(RentTestDatabase database) : IRentHistoryRepository, IRentExportKeyCounter
{
    public Task<RentHistoryRun?> FindByDateAsync(DateOnly runDate, CancellationToken cancellationToken = default) =>
        Task.FromResult(database.Runs.FirstOrDefault(run => run.RunDate == runDate && !run.IsDeleted));

    public Task<RentHistoryRun?> GetWithEntriesAsync(RentHistoryRunId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(database.Runs.FirstOrDefault(run => run.Id == id));

    public Task<IReadOnlyList<RentHistoryRun>> ListForExportAsync(IReadOnlyCollection<long> exportKeys, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<RentHistoryRun?> GetByIdAsync(RentHistoryRunId id, CancellationToken cancellationToken = default) =>
        GetWithEntriesAsync(id, cancellationToken);

    public Task AddAsync(RentHistoryRun entity, CancellationToken cancellationToken = default)
    {
        database.Pending.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(RentHistoryRun entity)
    {
    }

    /// <summary>Logisch wie die EF-Umsetzung.</summary>
    public void Remove(RentHistoryRun entity) => entity.MarkDeleted(DateTimeOffset.UtcNow, "test");

    public Task<bool> ExistsAsync(RentHistoryRunId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(database.Runs.Exists(run => run.Id == id));

    public Task<long> ReserveAsync(int count, CancellationToken cancellationToken = default)
    {
        var first = database.NextExportKey;
        database.NextExportKey += count;
        return Task.FromResult(first);
    }
}

/// <summary>Lesesicht im Speicher mit denselben Bedingungen wie die EF-Umsetzung.</summary>
internal sealed class RentTestReadStore(RentTestDatabase database) : IRentIntegrationReadStore
{
    public Task<IReadOnlyList<OpenRentQuantity>> ListOpenRentQuantitiesAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OpenRentQuantity>>(database.Lines
            .Where(line => line.OrderId == orderId && !line.IsClosed && line.Balance > 0m && database.KindOf(line.AccountId) == RentAccountKind.Rent)
            .OrderBy(line => line.EnteredAt)
            .Select(line => new OpenRentQuantity(line.OrderId, line.TaskId, line.PositionId, line.ItemId, line.Id.Value, line.Balance))
            .ToList());

    public Task<IReadOnlyList<RentMovementLineRow>> ListLinesWithMovementsAsync(IReadOnlyCollection<Guid> movementIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentMovementLineRow>>(database.Lines
            .SelectMany(line => line.Entries
                .Where(entry => entry.MovementId is { } id && movementIds.Contains(id))
                .Select(entry => new RentMovementLineRow(entry.MovementId!.Value, line.Id.Value)))
            .ToList());

    public Task<Guid?> FindOpenDeliveryLineIdAsync(Guid accountId, Guid itemId, Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(database.Lines
            .Where(line => line.AccountId.Value == accountId && line.ItemId == itemId && line.TaskId == taskId && !line.IsClosed)
            .OrderByDescending(line => line.EnteredAt)
            .Select(line => (Guid?)line.Id.Value)
            .FirstOrDefault());

    public Task<IReadOnlyList<RentPeriodSourceRow>> ListPeriodSourcesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentPeriodSourceRow>>(database.Lines
            .Where(line => orderIds.Contains(line.OrderId) && !line.IsClosed)
            .Select(line => new RentPeriodSourceRow(
                line.Id.Value,
                line.OrderId,
                line.TaskId,
                line.ItemId,
                line.OrderNumber,
                line.TaskNumber,
                line.IsWarehouseRent,
                line.EnteredAt,
                line.LegacyBilledThrough,
                line.LastInvoicedThrough,
                line.Entries.Select(entry => new RentJournalMovementRow(entry.ValueDate, entry.MoveType, entry.Quantity)).ToList(),
                line.FixedPricePerPeriod))
            .ToList());

    public Task<int> CountOpenRentItemsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
        Task.FromResult(database.Lines.Count(line => orderIds.Contains(line.OrderId) && RentLineRules.IsOpenRentItem(line)));

    public Task<bool> HasOpenGoodsAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(database.Lines.Exists(line => line.OrderId == orderId && RentLineRules.HasOpenGoods(line)));

    public Task<IReadOnlyList<RentItemQuantityRow>> SumBalancesByItemAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentItemQuantityRow>>(database.Lines
            .Where(line => itemIds.Contains(line.ItemId))
            .GroupBy(line => line.ItemId)
            .Select(group => new RentItemQuantityRow(group.Key, group.Sum(line => line.Balance)))
            .ToList());

    public Task<IReadOnlyList<Guid>> ListAutoCloseCandidateIdsAsync(int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(database.Lines.Where(RentLineRules.IsAutoCloseCandidate).Select(line => line.Id.Value).Take(limit).ToList());

    public Task<IReadOnlyList<RentHistoryLineRow>> ListHistoryBalanceLinesAsync(int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentHistoryLineRow>>(database.Lines.Where(RentLineRules.IsHistoryCandidate).Select(Row).Take(limit).ToList());

    public Task<IReadOnlyList<RentHistorySaleRow>> ListHistorySalesAsync(int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentHistorySaleRow>>(database.Lines
            .SelectMany(line => line.Entries
                .Where(entry => RentLineRules.IsHistorySale(line, entry))
                .Select(entry => new RentHistorySaleRow(entry.Id.Value, Row(line), entry.Quantity, entry.ValueDate, entry.PositionId)))
            .Take(limit)
            .ToList());

    private RentHistoryLineRow Row(RentAccountLine line) =>
        new(
            line.Id.Value,
            database.CustomerOf(line.AccountId),
            line.OrderId,
            line.TaskId,
            line.PositionId,
            line.ItemId,
            line.Quantity,
            line.ReturnedQuantity,
            line.DossierNumber,
            line.OrderNumber,
            line.DepartmentId,
            line.BranchId);
}

internal sealed class RentTestOrders : IRentOrderDirectory
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, RentTaskReference> Tasks { get; } = [];

    public Dictionary<Guid, RentPositionReference> Positions { get; } = [];

    public Dictionary<Guid, List<Guid>> OrdersOfDossier { get; } = [];

    public int TaskCalls { get; private set; }

    public Task<IReadOnlyList<Guid>> ListOrderIdsOfDossierAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(OrdersOfDossier.TryGetValue(dossierId, out var orders) ? orders : []);

    public Task<IReadOnlyList<RentTaskReference>> GetTaskReferencesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        TaskCalls++;
        taskIds.Count.Should().BeLessThanOrEqualTo(RentIntegrationSupport.MaxIds);
        return Task.FromResult<IReadOnlyList<RentTaskReference>>(taskIds.Where(Tasks.ContainsKey).Select(id => Tasks[id]).ToList());
    }

    public Task<IReadOnlyList<RentPositionReference>> GetPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken)
    {
        positionIds.Count.Should().BeLessThanOrEqualTo(RentIntegrationSupport.MaxIds);
        return Task.FromResult<IReadOnlyList<RentPositionReference>>(positionIds.Where(Positions.ContainsKey).Select(id => Positions[id]).ToList());
    }

    public Task<Result<RentSalePosition>> AddSalePositionAsync(RentSalePositionRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<RentOrderTransfer>> TransferOrderAsync(RentOrderTransferRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class RentTestItems : IWarehouseItemCatalog
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, WarehouseItem> Items { get; } = [];

    public Task<IReadOnlyList<WarehouseItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseItem>>(itemIds.Where(Items.ContainsKey).Select(id => Items[id]).ToList());

    public WarehouseItem Add(int groupTypeNumber, bool isWarehouseRent = false, bool hasSerialNumbers = false, string name = "Absperrgitter")
    {
        var item = new WarehouseItem(Guid.NewGuid(), "A-" + Items.Count, name, groupTypeNumber, isWarehouseRent, null, null, hasSerialNumbers, false, false, true);
        Items[item.Id] = item;
        return item;
    }
}

/// <summary>Feste Ids und Bausteine der Tests.</summary>
internal static class RentTestData
{
    public static readonly Guid DepartmentId = Guid.Parse("0b0b0b0b-0000-0000-0000-000000000001");

    public static readonly Guid BranchId = Guid.Parse("0b0b0b0b-0000-0000-0000-000000000002");

    public static readonly Guid UserId = Guid.Parse("0b0b0b0b-0000-0000-0000-000000000003");

    public static RentTaskReference TaskRef(Guid orderId, Guid? customerId, Guid? dossierId = null, int orderNumber = 4711, int taskNumber = 1, DateOnly? dateFrom = null) =>
        new(
            Guid.NewGuid(),
            orderId,
            orderNumber,
            "Umzug",
            new DateOnly(2026, 11, 1),
            dossierId,
            customerId,
            DepartmentId,
            BranchId,
            null,
            taskNumber,
            dateFrom ?? new DateOnly(2026, 11, 2),
            UserId,
            false,
            false);

    public static RentLineReference Reference(RentTaskReference task, Guid? positionId) =>
        new(task.OrderId, task.TaskId, positionId, task.OrderNumber, task.OrderDate, task.TaskNumber, task.DossierId, 300_123, task.DepartmentId, task.BranchId, null, false);

    public static RentAccountLine Line(
        RentTestDatabase database,
        RentAccount account,
        RentTaskReference task,
        WarehouseItem item,
        decimal delivered,
        DateOnly valueDate,
        Guid? positionId = null,
        DateTimeOffset? enteredAt = null)
    {
        var position = positionId ?? Guid.NewGuid();
        var line = RentAccountLine.Create(
            account.Id,
            Reference(task, position),
            new RentItemSnapshot(item.Id, item.GroupTypeNumber, item.IsWarehouseRent, item.HasSerialNumbers),
            enteredAt ?? new DateTimeOffset(valueDate.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(1)));
        line.Deliver(RentJournalEntryId.New(), delivered, valueDate, "Lieferung", RentEntrySource.Manual, position, null, DateTimeOffset.UtcNow);
        database.Lines.Add(line);
        return line;
    }
}
