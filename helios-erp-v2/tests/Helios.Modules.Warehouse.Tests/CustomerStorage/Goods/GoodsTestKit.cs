using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Goods;

/// <summary>Testumgebung der Masken «Güter» und «Korrektur» (Paket KG): Fälschungen ohne Datenbank.</summary>
internal sealed class GoodsTestKit
{
    public const int CustomerNumber = 30000202;

    public GoodsTestKit()
    {
        Clock.UtcNow.Returns(StorageSamples.Now);
        Clock.Today.Returns(StorageSamples.Day);
        Locations.GetAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(new StorageLocationView(Tree())));
        Names.IsAvailable.Returns(true);
        Names.GetCustomersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseCustomer>>(
                [.. Customers.Where(customer => call.Arg<IReadOnlyCollection<Guid>>().Contains(customer.Id))]));
        Names.GetAddressesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseAddress>>(
                [.. Addresses.Where(address => call.Arg<IReadOnlyCollection<Guid>>().Contains(address.Id))]));
        Layouts.GetAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok<WarehousePrintLayout?>(null)));
        Renderer.RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                Rendered.Add(call.Arg<PrintDocument>());
                return Task.FromResult(new RenderedPdf([1, 2, (byte)Rendered.Count], 2));
            });
        Merger.MergeAsync(Arg.Any<IReadOnlyList<byte[]>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                Merged.Add((call.Arg<IReadOnlyList<byte[]>>(), call.Arg<string>()));
                return Task.FromResult(new RenderedPdf([9, 9], 2 * call.Arg<IReadOnlyList<byte[]>>().Count));
            });
    }

    public static readonly Guid AddressId = Guid.Parse("6b000000-0000-4000-8000-0000000000e1");

    public static readonly Guid OrderId = StorageSamples.OrderId;

    public FakeGoodRepository Goods { get; } = new();

    public FakeJournalRepository Journal { get; } = new();

    public FakeGoodsReadStore Store { get; } = new();

    public FakeOccupancyWriter Occupancy { get; } = new();

    public FakeNumberAllocator Numbers { get; } = new();

    public IStorageLocations Locations { get; } = Substitute.For<IStorageLocations>();

    public IWarehouseNames Names { get; } = Substitute.For<IWarehouseNames>();

    public IWarehousePrintLayoutSource Layouts { get; } = Substitute.For<IWarehousePrintLayoutSource>();

    public IPdfRenderer Renderer { get; } = Substitute.For<IPdfRenderer>();

    public IDateTimeProvider Clock { get; } = Substitute.For<IDateTimeProvider>();

    public IPdfMerger Merger { get; } = Substitute.For<IPdfMerger>();

    public List<PrintDocument> Rendered { get; } = [];

    public List<(IReadOnlyList<byte[]> Files, string Title)> Merged { get; } = [];

    public List<WarehouseCustomer> Customers { get; } =
    [
        new(StorageSamples.CustomerId, CustomerNumber, "Muster AG", AddressId, true, false),
        new(StorageSamples.OtherCustomerId, 30000303, "Beispiel GmbH", null, true, false),
    ];

    public List<WarehouseAddress> Addresses { get; } = [new(AddressId, "Muster AG, Zürich", "fr")];

    /// <summary>Lagerort A: «Zürich/EG/F01», Lagerort B: «Zürich/EG/F02».</summary>
    public static LocationTree Tree()
    {
        var house = StorageLocationId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000f1"));
        var floor = StorageLocationId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000f2"));
        return new LocationTree(
        [
            Node(house, null, StorageLocationKind.Warehouse, "Zürich"),
            Node(floor, house, StorageLocationKind.Floor, "EG"),
            Node(StorageSamples.LocationA, floor, StorageLocationKind.Bin, "F01"),
            Node(StorageSamples.LocationB, floor, StorageLocationKind.Bin, "F02"),
        ]);
    }

    public static ICurrentUser User(params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.Id.Returns(new UserId(StorageSamples.UserId));
        user.UserName.Returns("tester");
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    public static ICurrentUser Editor() =>
        User(CustomerStoragePermissions.GoodsView, CustomerStoragePermissions.GoodsEdit, CustomerStoragePermissions.GoodsDelete);

    public CreateCustomerGoodsHandler CreateHandler(ICurrentUser? user = null) => new(Goods, Numbers, Names, user ?? Editor());

    public UpdateCustomerGoodsHandler UpdateHandler(ICurrentUser? user = null) => new(Goods, user ?? Editor());

    public DeleteCustomerGoodsHandler DeleteHandler(ICurrentUser? user = null) =>
        new(Goods, Journal, Store, Occupancy, Clock, user ?? Editor());

    public TransferCustomerGoodsHandler TransferHandler(ICurrentUser? user = null) =>
        new(Goods, Journal, Store, Occupancy, Names, Clock, user ?? Editor());

    public SearchCustomerGoodsHandler SearchHandler(ICurrentUser? user = null) => new(Store, Locations, user ?? Editor());

    public GetCustomerGoodHandler GetHandler(ICurrentUser? user = null) => new(Store, Locations, user ?? Editor());

    public ListCustomerGoodsByIdsHandler ByIdsHandler(ICurrentUser? user = null) => new(Store, Locations, user ?? Editor());

    public BuildGoodsListHandler PrintHandler(ICurrentUser? user = null) =>
        new(Store, Locations, Names, Layouts, Renderer, Merger, Clock, user ?? Editor(), NullLogger<BuildGoodsListHandler>.Instance);

    /// <summary>Ein Gut im Bestand der Fälschungen (Repository und Lesesicht).</summary>
    public CustomerGood Add(CustomerGood good)
    {
        Goods.Items.Add(good);
        Store.Goods.Add(good);
        return good;
    }

    private static LocationNode Node(StorageLocationId id, StorageLocationId? parent, StorageLocationKind kind, string name) =>
        new(id, parent, kind, name, string.Empty, false, false, true, null, [], 1);
}

/// <summary>Güter im Speicher; «verfolgt» sind alle (wie nach <c>FindManyAsync</c>).</summary>
internal sealed class FakeGoodRepository : ICustomerGoodRepository
{
    public List<CustomerGood> Items { get; } = [];

    public List<CustomerGood> Added { get; } = [];

    public List<CustomerGood> Removed { get; } = [];

    public Task<CustomerGood?> GetByIdAsync(CustomerGoodId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(good => good.Id == id && !Removed.Contains(good)));

    public Task AddAsync(CustomerGood entity, CancellationToken cancellationToken = default)
    {
        Items.Add(entity);
        Added.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(CustomerGood entity)
    {
    }

    public void Remove(CustomerGood entity) => Removed.Add(entity);

    public Task<bool> ExistsAsync(CustomerGoodId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(good => good.Id == id && !Removed.Contains(good)));

    public Task<IReadOnlyList<CustomerGood>> FindManyAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CustomerGood>>([.. Items.Where(good => ids.Contains(good.Id) && !Removed.Contains(good))]);

    public Task<IReadOnlyList<CustomerGood>> ListStoredByLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CustomerGood>>([.. Items.Where(good => good.IsStored && good.RentAccountLineId is { } line && lineIds.Contains(line))]);

    public Task<IReadOnlyList<CustomerGood>> ListStoredAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CustomerGood>>([.. Items.Where(good => good.LocationId is { } location && locationIds.Contains(location))]);

    public Task<bool> LabelInUseAsync(Guid customerId, int labelNumber, CustomerGoodId? except, CancellationToken ct = default) =>
        Task.FromResult(Items.Any(good =>
            !Removed.Contains(good) && good.Id != except && good.CustomerId == customerId && good.LabelNumber == labelNumber));
}

/// <summary>Journal im Speicher.</summary>
internal sealed class FakeJournalRepository : IGoodsJournalRepository
{
    public List<GoodsJournalEntry> Items { get; } = [];

    public List<GoodsJournalEntry> Added { get; } = [];

    public List<GoodsJournalEntry> Updated { get; } = [];

    public Task<GoodsJournalEntry?> GetByIdAsync(GoodsJournalEntryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(entry => entry.Id == id));

    public Task AddAsync(GoodsJournalEntry entity, CancellationToken cancellationToken = default)
    {
        Items.Add(entity);
        Added.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(GoodsJournalEntry entity) => Updated.Add(entity);

    public void Remove(GoodsJournalEntry entity) => throw new InvalidOperationException("Journalzeilen werden nie gelöscht.");

    public Task<bool> ExistsAsync(GoodsJournalEntryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(entry => entry.Id == id));

    public Task<IReadOnlyList<GoodsJournalEntry>> FindManyAsync(IReadOnlyCollection<GoodsJournalEntryId> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<GoodsJournalEntry>>([.. Items.Where(entry => ids.Contains(entry.Id))]);
}

/// <summary>Lesesicht im Speicher (Suche wie die Umsetzung, nur ohne SQL).</summary>
internal sealed class FakeGoodsReadStore : IGoodsReadStore
{
    public List<CustomerGood> Goods { get; } = [];

    public Dictionary<RentAccountLineId, GoodsLineOrder> LineOrders { get; } = [];

    public (Guid CustomerId, string? Search, int Page, int PageSize)? LastSearch { get; private set; }

    public Task<CustomerGoodsPage> SearchAsync(Guid customerId, string? search, int page, int pageSize, CancellationToken ct = default)
    {
        LastSearch = (customerId, search, page, pageSize);
        var hits = Ordered(Goods.Where(good => good.CustomerId == customerId)).ToList();
        return Task.FromResult(new CustomerGoodsPage([.. hits.Skip((page - 1) * pageSize).Take(pageSize)], hits.Count));
    }

    public Task<CustomerGood?> FindAsync(CustomerGoodId id, CancellationToken ct = default) =>
        Task.FromResult(Goods.FirstOrDefault(good => good.Id == id));

    public List<IReadOnlyCollection<CustomerGoodId>> ByIdsCalls { get; } = [];

    public Task<IReadOnlyList<CustomerGood>> ListByIdsAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct = default)
    {
        ByIdsCalls.Add([.. ids]);
        return Task.FromResult<IReadOnlyList<CustomerGood>>([.. Goods.Where(good => ids.Contains(good.Id))]);
    }

    public Task<IReadOnlyList<CustomerGood>> ListForPrintAsync(Guid customerId, int maxRows, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CustomerGood>>([.. Ordered(Goods.Where(good => good.CustomerId == customerId)).Take(maxRows)]);

    public Task<IReadOnlyDictionary<RentAccountLineId, GoodsLineOrder>> OrdersOfLinesAsync(
        IReadOnlyCollection<RentAccountLineId> lineIds,
        CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<RentAccountLineId, GoodsLineOrder>>(
            LineOrders.Where(pair => lineIds.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));

    private static IEnumerable<CustomerGood> Ordered(IEnumerable<CustomerGood> goods) =>
        goods.OrderBy(good => good.LabelNumber is null).ThenBy(good => good.LabelNumber).ThenBy(good => good.UniqueNumber);
}

/// <summary>Merkt sich die Orte jedes Aufrufs.</summary>
internal sealed class FakeOccupancyWriter : IOccupancyWriter
{
    public List<IReadOnlyCollection<StorageLocationId>> Calls { get; } = [];

    public Task ReplaceAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default)
    {
        Calls.Add([.. locationIds]);
        return Task.CompletedTask;
    }
}

/// <summary>Zähler im Speicher: Nr. ab 5001, Etiketten je Kunde ab 101 bzw. 600'001.</summary>
internal sealed class FakeNumberAllocator : IGoodsNumberAllocator
{
    private int _unique = 5000;
    private readonly Dictionary<(Guid, bool), int> _labels = [];

    public Task<IReadOnlyList<int>> NextUniqueNumbersAsync(int count, CancellationToken ct = default)
    {
        var first = _unique + 1;
        _unique += count;
        return Task.FromResult<IReadOnlyList<int>>([.. Enumerable.Range(first, count)]);
    }

    public Task<IReadOnlyList<int>> NextLabelNumbersAsync(Guid customerId, bool isCrate, int count, CancellationToken ct = default)
    {
        var last = _labels.TryGetValue((customerId, isCrate), out var value) ? value : isCrate ? 600_000 : 100;
        _labels[(customerId, isCrate)] = last + count;
        return Task.FromResult<IReadOnlyList<int>>([.. Enumerable.Range(last + 1, count)]);
    }
}
