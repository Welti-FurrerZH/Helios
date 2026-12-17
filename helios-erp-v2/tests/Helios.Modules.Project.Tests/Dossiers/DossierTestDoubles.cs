using FluentResults;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Tests.Dossiers;

/// <summary>Angemeldeter Benutzer mit Id und genau den angegebenen Berechtigungen.</summary>
internal sealed class DossierCurrentUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public DossierCurrentUser(Guid? id, params string[] permissions)
    {
        Id = id is { } value ? UserId.From(value) : null;
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id { get; }

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Sachbearbeiterin Anna (Bereich <see cref="DossierSample.Department"/>) mit Lese- und Änderungsrecht.</summary>
    public static DossierCurrentUser Editor() =>
        new(DossierSample.Anna, DossierPermissions.View, DossierPermissions.Edit);

    /// <summary>Benutzer, der Dossiers nur lesen darf.</summary>
    public static DossierCurrentUser Reader() => new(DossierSample.Anna, DossierPermissions.View);

    /// <summary>Administrator (Kennzeichen der Firmenzuordnung) mit Lese- und Änderungsrecht.</summary>
    public static DossierCurrentUser Administrator() =>
        new(DossierSample.Admin, DossierPermissions.View, DossierPermissions.Edit, DossierPermissions.Administrator);

    /// <summary>Angemeldet, ohne Recht auf die Maske.</summary>
    public static DossierCurrentUser WithoutPermissions() => new(DossierSample.Anna);

    /// <summary>Nicht angemeldet.</summary>
    public static DossierCurrentUser Anonymous() => new(null) { IsAuthenticated = false };
}

/// <summary>Uhr mit festem Tag (25.11.2026).</summary>
internal sealed class DossierClock : IDateTimeProvider
{
    public static readonly DateOnly Today = new(2026, 11, 25);

    public static readonly DateTimeOffset Now = new(2026, 11, 25, 9, 30, 0, TimeSpan.Zero);

    public DateTimeOffset UtcNow => Now;

    DateOnly IDateTimeProvider.Today => Today;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => Now;
}

/// <summary>Dossiers im Arbeitsspeicher; die Suche bildet die Filter des Repositorys nach.</summary>
internal sealed class InMemoryDossierRepository : IDossierRepository
{
    private readonly List<Dossier> _items = [];

    public IReadOnlyList<Dossier> All => _items;

    public int Updates { get; private set; }

    /// <summary>Die Kriterien der letzten Suche.</summary>
    public DossierSearchCriteria? LastCriteria { get; private set; }

    public (int Skip, int Take) LastPaging { get; private set; }

    public Task<Dossier?> GetByIdAsync(DossierId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(dossier => dossier.Id == id && !dossier.IsDeleted));

    public Task<bool> ExistsAsync(DossierId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(dossier => dossier.Id == id && !dossier.IsDeleted));

    public Task AddAsync(Dossier entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(Dossier entity) => Updates++;

    public void Remove(Dossier entity) => entity.MarkDeleted(DossierClock.Now, "anna");

    public Task<Dossier?> FindIncludingDeletedAsync(DossierId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(dossier => dossier.Id == id));

    public Task<(IReadOnlyList<Dossier> Items, int TotalCount)> SearchAsync(
        DossierSearchCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        LastCriteria = criteria;
        LastPaging = (skip, take);

        var found = _items.Where(dossier => !dossier.IsDeleted)
            .Where(dossier => criteria.Ids is null || criteria.Ids.Contains(dossier.Id))
            .Where(dossier => criteria.DepartmentId is null || dossier.DepartmentId == criteria.DepartmentId)
            .Where(dossier => criteria.BranchId is null
                || dossier.BranchId == criteria.BranchId
                || (criteria.IncludeWithoutBranch && dossier.BranchId is null))
            .Where(dossier => criteria.NumberFrom is null || dossier.Number >= criteria.NumberFrom)
            .Where(dossier => criteria.NumberTo is null || dossier.Number <= criteria.NumberTo)
            .Where(dossier => string.IsNullOrWhiteSpace(criteria.Name)
                || dossier.Name1.Contains(criteria.Name.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(dossier => criteria.CustomerIds is not { Count: > 0 }
                || (dossier.CustomerId is { } customerId && criteria.CustomerIds.Contains(customerId)))
            .Where(dossier => criteria.ResponsibleUserId is null || dossier.ResponsibleUserId == criteria.ResponsibleUserId)
            .Where(dossier => criteria.ConsultantUserId is null || dossier.ConsultantUserId == criteria.ConsultantUserId)
            .Where(dossier => criteria.IsActive is null || dossier.IsActive == criteria.IsActive)
            .Where(dossier => criteria.OpenOn is null || dossier.IsOpenOn(criteria.OpenOn.Value))
            .Where(dossier => string.IsNullOrWhiteSpace(criteria.Text)
                || criteria.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
                    dossier.Name1.Contains(word, StringComparison.OrdinalIgnoreCase)
                    || dossier.CustomerName.Contains(word, StringComparison.OrdinalIgnoreCase)
                    || (dossier.Number?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty)
                        .StartsWith(word.Replace(".", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal)))
            .OrderByDescending(dossier => dossier.Number.HasValue)
            .ThenByDescending(dossier => dossier.Number)
            .ToList();

        return Task.FromResult<(IReadOnlyList<Dossier>, int)>((found.Skip(skip).Take(take).ToList(), found.Count));
    }

    public Task<IReadOnlyList<Dossier>> ListByIdsAsync(IReadOnlyCollection<DossierId> ids, bool includeDeleted, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Dossier>>(_items.Where(dossier => ids.Contains(dossier.Id) && (includeDeleted || !dossier.IsDeleted)).ToList());

    public Task<IReadOnlyList<Dossier>> ListByQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Dossier>>(_items.Where(dossier => dossier.QuotationId == quotationId && !dossier.IsDeleted).ToList());

    public Task<IReadOnlyList<Dossier>> ListChangedSinceAsync(DateTimeOffset since, int skip, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Dossier>>(_items.Skip(skip).Take(take).ToList());
}

/// <summary>Zähler im Arbeitsspeicher: je Nummernkreis aufsteigend ab 1 oder ab einem vorgegebenen Stand.</summary>
internal sealed class FakeDossierNumberAllocator : IDossierNumberAllocator
{
    private readonly Dictionary<long, int> _last = [];

    public List<long> Requested { get; } = [];

    /// <summary>Setzt den Zähler eines Kreises, als wären schon so viele Nummern vergeben.</summary>
    public void Seed(long prefix, int lastSerial) => _last[prefix] = lastSerial;

    public Task<int> NextSerialAsync(long prefix, CancellationToken cancellationToken = default)
    {
        Requested.Add(prefix);
        var next = (_last.TryGetValue(prefix, out var last) ? last : 0) + 1;
        _last[prefix] = next;
        return Task.FromResult(next);
    }
}

internal sealed class FakeDossierCustomerReader : IDossierCustomerReader
{
    public Dictionary<Guid, DossierCustomerInfo> Customers { get; } = [];

    public bool IsAvailable { get; init; } = true;

    public Task<DossierCustomerInfo?> FindAsync(Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult(Customers.GetValueOrDefault(customerId));

    public Task<IReadOnlyList<DossierCustomerInfo>> FindManyAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DossierCustomerInfo>>(customerIds.Distinct().Where(Customers.ContainsKey).Select(id => Customers[id]).ToList());
}

internal sealed class FakeDossierBranchReader : IDossierBranchReader
{
    public List<DossierBranchInfo> Branches { get; } = [];

    public bool IsAvailable { get; init; } = true;

    public Task<DossierBranchInfo?> FindAsync(Guid departmentId, Guid branchId, CancellationToken cancellationToken) =>
        Task.FromResult(Branches.FirstOrDefault(branch => branch.DepartmentId == departmentId && branch.BranchId == branchId));
}

internal sealed class FakeDossierUserReader : IDossierUserReader
{
    public Dictionary<Guid, DossierUserInfo> Users { get; } = [];

    public bool IsAvailable { get; init; } = true;

    /// <summary>Anzahl der Aufrufe von <see cref="FindManyAsync"/> (gebündelt, K-2).</summary>
    public int ManyCalls { get; private set; }

    public Task<DossierUserInfo?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.GetValueOrDefault(userId));

    public Task<IReadOnlyList<DossierUserInfo>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ManyCalls++;
        return Task.FromResult<IReadOnlyList<DossierUserInfo>>(userIds.Distinct().Where(Users.ContainsKey).Select(id => Users[id]).ToList());
    }
}

internal sealed class FakeDossierQuotationReader : IDossierQuotationReader
{
    public Dictionary<Guid, DossierQuotationInfo> Quotations { get; } = [];

    public bool IsAvailable { get; init; } = true;

    public Task<DossierQuotationInfo?> FindAsync(Guid quotationId, CancellationToken cancellationToken) =>
        Task.FromResult(Quotations.GetValueOrDefault(quotationId));
}

internal sealed class FakeDossierQuotationWriter : IDossierQuotationWriter
{
    public List<(Guid QuotationId, Guid CustomerId)> Assigned { get; } = [];

    public bool IsAvailable { get; init; } = true;

    public bool Fails { get; init; }

    public Task<Result> AssignCustomerAsync(Guid quotationId, Guid customerId, CancellationToken cancellationToken)
    {
        Assigned.Add((quotationId, customerId));
        return Task.FromResult(Fails ? Result.Fail(new ConflictError("Offerte geändert.")) : Result.Ok());
    }
}

internal sealed class FakeDossierRelatedSearch : IDossierRelatedSearch
{
    public List<Guid> Found { get; } = [];

    public bool IsAvailable { get; init; } = true;

    public DossierRelatedCriteria? LastCriteria { get; private set; }

    public Task<IReadOnlyList<Guid>> FindDossierIdsAsync(DossierRelatedCriteria criteria, int limit, CancellationToken cancellationToken)
    {
        LastCriteria = criteria;
        return Task.FromResult<IReadOnlyList<Guid>>(Found.Take(limit + 1).ToList());
    }
}

/// <summary>Testdaten.</summary>
internal static class DossierSample
{
    public static readonly Guid Department = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid OtherDepartment = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public static readonly Guid Branch = Guid.Parse("20000000-0000-0000-0000-000000000004");
    public static readonly Guid OtherBranch = Guid.Parse("20000000-0000-0000-0000-000000000005");
    public static readonly Guid Customer = Guid.Parse("30000000-0000-0000-0000-000000000001");
    public static readonly Guid OtherCustomer = Guid.Parse("30000000-0000-0000-0000-000000000002");
    public static readonly Guid Quotation = Guid.Parse("40000000-0000-0000-0000-000000000001");

    /// <summary>Sachbearbeiterin, Bereich <see cref="Department"/>; weder Aussendienst noch Vermittler.</summary>
    public static readonly Guid Anna = Guid.Parse("50000000-0000-0000-0000-00000000000a");

    /// <summary>Aussendienst: Berater und Verkäufer.</summary>
    public static readonly Guid Beat = Guid.Parse("50000000-0000-0000-0000-00000000000b");

    /// <summary>Vermittler: nur Berater/Vermittler.</summary>
    public static readonly Guid Vera = Guid.Parse("50000000-0000-0000-0000-00000000000c");

    /// <summary>Gesperrter Benutzer mit Aussendienst.</summary>
    public static readonly Guid Locked = Guid.Parse("50000000-0000-0000-0000-00000000000d");

    /// <summary>Administrator, Bereich <see cref="OtherDepartment"/>.</summary>
    public static readonly Guid Admin = Guid.Parse("50000000-0000-0000-0000-00000000000e");

    public static readonly DateOnly OrderDate = new(2026, 11, 14);

    /// <summary>Nummernkreis zu <see cref="OrderDate"/> und Sparte 4.</summary>
    public const long Prefix = 2_261_104;

    public static DossierUserInfo User(Guid id, string name, Guid? department, bool fieldStaff = false, bool middleman = false, bool locked = false) =>
        new(id, name, department, fieldStaff, middleman, CanLockCustomers: false, CanTransferOrders: false, IsLocked: locked);

    public static FakeDossierUserReader Users()
    {
        var reader = new FakeDossierUserReader();
        reader.Users[Anna] = User(Anna, "Anna Muster", Department);
        reader.Users[Beat] = User(Beat, "Beat Beispiel", Department, fieldStaff: true);
        reader.Users[Vera] = User(Vera, "Vera Vermittler", Department, middleman: true);
        reader.Users[Locked] = User(Locked, "Gesperrt", Department, fieldStaff: true, locked: true);
        reader.Users[Admin] = User(Admin, "Adam Admin", OtherDepartment);
        return reader;
    }

    public static FakeDossierBranchReader Branches()
    {
        var reader = new FakeDossierBranchReader();
        reader.Branches.Add(new DossierBranchInfo(Department, Branch, 4, IsDeleted: false));
        reader.Branches.Add(new DossierBranchInfo(OtherDepartment, OtherBranch, 4, IsDeleted: false));
        return reader;
    }

    public static FakeDossierCustomerReader Customers()
    {
        var reader = new FakeDossierCustomerReader();
        reader.Customers[Customer] = new DossierCustomerInfo(Customer, 1042, "Muster AG", IsActive: true, IsBlocked: false, IsDeleted: false);
        reader.Customers[OtherCustomer] = new DossierCustomerInfo(OtherCustomer, 2001, "Beispiel GmbH", IsActive: true, IsBlocked: false, IsDeleted: false);
        return reader;
    }

    public static CreateDossier Command(
        Guid? department = null,
        Guid? branch = null,
        Guid? customer = null,
        string name1 = "Umzug Zürich–Bern",
        Guid? responsible = null,
        Guid? consultant = null,
        Guid? sales = null,
        Guid? quotation = null,
        DateOnly? orderDate = null) =>
        new(
            department ?? Department,
            branch ?? Branch,
            customer ?? Customer,
            name1,
            "Büro",
            null,
            orderDate ?? OrderDate,
            responsible ?? Anna,
            consultant ?? Vera,
            sales ?? Beat,
            quotation);

    public static DossierHeader Header(
        Guid? department = null,
        Guid? customer = null,
        string name1 = "Umzug",
        Guid? quotation = null,
        string? quotationNumber = null) =>
        new(
            department ?? Department,
            Branch,
            customer ?? Customer,
            "Muster AG",
            1042,
            name1,
            null,
            null,
            OrderDate,
            Anna,
            Vera,
            Beat,
            quotation,
            quotationNumber);

    /// <summary>Ein aktiviertes Dossier mit der Laufnummer <paramref name="serial"/>.</summary>
    public static Dossier Open(int serial = 1, Guid? department = null, Guid? customer = null, string name1 = "Umzug") =>
        Dossier.Open(DossierId.New(), DossierNumber.Compose(Prefix, serial), Header(department, customer, name1), DossierClock.Today);
}
