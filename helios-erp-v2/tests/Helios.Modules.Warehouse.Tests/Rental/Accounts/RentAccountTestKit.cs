using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Tests.Rental.Domain;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Accounts;

/// <summary>Bausteine der Tests der Maske «Mietkonto» (Paket MM): Konten, Positionen, Ports und Lesesicht im Speicher.</summary>
internal sealed class RentAccountTestKit
{
    public static readonly Guid DepartmentId = Guid.Parse("6e000000-0000-4000-8000-000000000001");

    public static readonly Guid OtherDepartmentId = Guid.Parse("6e000000-0000-4000-8000-000000000002");

    public static readonly Guid UserId = Guid.Parse("6e000000-0000-4000-8000-000000000003");

    public static readonly Guid CustomerId = Guid.Parse("6e000000-0000-4000-8000-000000000004");

    public static readonly Guid RentItemId = Guid.Parse("6e000000-0000-4000-8000-000000000005");

    public static readonly Guid SaleItemId = Guid.Parse("6e000000-0000-4000-8000-000000000006");

    public RentAccountTestKit()
    {
        Account = RentAccount.Create(CustomerId, RentAccountKind.Rent, DepartmentId);
        Names.IsAvailable.Returns(true);
        Names.GetCustomersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseCustomer>>(call.Arg<IReadOnlyCollection<Guid>>()
                .Where(id => Customers.ContainsKey(id))
                .Select(id => Customers[id])
                .ToList()));
        Names.GetUserDepartmentIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(UserDepartment));
        Customers[CustomerId] = new WarehouseCustomer(CustomerId, 10_234, "Muster AG", null, true, false);
        Items.Items[RentItemId] = new WarehouseItem(RentItemId, "M-100", "Absperrgitter", RentLineRules.RentGroupType, false, null, null, false, false, false, true);
        Items.Items[SaleItemId] = new WarehouseItem(SaleItemId, "V-100", "Absperrgitter Verkauf", 1, false, null, null, false, true, false, true);
        Invoiced.IsAvailable.Returns(false);
        Serials.IsAvailable.Returns(false);
        Serials.MarkSoldAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok()));
        Pricing.IsAvailable.Returns(true);
        Orders.IsAvailable.Returns(true);
    }

    public RentAccount Account { get; }

    public Guid? UserDepartment { get; set; } = DepartmentId;

    public Dictionary<Guid, WarehouseCustomer> Customers { get; } = [];

    public IWarehouseNames Names { get; } = Substitute.For<IWarehouseNames>();

    public RentTestItems Items { get; } = new();

    public IRentInvoicedPeriods Invoiced { get; } = Substitute.For<IRentInvoicedPeriods>();

    public IRentSerialNumbers Serials { get; } = Substitute.For<IRentSerialNumbers>();

    public IRentItemPricing Pricing { get; } = Substitute.For<IRentItemPricing>();

    public IRentOrderDirectory Orders { get; } = Substitute.For<IRentOrderDirectory>();

    public RentalSettings Settings { get; } = RentalSettings.Default;

    public RentTestClock Clock { get; } = new();

    public FakeRentAccountReadStore Store { get; } = new();

    /// <summary>Eine Position des Kontos mit einer Lieferung; in der Lesesicht eingetragen.</summary>
    public RentAccountLine Line(
        decimal delivered = 10m,
        Guid? orderId = null,
        int orderNumber = 30_000_001,
        int taskNumber = 1,
        Guid? itemId = null,
        Guid? departmentId = null,
        Guid? schedulingDepartmentId = null,
        RentAccount? account = null)
    {
        var reference = new RentLineReference(
            orderId ?? RentSamples.OrderId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            orderNumber,
            new DateOnly(2026, 11, 2),
            taskNumber,
            RentSamples.DossierId,
            20_260_001,
            departmentId ?? DepartmentId,
            null,
            schedulingDepartmentId,
            false);
        var line = RentAccountLine.Create((account ?? Account).Id, reference, new RentItemSnapshot(itemId ?? RentItemId, RentLineRules.RentGroupType, false, false), RentSamples.Now);
        line.Deliver(RentJournalEntryId.New(), delivered, new DateOnly(2026, 11, 3), "Lieferung", RentEntrySource.Manual, null, null, RentSamples.Now);
        Store.Lines.Add(new RentLineView(line, (account ?? Account).CustomerId));
        return line;
    }

    /// <summary>Ein Konto der Art 2 «Kundenlager»; die Lesesicht blendet seine Positionen aus wie die Abfrage (<c>kind = 1</c>).</summary>
    public RentAccount StorageAccount()
    {
        var account = RentAccount.Create(CustomerId, RentAccountKind.CustomerStorage, DepartmentId);
        Store.StorageAccounts.Add(account.Id);
        return account;
    }

    /// <summary>Angemeldeter Benutzer mit Id und diesen Rechten.</summary>
    public static ICurrentUser User(params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.Id.Returns(new UserId(UserId));
        user.UserName.Returns("mm.test");
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    public static RentSelectionKey KeyOf(RentAccountLine line) => new(line.AccountId.Value, line.OrderId, line.ItemId);

    public LoadRentAccountsHandler LoadHandler(ICurrentUser user) =>
        new(Store, Names, Items, Invoiced, Orders, Pricing, Settings, user);
}

/// <summary>Lesesicht im Speicher; merkt sich den Filter der Suche.</summary>
internal sealed class FakeRentAccountReadStore : IRentAccountReadStore
{
    public List<RentLineView> Lines { get; } = [];

    /// <summary>Konten der Art 2: wie <c>kind = 1</c> in den Abfragen liefert die Lesesicht ihre Positionen nicht.</summary>
    public HashSet<RentAccountId> StorageAccounts { get; } = [];

    public RentSearchFilter? LastFilter { get; private set; }

    public RentSearchPage SearchResult { get; set; } = new([], 0, 0m);

    public int ListLinesCalls { get; private set; }

    public Task<RentSearchPage> SearchAsync(RentSearchFilter filter, int page, int pageSize, CancellationToken cancellationToken)
    {
        LastFilter = filter;
        return Task.FromResult(SearchResult);
    }

    public Task<IReadOnlyList<RentLineView>> ListLinesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        ListLinesCalls++;
        return Task.FromResult<IReadOnlyList<RentLineView>>(RentLines.Where(view => orderIds.Contains(view.Line.OrderId)).ToList());
    }

    public Task<RentLineView?> FindLineAsync(Guid lineId, CancellationToken cancellationToken) =>
        Task.FromResult(RentLines.FirstOrDefault(view => view.Line.Id.Value == lineId));

    public Task<IReadOnlyList<RentJournalEntry>> ListJournalAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentJournalEntry>>(Lines.Where(view => lineIds.Contains(view.Line.Id.Value)).SelectMany(view => view.Line.Entries).ToList());

    private IEnumerable<RentLineView> RentLines => Lines.Where(view => !StorageAccounts.Contains(view.Line.AccountId));
}

/// <summary>Repository der Positionen für die Befehle: liefert die eingetragenen Positionen mit Journal.</summary>
internal sealed class FakeRentLines : IRentAccountLineRepository
{
    public List<RentAccountLine> Lines { get; } = [];

    public Task<RentAccountLine?> GetWithEntriesAsync(RentAccountLineId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Lines.FirstOrDefault(line => line.Id == id));

    public Task<RentAccountLine?> GetByIdAsync(RentAccountLineId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Lines.FirstOrDefault(line => line.Id == id));

    public Task<IReadOnlyList<RentAccountLine>> ListWithEntriesAsync(IReadOnlyCollection<RentAccountLineId> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RentAccountLine>>(Lines.Where(line => ids.Contains(line.Id)).ToList());

    public Task<IReadOnlyList<RentAccountLine>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, bool openOnly, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<RentAccountLine?> FindAsync(RentAccountId accountId, Guid itemId, Guid taskId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RentAccountLine>> ListReturnableAsync(Guid orderId, Guid itemId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RentAccountLine>> ListAutoCloseCandidatesAsync(int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RentAccountLine>> ListForHistoryAsync(RentAccountLineId? after, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RentAccountLine>> ListWithUnrecordedSalesAsync(int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<RentAccountLine>> ListOpenForRefreshAsync(RentAccountLineId? after, int take, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> HasEntryAsync(RentJournalEntryId entryId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task AddAsync(RentAccountLine entity, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public void Update(RentAccountLine entity) => throw new NotSupportedException();

    public void Remove(RentAccountLine entity) => throw new NotSupportedException();

    public Task<bool> ExistsAsync(RentAccountLineId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Lines.Exists(line => line.Id == id));
}
