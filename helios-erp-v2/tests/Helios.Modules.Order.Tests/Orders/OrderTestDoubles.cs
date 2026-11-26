using FluentResults;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Tests.Orders;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class OrderTestUser : ICurrentUser
{
    public static readonly Guid AnnaId = Guid.Parse("0a0a0000-0000-4000-8000-00000000a001");

    private readonly HashSet<string> _permissions;

    public OrderTestUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id { get; init; } = new UserId(AnnaId);

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    public static OrderTestUser Editor() => new(OrderPermissions.View, OrderPermissions.Edit, OrderPermissions.Delete);

    public static OrderTestUser Reader() => new(OrderPermissions.View);

    public static OrderTestUser SignedInOnly() => new();

    public static OrderTestUser Anonymous() => new() { IsAuthenticated = false, Id = null };
}

/// <summary>Uhr mit festem Zeitpunkt: 25.11.2026, 09:00 UTC.</summary>
internal sealed class OrderTestClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>
/// Repository im Arbeitsspeicher. Gelöschte Zeilen bleiben in <see cref="All"/>, sind aber wie im
/// echten Speicher nicht mehr sichtbar.
/// </summary>
internal class InMemoryRepository<T, TId>
    where T : AuditableEntity<TId>
    where TId : notnull
{
    private readonly List<T> _items = [];

    public IReadOnlyList<T> All => _items;

    public IEnumerable<T> Visible => _items.Where(item => !item.IsDeleted);

    public int Updates { get; private set; }

    public Task<T?> GetByIdAsync(TId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.FirstOrDefault(item => EqualityComparer<TId>.Default.Equals(item.Id, id)));

    public Task AddAsync(T entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(T entity) => Updates++;

    public void Remove(T entity) => entity.MarkDeleted(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero), "anna");

    public Task<bool> ExistsAsync(TId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.Any(item => EqualityComparer<TId>.Default.Equals(item.Id, id)));
}

internal sealed class InMemoryOrderEntryRepository : InMemoryRepository<OrderEntry, OrderEntryId>, IOrderEntryRepository
{
    public OrderSearch? LastSearch { get; private set; }

    public OrderDossierSearch? LastDossierSearch { get; private set; }

    public int? LastDossierLimit { get; private set; }

    public IReadOnlyList<Guid> DossierIdsToFind { get; set; } = [];

    public OrderDossierFacts Facts { get; set; } = new(0, null);

    public Task<OrderSearchResult> SearchAsync(OrderSearch criteria, int skip, int take, CancellationToken cancellationToken = default)
    {
        LastSearch = criteria;
        var matches = Visible
            .Where(order => criteria.Text is not { } text
                || order.Title.Contains(text, StringComparison.OrdinalIgnoreCase)
                || order.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) == text)
            .Where(order => criteria.DossierId is not { } dossier || order.DossierId == dossier)
            .Where(order => criteria.CustomerId is not { } customer || order.CustomerId == customer)
            .Where(order => criteria.StatusNumbers is not { Count: > 0 } statuses || statuses.Contains(order.Status))
            .OrderBy(order => order.Number)
            .ToList();
        return Task.FromResult(new OrderSearchResult(matches.Skip(skip).Take(take).ToList(), matches.Count));
    }

    public Task<IReadOnlyList<OrderEntry>> ListByDossierAsync(Guid dossierId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderEntry>>(Visible.Where(order => order.DossierId == dossierId).OrderBy(order => order.Number).ToList());

    public Task<IReadOnlyList<OrderEntry>> ListByQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderEntry>>(Visible.Where(order => order.QuotationId == quotationId).OrderBy(order => order.Number).ToList());

    public Task<IReadOnlyList<OrderEntry>> ListByIdsAsync(IReadOnlyCollection<OrderEntryId> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderEntry>>(Visible.Where(order => ids.Contains(order.Id)).ToList());

    public Task<bool> ExistsNumberAsync(int number, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.Any(order => order.Number == number));

    public Task<IReadOnlyList<OrderEntry>> ListSubOrdersAsync(OrderEntryId parentId, CancellationToken cancellationToken = default)
    {
        var found = new List<OrderEntry>();
        var level = new List<OrderEntryId> { parentId };
        var seen = new HashSet<OrderEntryId> { parentId };
        while (level.Count > 0)
        {
            var children = Visible.Where(order => order.ParentOrderId is { } parent && level.Contains(parent)).ToList();
            level = [];
            foreach (var child in children.Where(child => seen.Add(child.Id)))
            {
                found.Add(child);
                level.Add(child.Id);
            }
        }

        return Task.FromResult<IReadOnlyList<OrderEntry>>(found);
    }

    public Task<OrderEntry?> FindIncludingDeletedAsync(OrderEntryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(All.FirstOrDefault(order => order.Id == id));

    public Task<IReadOnlyList<OrderQuotationLink>> ListQuotationLinksAsync(DateTimeOffset deletedSince, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderQuotationLink>>(All
            .Where(order => order.QuotationId is not null && (!order.IsDeleted || order.DeletedAt >= deletedSince))
            .Select(order => new OrderQuotationLink(order.Id, order.QuotationId!.Value, order.IsDeleted, order.DeletedAt))
            .ToList());

    public Task<IReadOnlyList<Guid>> FindDossierIdsAsync(OrderDossierSearch criteria, int limit, CancellationToken cancellationToken = default)
    {
        LastDossierSearch = criteria;
        LastDossierLimit = limit;
        return Task.FromResult<IReadOnlyList<Guid>>(DossierIdsToFind.Take(limit).ToList());
    }

    public Task<OrderDossierFacts> GetDossierFactsAsync(Guid dossierId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Facts);

    public Task<bool> IsCurrencyUsedAsync(Guid currencyId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.Any(order => order.CurrencyId == currencyId));
}

internal sealed class InMemoryOrderTaskRepository : InMemoryRepository<OrderTask, OrderTaskId>, IOrderTaskRepository
{
    public Task<IReadOnlyList<OrderTask>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTask>>(Visible.Where(task => task.OrderId == orderId).OrderBy(task => task.DateFrom).ThenBy(task => task.Number).ToList());

    public Task<IReadOnlyList<OrderTask>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTask>>(Visible.Where(task => orderIds.Contains(task.OrderId)).ToList());

    public Task<int> NextNumberAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.Where(task => task.OrderId == orderId).Select(task => task.Number).DefaultIfEmpty(0).Max() + 1);

    public Task<IReadOnlyList<OrderTask>> ListByDateAsync(DateOnly from, DateOnly to, Guid? schedulingDepartmentId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTask>>(Visible.Where(task => task.DateFrom >= from && task.DateFrom <= to).ToList());

    public Task<IReadOnlyDictionary<OrderEntryId, int>> CountByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<OrderEntryId, int>>(Visible
            .Where(task => orderIds.Contains(task.OrderId))
            .GroupBy(task => task.OrderId)
            .ToDictionary(group => group.Key, group => group.Count()));
}

internal sealed class InMemoryOrderPositionRepository : InMemoryRepository<OrderPosition, OrderPositionId>, IOrderPositionRepository
{
    public Task<IReadOnlyList<OrderPosition>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderPosition>>(Visible.Where(position => position.OrderId == orderId).ToList());

    public Task<IReadOnlyList<OrderPosition>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderPosition>>(Visible.Where(position => position.TaskId == taskId).OrderBy(position => position.Sequence).ToList());

    public Task<IReadOnlyList<OrderPosition>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderPosition>>(Visible.Where(position => position.InvoiceId == invoiceId).ToList());

    public Task<int> NextSequenceAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(All.Where(position => position.TaskId == taskId).Select(position => position.Sequence).DefaultIfEmpty(0).Max() + 1);
}

internal sealed class InMemoryOrderTaskAddressRepository : InMemoryRepository<OrderTaskAddress, OrderTaskAddressId>, IOrderTaskAddressRepository
{
    public Task<IReadOnlyList<OrderTaskAddress>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAddress>>(Visible.Where(address => address.TaskId == taskId).OrderBy(address => address.SortOrder).ToList());

    public Task<IReadOnlyList<OrderTaskAddress>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAddress>>(Visible.Where(address => taskIds.Contains(address.TaskId)).ToList());

    public Task<int> NextSortOrderAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.Where(address => address.TaskId == taskId).Select(address => address.SortOrder).DefaultIfEmpty(0).Max() + 1);
}

internal sealed class InMemoryOrderTaskRequirementRepository : InMemoryRepository<OrderTaskRequirement, OrderTaskRequirementId>, IOrderTaskRequirementRepository
{
    public Task<IReadOnlyList<OrderTaskRequirement>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskRequirement>>(Visible.Where(requirement => requirement.TaskId == taskId).ToList());

    public Task<IReadOnlyList<OrderTaskRequirement>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskRequirement>>(Visible.Where(requirement => taskIds.Contains(requirement.TaskId)).ToList());

    public Task<int> CountByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.Count(requirement => requirement.TaskId == taskId));
}

internal sealed class InMemoryOrderTaskAssignmentRepository : InMemoryRepository<OrderTaskAssignment, OrderTaskAssignmentId>, IOrderTaskAssignmentRepository
{
    public Task<IReadOnlyList<OrderTaskAssignment>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAssignment>>(Visible.Where(assignment => assignment.TaskId == taskId).ToList());

    public Task<IReadOnlyList<OrderTaskAssignment>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAssignment>>(Visible.Where(assignment => taskIds.Contains(assignment.TaskId)).ToList());

    public Task<IReadOnlyList<OrderTaskAssignment>> ListBusyAsync(DateOnly from, DateOnly to, int? resourceKind, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTaskAssignment>>([]);
}

internal sealed class InMemoryOrderCarrierRepository : InMemoryRepository<OrderCarrier, OrderCarrierId>, IOrderCarrierRepository
{
    public Task<IReadOnlyList<OrderCarrier>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderCarrier>>(Visible.Where(carrier => carrier.OrderId == orderId).ToList());
}

internal sealed class InMemoryOrderClaimRepository : InMemoryRepository<OrderClaim, OrderClaimId>, IOrderClaimRepository
{
    public Task<IReadOnlyList<OrderClaim>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderClaim>>(Visible.Where(claim => claim.OrderId == orderId).ToList());
}

internal sealed class InMemoryOrderTotalsRepository : InMemoryRepository<OrderTotals, OrderEntryId>, IOrderTotalsRepository
{
    public Task<IReadOnlyList<OrderTotals>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OrderTotals>>(Visible.Where(row => orderIds.Contains(row.OrderId)).ToList());
}

/// <summary>Nummern wie die echte Vergabe: Bereichsnummer × 100'000 + laufende Nummer.</summary>
internal sealed class TestOrderNumberAllocator : IOrderNumberAllocator
{
    private readonly Dictionary<int, int> _counters = [];

    public List<int> Calls { get; } = [];

    public Task<int> NextAsync(int departmentNumber, CancellationToken cancellationToken = default)
    {
        Calls.Add(departmentNumber);
        var next = _counters.GetValueOrDefault(departmentNumber) + 1;
        _counters[departmentNumber] = next;
        return Task.FromResult(OrderNumbering.Compose(departmentNumber, next));
    }
}

internal sealed class TestDossierDirectory : IDossierDirectory
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, DossierReference> Dossiers { get; } = [];

    public int ManyCalls { get; private set; }

    public Task<DossierReference?> GetAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult(Dossiers.GetValueOrDefault(dossierId));

    public Task<IReadOnlyList<DossierReference>> GetManyAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken)
    {
        ManyCalls++;
        return Task.FromResult<IReadOnlyList<DossierReference>>(dossierIds.Where(Dossiers.ContainsKey).Select(id => Dossiers[id]).ToList());
    }

    public DossierReference Add(
        Guid? customerId,
        Guid departmentId,
        Guid? branchId = null,
        bool isActive = true,
        bool isOpen = true,
        DateOnly? closingDate = null,
        bool isDeleted = false,
        DateOnly? orderDate = null,
        BusinessResponsibles? responsibles = null,
        long number = 26_0001)
    {
        var dossier = new DossierReference(
            Guid.NewGuid(),
            number,
            customerId,
            departmentId,
            branchId,
            responsibles ?? new BusinessResponsibles(null, null, null),
            orderDate,
            null,
            isActive,
            isOpen,
            closingDate,
            isDeleted);
        Dossiers[dossier.Id] = dossier;
        return dossier;
    }
}

internal sealed class TestCustomerDirectory : ICustomerDirectory
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, CustomerReference> Customers { get; } = [];

    public Task<CustomerReference?> GetAsync(Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult(Customers.GetValueOrDefault(customerId));

    public CustomerReference Add(
        Guid? addressId = null,
        Guid? currencyId = null,
        Guid? priceListId = null,
        int paymentTermNumber = 0,
        bool isBlocked = false,
        bool isActive = true,
        int number = 4711)
    {
        var customer = new CustomerReference(Guid.NewGuid(), number, "Muster AG", addressId, currencyId, priceListId, paymentTermNumber, isBlocked, isActive);
        Customers[customer.Id] = customer;
        return customer;
    }
}

internal sealed class TestDepartmentDirectory : IDepartmentDirectory
{
    public static readonly Guid Zurich = Guid.Parse("0d0d0000-0000-4000-8000-000000000003");

    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, DepartmentReference> Departments { get; } = new()
    {
        [Zurich] = new DepartmentReference(Zurich, 3, "ZH", false),
    };

    public Task<DepartmentReference?> GetAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Departments.GetValueOrDefault(departmentId));
}

internal sealed class TestCurrencyRates : ICurrencyRates
{
    public static readonly Guid Chf = Guid.Parse("0c0c0000-0000-4000-8000-000000000001");

    public static readonly Guid Eur = Guid.Parse("0c0c0000-0000-4000-8000-000000000002");

    public bool IsAvailable => true;

    public Dictionary<Guid, decimal> Rates { get; } = new() { [Eur] = 0.95m };

    public List<(Guid CurrencyId, DateOnly Date)> Calls { get; } = [];

    public Task<CurrencyRate> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken)
    {
        Calls.Add((currencyId, date));
        return Task.FromResult(Rates.TryGetValue(currencyId, out var rate)
            ? new CurrencyRate(currencyId, "EUR", rate, true)
            : new CurrencyRate(currencyId, string.Empty, 1m, false));
    }

    public Task<BaseCurrency> GetBaseCurrencyAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new BaseCurrency(Chf, BaseCurrency.ChfIsoCode));
}

internal sealed class TestItemCatalog : IItemCatalog
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, decimal> Prices { get; } = [];

    public List<(Guid ItemId, DateOnly Date, Guid? PriceListId)> PriceCalls { get; } = [];

    public Task<ItemSnapshot?> GetAsync(Guid itemId, string language, CancellationToken cancellationToken) =>
        Task.FromResult<ItemSnapshot?>(null);

    public Task<decimal> FindUnitPriceAsync(Guid itemId, DateOnly date, Guid? priceListId, CancellationToken cancellationToken)
    {
        PriceCalls.Add((itemId, date, priceListId));
        return Task.FromResult(Prices.GetValueOrDefault(itemId));
    }
}

internal sealed class TestQuotationSource : IQuotationHandoverSource
{
    public bool IsAvailable { get; set; } = true;

    public Dictionary<Guid, QuotationHandover> Handovers { get; } = [];

    public List<(Guid QuotationId, Guid OrderId)> Marked { get; } = [];

    public List<(Guid QuotationId, Guid OrderId)> Released { get; } = [];

    public bool FailMessages { get; set; }

    public Task<Result<QuotationHandover>> GetAsync(Guid quotationId, CancellationToken cancellationToken) =>
        Task.FromResult(Handovers.TryGetValue(quotationId, out var handover)
            ? Result.Ok(handover)
            : Result.Fail<QuotationHandover>(new NotFoundError("Offerte", quotationId)));

    public Task<Result> MarkOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken)
    {
        Marked.Add((quotationId, orderId));
        return Task.FromResult(FailMessages ? Result.Fail("Offerte nicht erreichbar") : Result.Ok());
    }

    public Task<Result> ReleaseOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken)
    {
        Released.Add((quotationId, orderId));
        return Task.FromResult(FailMessages ? Result.Fail("Offerte nicht erreichbar") : Result.Ok());
    }
}

/// <summary>Hält fest, welche Aufträge neu gerechnet werden sollten.</summary>
internal sealed class RecordingRecalculator : IOrderRecalculator
{
    public List<OrderEntryId> Calls { get; } = [];

    public Task RecalculateAsync(OrderEntryId orderId, CancellationToken cancellationToken)
    {
        Calls.Add(orderId);
        return Task.CompletedTask;
    }
}
