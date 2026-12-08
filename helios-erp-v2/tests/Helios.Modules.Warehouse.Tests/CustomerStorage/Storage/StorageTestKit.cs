using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Storage;

/// <summary>
/// Testumgebung der Maske «Kundenlager» (Paket KS): Auftrag, Positionen, Konten, Zeilen, Güter und Journale im
/// Speicher; Repositories und Ports als NSubstitute-Fälschungen über Listen.
/// </summary>
internal sealed class StorageTestKit
{
    public static readonly Guid DepartmentId = Guid.Parse("6b000000-0000-4000-8000-0000000000d1");

    public static readonly Guid OtherDepartmentId = Guid.Parse("6b000000-0000-4000-8000-0000000000d2");

    public static readonly Guid DossierId = Guid.Parse("6b000000-0000-4000-8000-0000000000e2");

    public static readonly Guid ItemId = Guid.Parse("6b000000-0000-4000-8000-0000000000e3");

    public static readonly Guid PositionId = Guid.Parse("6b000000-0000-4000-8000-0000000000e4");

    public static readonly Guid TaskId = Guid.Parse("6b000000-0000-4000-8000-0000000000e5");

    public static readonly Guid AddressId = Guid.Parse("6b000000-0000-4000-8000-0000000000e6");

    public static readonly Guid BoxItemId = Guid.Parse("6b000000-0000-4000-8000-0000000000e7");

    public static readonly StorageLocationId House = StorageLocationId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000f1"));

    public static readonly StorageLocationId Floor = StorageLocationId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000f2"));

    /// <summary>Lagerort eines anderen Bereichs (nicht wählbar für Benutzer des Bereichs <see cref="DepartmentId"/>).</summary>
    public static readonly StorageLocationId ForeignBin = StorageLocationId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000f5"));

    public static readonly StorageLocationId ForeignHouse = StorageLocationId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000f3"));

    public StorageTestKit()
    {
        Clock.UtcNow.Returns(StorageSamples.Now);
        Clock.Today.Returns(StorageSamples.Day);

        Orders.IsAvailable.Returns(true);
        Orders.GetRentOrdersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<StorageRentOrder>>(
                [.. OrderList.Where(order => call.Arg<IReadOnlyCollection<Guid>>().Contains(order.Id))]));
        Orders.ListRentPositionsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<StorageRentPosition>>(
                [.. Positions.Where(position => call.Arg<IReadOnlyCollection<Guid>>().Contains(position.OrderId))]));
        Orders.SearchRentOrdersAsync(Arg.Any<StorageRentOrderCriteria>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                SearchCriteria.Add(call.Arg<StorageRentOrderCriteria>());
                var page = call.ArgAt<int>(1);
                var size = call.ArgAt<int>(2);
                return Task.FromResult(Result.Ok(PagedResult<StorageRentOrder>.Create([.. OrderList], page, size, OrderList.Count)));
            });

        Invoices.IsAvailable.Returns(true);

        Names.IsAvailable.Returns(true);
        Names.GetCustomersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseCustomer>>(
                [.. Customers.Where(customer => call.Arg<IReadOnlyCollection<Guid>>().Contains(customer.Id))]));
        Names.GetAddressesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseAddress>>(
                [.. Addresses.Where(address => call.Arg<IReadOnlyCollection<Guid>>().Contains(address.Id))]));
        Names.GetDossiersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseDossier>>(
                [.. Dossiers.Where(dossier => call.Arg<IReadOnlyCollection<Guid>>().Contains(dossier.Id))]));
        Names.GetUserDepartmentIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Guid?>(DepartmentId));
        Names.GetDepartmentsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WarehouseDepartment>>(
            [
                new WarehouseDepartment(DepartmentId, 1, 1, "Zürich", false, []),
                new WarehouseDepartment(OtherDepartmentId, 2, 2, "Basel", false, []),
            ]));

        Items.IsAvailable.Returns(true);
        Items.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseItem>>(
                [.. ItemList.Where(item => call.Arg<IReadOnlyCollection<Guid>>().Contains(item.Id))]));

        Locations.GetAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(new StorageLocationView(Tree())));

        Accounts.GetByIdAsync(Arg.Any<RentAccountId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(AccountList.FirstOrDefault(account => account.Id == call.Arg<RentAccountId>())));
        Accounts.FindAsync(Arg.Any<Guid>(), Arg.Any<RentAccountKind>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(AccountList.FirstOrDefault(account =>
                account.CustomerId == call.Arg<Guid>() && account.Kind == call.Arg<RentAccountKind>())));
        Accounts.AddAsync(Arg.Any<RentAccount>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                AccountList.Add(call.Arg<RentAccount>());
                AddedAccounts.Add(call.Arg<RentAccount>());
                return Task.CompletedTask;
            });

        Lines.GetByIdAsync(Arg.Any<RentAccountLineId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(LineList.FirstOrDefault(line => line.Id == call.Arg<RentAccountLineId>())));
        Lines.GetWithEntriesAsync(Arg.Any<RentAccountLineId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(LineList.FirstOrDefault(line => line.Id == call.Arg<RentAccountLineId>())));
        Lines.ListByOrdersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<RentAccountLine>>(
                [.. LineList.Where(line => call.Arg<IReadOnlyCollection<Guid>>().Contains(line.OrderId) && (!call.Arg<bool>() || !line.IsClosed))]));
        Lines.AddAsync(Arg.Any<RentAccountLine>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                LineList.Add(call.Arg<RentAccountLine>());
                AddedLines.Add(call.Arg<RentAccountLine>());
                return Task.CompletedTask;
            });

        Links.ListByOrdersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<CustomerStoragePosition>>(
                [.. LinkList.Where(link => call.Arg<IReadOnlyCollection<Guid>>().Contains(link.OrderId))]));
        Links.AddAsync(Arg.Any<CustomerStoragePosition>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                LinkList.Add(call.Arg<CustomerStoragePosition>());
                AddedLinks.Add(call.Arg<CustomerStoragePosition>());
                return Task.CompletedTask;
            });

        Goods.GetByIdAsync(Arg.Any<CustomerGoodId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(GoodList.FirstOrDefault(good => good.Id == call.Arg<CustomerGoodId>())));
        Goods.FindManyAsync(Arg.Any<IReadOnlyCollection<CustomerGoodId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<CustomerGood>>(
                [.. GoodList.Where(good => call.Arg<IReadOnlyCollection<CustomerGoodId>>().Contains(good.Id))]));
        Goods.ListStoredByLinesAsync(Arg.Any<IReadOnlyCollection<RentAccountLineId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<CustomerGood>>(
                [.. GoodList.Where(good => good.IsStored && good.RentAccountLineId is { } line && call.Arg<IReadOnlyCollection<RentAccountLineId>>().Contains(line))]));

        Journal.AddAsync(Arg.Any<GoodsJournalEntry>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                JournalAdded.Add(call.Arg<GoodsJournalEntry>());
                return Task.CompletedTask;
            });

        Occupancy.ReplaceAsync(Arg.Any<IReadOnlyCollection<StorageLocationId>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                OccupancyCalls.Add([.. call.Arg<IReadOnlyCollection<StorageLocationId>>()]);
                return Task.CompletedTask;
            });

        Layouts.IsAvailable.Returns(true);
        Layouts.GetAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok<WarehousePrintLayout?>(null)));
        Renderer.RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                Rendered.Add(call.Arg<PrintDocument>());
                return Task.FromResult(new RenderedPdf([1, 2, 3], 2));
            });

        Order = NewOrder(StorageSamples.OrderId, 300_000_01, DepartmentId, StorageSamples.CustomerId);
        OrderList.Add(Order);
        Positions.Add(NewPosition(PositionId, Order.Id, 1, ItemId));
    }

    public StorageRentOrder Order { get; }

    public ICustomerStorageOrderDirectory Orders { get; } = Substitute.For<ICustomerStorageOrderDirectory>();

    public ICustomerStorageInvoiceLookup Invoices { get; } = Substitute.For<ICustomerStorageInvoiceLookup>();

    public FakeStorageReadStore Store { get; } = new();

    public IWarehouseNames Names { get; } = Substitute.For<IWarehouseNames>();

    public IWarehouseItemCatalog Items { get; } = Substitute.For<IWarehouseItemCatalog>();

    public IStorageLocations Locations { get; } = Substitute.For<IStorageLocations>();

    public IRentAccountRepository Accounts { get; } = Substitute.For<IRentAccountRepository>();

    /// <summary>Sofortige Speicherung von «Konto eröffnen» (Vorgabe: gelingt ohne Wirkung).</summary>
    public IStorageAccountSave Saver { get; } = Substitute.For<IStorageAccountSave>();

    public IRentAccountLineRepository Lines { get; } = Substitute.For<IRentAccountLineRepository>();

    public ICustomerStoragePositionRepository Links { get; } = Substitute.For<ICustomerStoragePositionRepository>();

    public ICustomerGoodRepository Goods { get; } = Substitute.For<ICustomerGoodRepository>();

    public IGoodsJournalRepository Journal { get; } = Substitute.For<IGoodsJournalRepository>();

    public IOccupancyWriter Occupancy { get; } = Substitute.For<IOccupancyWriter>();

    public IWarehousePrintLayoutSource Layouts { get; } = Substitute.For<IWarehousePrintLayoutSource>();

    public IPdfRenderer Renderer { get; } = Substitute.For<IPdfRenderer>();

    public IDateTimeProvider Clock { get; } = Substitute.For<IDateTimeProvider>();

    public List<StorageRentOrder> OrderList { get; } = [];

    public List<StorageRentPosition> Positions { get; } = [];

    public List<RentAccount> AccountList { get; } = [];

    public List<RentAccount> AddedAccounts { get; } = [];

    public List<RentAccountLine> LineList { get; } = [];

    public List<RentAccountLine> AddedLines { get; } = [];

    public List<CustomerStoragePosition> LinkList { get; } = [];

    public List<CustomerStoragePosition> AddedLinks { get; } = [];

    public List<CustomerGood> GoodList { get; } = [];

    public List<GoodsJournalEntry> JournalAdded { get; } = [];

    public List<IReadOnlyCollection<StorageLocationId>> OccupancyCalls { get; } = [];

    public List<StorageRentOrderCriteria> SearchCriteria { get; } = [];

    public List<PrintDocument> Rendered { get; } = [];

    public List<WarehouseCustomer> Customers { get; } =
    [
        new(StorageSamples.CustomerId, 30000202, "Muster AG", AddressId, true, false),
        new(StorageSamples.OtherCustomerId, 30000303, "Beispiel GmbH", null, true, false),
    ];

    public List<WarehouseAddress> Addresses { get; } = [new(AddressId, "Muster AG, Bahnhofstrasse 1, 8001 Zürich", "de")];

    public List<WarehouseDossier> Dossiers { get; } =
        [new(DossierId, 4711, "Umzug Muster", DepartmentId, null, StorageSamples.CustomerId, null, true, true, false, false)];

    public List<WarehouseItem> ItemList { get; } =
    [
        new(ItemId, "LM-01", "Lagermiete m3", RentLineRules.RentGroupType, true, null, null, false, false, false, true),
        new(BoxItemId, "LB-01", "Lagerbox", RentLineRules.RentGroupType, true, null, null, false, false, true, true),
    ];

    /// <summary>
    /// Zürich (Bereich <see cref="DepartmentId"/>) mit EG und den Fächern A und B; Basel (Bereich
    /// <see cref="OtherDepartmentId"/>) mit einem Fach.
    /// </summary>
    public static LocationTree Tree() =>
        new(
        [
            Node(House, null, StorageLocationKind.Warehouse, "Zürich", DepartmentId),
            Node(Floor, House, StorageLocationKind.Floor, "EG", null),
            Node(StorageSamples.LocationA, Floor, StorageLocationKind.Bin, "F01", null),
            Node(StorageSamples.LocationB, Floor, StorageLocationKind.Bin, "F02", null),
            Node(ForeignHouse, null, StorageLocationKind.Warehouse, "Basel", OtherDepartmentId),
            Node(ForeignBin, ForeignHouse, StorageLocationKind.Bin, "B01", null),
        ]);

    public static ICurrentUser User(params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.Id.Returns(new UserId(StorageSamples.UserId));
        user.UserName.Returns("tester");
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    /// <summary>Benutzer mit Lese- und Schreibrecht im Bereich <see cref="DepartmentId"/>.</summary>
    public static ICurrentUser Editor() => User(CustomerStoragePermissions.StorageView, CustomerStoragePermissions.StorageEdit);

    public static ICurrentUser Viewer() => User(CustomerStoragePermissions.StorageView);

    public static ICurrentUser Administrator() =>
        User(CustomerStoragePermissions.StorageView, CustomerStoragePermissions.StorageEdit, WarehousePermissions.Administrator);

    public static StorageRentOrder NewOrder(Guid id, int number, Guid departmentId, Guid? customerId, Guid? dossierId = null, bool isDeleted = false) =>
        new(id, number, "Lager Muster", new DateOnly(2026, 11, 2), departmentId, null, customerId, null, dossierId ?? DossierId, "anlage", StorageSamples.Now, null, null, isDeleted);

    public static StorageRentPosition NewPosition(Guid positionId, Guid orderId, int taskNumber, Guid itemId, bool isWarehouseRent = true, int groupType = RentLineRules.RentGroupType, bool isDeleted = false) =>
        new(positionId, orderId, TaskId, taskNumber, null, itemId, "LM-01", "Lagermiete m3", groupType, isWarehouseRent, 1m, isDeleted);

    /// <summary>Konto «Kundenlager» des Kunden (einmal je Kunde).</summary>
    public RentAccount StorageAccount(Guid? customerId = null, RentAccountKind kind = RentAccountKind.CustomerStorage)
    {
        var customer = customerId ?? StorageSamples.CustomerId;
        var existing = AccountList.FirstOrDefault(account => account.CustomerId == customer && account.Kind == kind);
        if (existing is not null)
        {
            return existing;
        }

        var account = RentAccount.Create(customer, kind, DepartmentId);
        AccountList.Add(account);
        return account;
    }

    /// <summary>Lagermiete-Zeile des Auftrags auf dem Konto «Kundenlager».</summary>
    public RentAccountLine AddLine(Guid? positionId = null, Guid? orderId = null, Guid? departmentId = null, RentAccountKind kind = RentAccountKind.CustomerStorage, Guid? itemId = null)
    {
        var account = StorageAccount(kind: kind);
        var reference = new RentLineReference(
            orderId ?? Order.Id,
            TaskId,
            positionId ?? PositionId,
            Order.Number,
            Order.OrderDate,
            1,
            DossierId,
            4711,
            departmentId ?? DepartmentId,
            null,
            null,
            IsOrderDeleted: false);
        var line = RentAccountLine.Create(account.Id, reference, new RentItemSnapshot(itemId ?? ItemId, RentLineRules.RentGroupType, true, false), StorageSamples.Now);
        LineList.Add(line);
        Store.Lines.Add(new StorageLineView(line, account.CustomerId));
        return line;
    }

    /// <summary>Einlagerung auf die Zeile (Journal «Lieferung»).</summary>
    public static RentJournalEntry Deliver(RentAccountLine line, decimal quantity, DateOnly valueDate) =>
        line.Deliver(RentJournalEntryId.New(), quantity, valueDate, "Einlagerung", RentEntrySource.Manual, positionId: null, movementId: null, StorageSamples.Now);

    public static RentJournalEntry Return(RentAccountLine line, decimal quantity, DateOnly valueDate) =>
        line.Return(RentJournalEntryId.New(), quantity, valueDate, "Auslagerung", RentEntrySource.Manual, movementId: null, StorageSamples.Now);

    /// <summary>Gut im Bestand (Repository und Lesesicht).</summary>
    public CustomerGood AddGood(CustomerGood good)
    {
        GoodList.Add(good);
        Store.Goods.Add(good);
        return good;
    }

    /// <summary>Neues Gut ohne Ort (Etikett, Nr. und Menge wählbar).</summary>
    public CustomerGood NewGood(int uniqueNumber, int label, decimal quantity = 1m, Guid? customerId = null, string description = "Sofa")
    {
        var good = CustomerGood.Create(customerId ?? StorageSamples.CustomerId, uniqueNumber, label, false);
        good.Update(new CustomerGoodData(description, string.Empty, "Herr Muster", label, quantity, 0m, null));
        return AddGood(good);
    }

    /// <summary>Gut an <paramref name="location"/> auf der Zeile.</summary>
    public CustomerGood StoredGood(RentAccountLine line, int uniqueNumber, int label, decimal quantity = 1m, StorageLocationId? location = null)
    {
        var good = NewGood(uniqueNumber, label, quantity);
        good.Place(location ?? StorageSamples.LocationA, line.Id, StorageSamples.Day);
        return good;
    }

    public static string? RuleOf(ResultBase result) =>
        result.Errors.OfType<BusinessRuleError>()
            .Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null)
            .FirstOrDefault();

    public OpenStorageAccountHandler OpenHandler(ICurrentUser? user = null) =>
        new(Orders, Accounts, Lines, Links, Names, Items, Saver, Clock, user ?? Editor());

    public BookRentLineHandler BookLineHandler(ICurrentUser? user = null) =>
        new(Lines, Accounts, Goods, Journal, Occupancy, Names, Clock, user ?? Editor());

    public SetRentLineClosedHandler CloseHandler(ICurrentUser? user = null) => new(Lines, Accounts, Names, Clock, user ?? Editor());

    public StoreGoodsHandler StoreHandler(ICurrentUser? user = null) =>
        new(Orders, Lines, Accounts, Goods, Journal, Occupancy, Locations, Names, Clock, user ?? Editor());

    public BookGoodHandler BookGoodHandler(ICurrentUser? user = null) =>
        new(Goods, Lines, Journal, Occupancy, Locations, Names, Clock, user ?? Editor());

    public RemoveGoodsHandler RemoveHandler(ICurrentUser? user = null) =>
        new(Orders, Lines, Goods, Journal, Occupancy, Names, Clock, user ?? Editor());

    public SearchStorageOrdersHandler SearchHandler(ICurrentUser? user = null) => new(Orders, Invoices, Store, Names, user ?? Viewer());

    public GetStorageOrderHandler GetHandler(ICurrentUser? user = null) => new(Orders, Store, Names, Items, Locations, user ?? Viewer());

    public ListStorageRentJournalHandler RentJournalHandler(ICurrentUser? user = null) => new(Orders, Store, Names, Items, user ?? Viewer());

    public ListStorageGoodsJournalHandler GoodsJournalHandler(ICurrentUser? user = null) => new(Orders, Store, Names, Locations, user ?? Viewer());

    public ListSelectableGoodsHandler SelectableHandler(ICurrentUser? user = null) => new(Orders, Store, Names, user ?? Viewer());

    public GetCustomerStorageCapabilitiesHandler CapabilitiesHandler(ICurrentUser? user = null) => new(Orders, Invoices, Names, Layouts, user ?? Viewer());

    public BuildCustomerStorageListHandler ListHandler(ICurrentUser? user = null) =>
        new(Orders, Store, Names, Items, Locations, Layouts, Renderer, Clock, user ?? Viewer(), NullLogger<BuildCustomerStorageListHandler>.Instance);

    public BuildStorageOccupancyListHandler OccupancyHandler(ICurrentUser? user = null) =>
        new(Store, Names, Items, Locations, Layouts, Renderer, Clock, user ?? Viewer(), NullLogger<BuildStorageOccupancyListHandler>.Instance);

    private static LocationNode Node(StorageLocationId id, StorageLocationId? parent, StorageLocationKind kind, string name, Guid? departmentId) =>
        new(id, parent, kind, name, string.Empty, false, false, true, departmentId, [], 1);
}

/// <summary>
/// Lesesicht im Speicher mit der Semantik der Umsetzung (ohne SQL); die Auswahl sucht wie <c>SelectableQuery</c>
/// (Etiketten-Nr. und Nr. genau, Beschreibung und Eigentümer als Teilwort ohne Gross/Klein).
/// </summary>
internal sealed class FakeStorageReadStore : ICustomerStorageReadStore
{
    public List<StorageLineView> Lines { get; } = [];

    public List<Guid> LinkedPositions { get; } = [];

    public List<CustomerGood> Goods { get; } = [];

    public List<RentJournalEntry> RentEntries { get; } = [];

    public List<GoodsJournalEntry> GoodsEntries { get; } = [];

    public List<Guid> OrderIdsByGoods { get; } = [];

    public List<(string? Owner, int? GoodNumber, int Limit)> GoodsSearches { get; } = [];

    public (Guid CustomerId, string? Search, int Page, int PageSize)? LastSelection { get; private set; }

    public Guid? LastBalanceDepartment { get; private set; }

    public int? LastBalanceLimit { get; private set; }

    public Task<IReadOnlyList<StorageLineView>> ListOrderLinesAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StorageLineView>>(
            [.. Lines.Where(view => view.Line.OrderId == orderId).OrderBy(view => view.Line.TaskNumber).ThenBy(view => view.Line.EnteredAt)]);

    public Task<IReadOnlyList<Guid>> ListLinkedPositionIdsAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. LinkedPositions]);

    public Task<IReadOnlyList<CustomerGood>> ListGoodsOfLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CustomerGood>>(
            [.. Goods.Where(good => good.RentAccountLineId is { } line && lineIds.Contains(line))]);

    public Task<StoragePage<RentJournalEntry>> ListRentJournalPageAsync(
        IReadOnlyCollection<RentAccountLineId> lineIds,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var hits = Journal(lineIds).OrderByDescending(entry => entry.ValueDate).ThenByDescending(entry => entry.MovedAt).ToList();
        return Task.FromResult(new StoragePage<RentJournalEntry>([.. hits.Skip((page - 1) * pageSize).Take(pageSize)], hits.Count));
    }

    public Task<IReadOnlyList<RentJournalEntry>> ListRentJournalAsync(IReadOnlyCollection<RentAccountLineId> lineIds, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentJournalEntry>>([.. Journal(lineIds).Take(limit)]);

    public Task<StoragePage<StorageGoodsJournalRow>> ListGoodsJournalPageAsync(
        IReadOnlyCollection<RentAccountLineId> lineIds,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var goods = Goods.Where(good => good.RentAccountLineId is { } line && lineIds.Contains(line)).ToDictionary(good => good.Id);
        var hits = GoodsEntries
            .Where(entry => goods.ContainsKey(entry.GoodId))
            .Select(entry => new StorageGoodsJournalRow(entry, goods[entry.GoodId].Description, goods[entry.GoodId].UniqueNumber, goods[entry.GoodId].LabelNumber))
            .OrderBy(row => row.LabelNumber ?? int.MaxValue)
            .ThenBy(row => row.UniqueNumber)
            .ThenByDescending(row => row.Entry.MovedAt)
            .ToList();
        return Task.FromResult(new StoragePage<StorageGoodsJournalRow>([.. hits.Skip((page - 1) * pageSize).Take(pageSize)], hits.Count));
    }

    public Task<IReadOnlyList<GoodsJournalEntry>> ListGoodsJournalAsync(IReadOnlyCollection<CustomerGoodId> goodIds, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GoodsJournalEntry>>([.. GoodsEntries.Where(entry => goodIds.Contains(entry.GoodId)).Take(limit)]);

    public Task<StoragePage<CustomerGood>> ListSelectableGoodsPageAsync(
        Guid customerId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        LastSelection = (customerId, search, page, pageSize);
        var term = (search ?? string.Empty).Trim();
        var number = int.TryParse(term, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : (int?)null;
        var hits = Goods
            .Where(good => good.CustomerId == customerId && good.LocationId is null && good.Quantity > 0m)
            .Where(good => term.Length == 0
                || good.LabelNumber == number
                || good.UniqueNumber == number
                || good.Description.Contains(term, StringComparison.OrdinalIgnoreCase)
                || good.Owner.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(good => good.LabelNumber ?? int.MaxValue)
            .ThenBy(good => good.UniqueNumber)
            .ToList();
        return Task.FromResult(new StoragePage<CustomerGood>([.. hits.Skip((page - 1) * pageSize).Take(pageSize)], hits.Count));
    }

    public Task<IReadOnlyList<Guid>> FindOrderIdsByGoodsAsync(string? owner, int? goodNumber, int limit, CancellationToken cancellationToken)
    {
        GoodsSearches.Add((owner, goodNumber, limit));
        return Task.FromResult<IReadOnlyList<Guid>>([.. OrderIdsByGoods.Take(limit)]);
    }

    public Task<IReadOnlyList<StorageLineView>> ListBalanceLinesAsync(Guid? departmentId, int limit, CancellationToken cancellationToken)
    {
        LastBalanceDepartment = departmentId;
        LastBalanceLimit = limit;
        return Task.FromResult<IReadOnlyList<StorageLineView>>(
            [.. Lines.Where(view => view.Line.Quantity != view.Line.ReturnedQuantity && (departmentId is null || view.Line.DepartmentId == departmentId)).Take(limit)]);
    }

    public Task<IReadOnlyList<StoredGoodPlace>> ListStoredPlacesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StoredGoodPlace>>(
        [
            .. Goods
                .Where(good => good.LocationId is not null && good.RentAccountLineId is { } line && lineIds.Contains(line))
                .Select(good => new StoredGoodPlace(good.RentAccountLineId!.Value, good.LocationId!.Value, good.LabelNumber, good.UniqueNumber)),
        ]);

    private IEnumerable<RentJournalEntry> Journal(IReadOnlyCollection<RentAccountLineId> lineIds) =>
        RentEntries.Where(entry => lineIds.Contains(entry.LineId));
}
