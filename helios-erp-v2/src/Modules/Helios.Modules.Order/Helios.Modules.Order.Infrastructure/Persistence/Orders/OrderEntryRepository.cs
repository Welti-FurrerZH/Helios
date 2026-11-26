using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>
/// Datenzugriff auf Aufträge. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten für
/// jede Abfrage ausser <see cref="FindIncludingDeletedAsync"/> und <see cref="ListQuotationLinksAsync"/>.
/// </summary>
internal sealed class OrderEntryRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderEntryRepository
{
    /// <summary>Zeichen, das in Suchmustern die Platzhalter «%» und «_» wörtlich macht.</summary>
    private const string EscapeCharacter = "\\";

    private DbSet<OrderEntry> Orders => context.Set<OrderEntry>();

    public Task<OrderEntry?> GetByIdAsync(OrderEntryId id, CancellationToken cancellationToken = default) =>
        Orders.FirstOrDefaultAsync(order => order.Id == id, cancellationToken);

    public async Task AddAsync(OrderEntry entity, CancellationToken cancellationToken = default) =>
        await Orders.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Geladene Aufträge werden von EF Core verfolgt; nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(OrderEntry entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Orders.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(OrderEntry entity) => entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));

    public Task<bool> ExistsAsync(OrderEntryId id, CancellationToken cancellationToken = default) =>
        Orders.AnyAsync(order => order.Id == id, cancellationToken);

    public async Task<OrderSearchResult> SearchAsync(OrderSearch criteria, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfNegative(take);

        var query = Apply(Orders.AsNoTracking(), criteria);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        // Neuste zuerst: Die Liste beginnt bei den Aufträgen, mit denen gearbeitet wird (A-087).
        var items = await query
            .OrderByDescending(order => order.OrderDate)
            .ThenByDescending(order => order.Number)
            .ThenBy(order => order.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new OrderSearchResult(items, total);
    }

    public async Task<IReadOnlyList<OrderEntry>> ListByDossierAsync(Guid dossierId, CancellationToken cancellationToken = default) =>
        await Orders.AsNoTracking()
            .Where(order => order.DossierId == dossierId)
            .OrderBy(order => order.Number)
            .ThenBy(order => order.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OrderEntry>> ListByQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default) =>
        await Orders.AsNoTracking()
            .Where(order => order.QuotationId == quotationId)
            .OrderBy(order => order.Number)
            .ThenBy(order => order.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OrderEntry>> ListByIdsAsync(IReadOnlyCollection<OrderEntryId> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        var wanted = ids.Distinct().ToList();
        return await Orders.AsNoTracking()
            .Where(order => wanted.Contains(order.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<bool> ExistsNumberAsync(int number, CancellationToken cancellationToken = default) =>
        Orders.AnyAsync(order => order.Number == number, cancellationToken);

    public async Task<IReadOnlyList<OrderEntry>> ListSubOrdersAsync(OrderEntryId parentId, CancellationToken cancellationToken = default)
    {
        // Ebene für Ebene; jede Ebene ist eine Abfrage. Ein Kreis in den Verweisen (nur bei
        // fehlerhaften Altdaten denkbar) bricht ab, weil kein Auftrag zweimal aufgenommen wird.
        var found = new List<OrderEntry>();
        var seen = new HashSet<OrderEntryId> { parentId };
        var level = new List<OrderEntryId> { parentId };
        while (level.Count > 0)
        {
            var parents = level.Select(id => (OrderEntryId?)id).ToList();
            var children = await Orders
                .Where(order => parents.Contains(order.ParentOrderId))
                .OrderBy(order => order.Number)
                .ThenBy(order => order.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            level = [];
            foreach (var child in children.Where(child => seen.Add(child.Id)))
            {
                found.Add(child);
                level.Add(child.Id);
            }
        }

        return found;
    }

    public Task<OrderEntry?> FindIncludingDeletedAsync(OrderEntryId id, CancellationToken cancellationToken = default)
    {
        // Ohne die Filter des Modells muss der Mandant ausdrücklich eingeschränkt werden.
        var tenantId = context.CurrentTenantId;
        return Orders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(order => order.TenantId == tenantId && order.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<OrderQuotationLink>> ListQuotationLinksAsync(
        DateTimeOffset deletedSince,
        CancellationToken cancellationToken = default)
    {
        var tenantId = context.CurrentTenantId;
        return await Orders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId
                && order.QuotationId != null
                && (!order.IsDeleted || order.DeletedAt >= deletedSince))
            .OrderBy(order => order.Number)
            .ThenBy(order => order.Id)
            .Select(order => new OrderQuotationLink(order.Id, order.QuotationId!.Value, order.IsDeleted, order.DeletedAt))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> FindDossierIdsAsync(
        OrderDossierSearch criteria,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (limit <= 0)
        {
            return [];
        }

        var orders = Orders.AsNoTracking().Where(order => order.DossierId != null);
        var tasks = context.Set<OrderTask>();
        var addresses = context.Set<OrderTaskAddress>();
        var carriers = context.Set<OrderCarrier>();

        if (criteria.OrderNumberFrom is { } numberFrom)
        {
            orders = orders.Where(order => order.Number >= numberFrom);
        }

        if (criteria.OrderNumberTo is { } numberTo)
        {
            orders = orders.Where(order => order.Number <= numberTo);
        }

        if (Pattern(criteria.OrderTitle) is { } title)
        {
            orders = orders.Where(order => EF.Functions.ILike(order.Title, title, EscapeCharacter));
        }

        if (Pattern(criteria.CustomerReference) is { } reference)
        {
            orders = orders.Where(order => EF.Functions.ILike(order.CustomerReference, reference, EscapeCharacter));
        }

        if (criteria.TaskDateFrom is not null || criteria.TaskDateTo is not null)
        {
            var from = criteria.TaskDateFrom ?? DateOnly.MinValue;
            var to = criteria.TaskDateTo ?? DateOnly.MaxValue;
            orders = orders.Where(order => tasks.Any(task => task.OrderId == order.Id && task.DateFrom >= from && task.DateFrom <= to));
        }

        var carrierCriteria = criteria.VolumeM3 is not null || criteria.CarrierType is not null
            || !string.IsNullOrWhiteSpace(criteria.EtsCity) || !string.IsNullOrWhiteSpace(criteria.EtaCity);
        if (carrierCriteria)
        {
            var matchingCarriers = carriers.AsQueryable();
            if (criteria.VolumeM3 is { } volume)
            {
                matchingCarriers = matchingCarriers.Where(carrier => carrier.VolumeM3 == volume);
            }

            if (criteria.CarrierType is { } carrierType)
            {
                matchingCarriers = matchingCarriers.Where(carrier => carrier.CarrierTypeNumber == carrierType);
            }

            if (Pattern(criteria.EtsCity) is { } etsCity)
            {
                matchingCarriers = matchingCarriers.Where(carrier => EF.Functions.ILike(carrier.EtsCity, etsCity, EscapeCharacter));
            }

            if (Pattern(criteria.EtaCity) is { } etaCity)
            {
                matchingCarriers = matchingCarriers.Where(carrier => EF.Functions.ILike(carrier.EtaCity, etaCity, EscapeCharacter));
            }

            orders = orders.Where(order => matchingCarriers.Any(carrier => carrier.OrderId == order.Id));
        }

        orders = WithAddressCity(orders, tasks, addresses, OrderTaskAddressKinds.Loading, Pattern(criteria.LoadingCity));
        orders = WithAddressCity(orders, tasks, addresses, OrderTaskAddressKinds.Unloading, Pattern(criteria.UnloadingCity));

        return await orders
            .Select(order => order.DossierId!.Value)
            .Distinct()
            .OrderBy(dossierId => dossierId)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<OrderDossierFacts> GetDossierFactsAsync(Guid dossierId, CancellationToken cancellationToken = default)
    {
        var orders = Orders.AsNoTracking().Where(order => order.DossierId == dossierId);
        var count = await orders.CountAsync(cancellationToken).ConfigureAwait(false);
        var latest = await context.Set<OrderTask>()
            .AsNoTracking()
            .Where(task => orders.Any(order => order.Id == task.OrderId))
            .MaxAsync(task => (DateOnly?)task.DateFrom, cancellationToken)
            .ConfigureAwait(false);

        return new OrderDossierFacts(count, latest);
    }

    public Task<bool> IsCurrencyUsedAsync(Guid currencyId, CancellationToken cancellationToken = default) =>
        Orders.AnyAsync(order => order.CurrencyId == currencyId, cancellationToken);

    private static IQueryable<OrderEntry> WithAddressCity(
        IQueryable<OrderEntry> orders,
        IQueryable<OrderTask> tasks,
        IQueryable<OrderTaskAddress> addresses,
        int kind,
        string? cityPattern)
    {
        if (cityPattern is null)
        {
            return orders;
        }

        return orders.Where(order => tasks.Any(task => task.OrderId == order.Id
            && addresses.Any(address => address.TaskId == task.Id
                && address.Kind == kind
                && EF.Functions.ILike(address.City, cityPattern, EscapeCharacter))));
    }

    private IQueryable<OrderEntry> Apply(IQueryable<OrderEntry> query, OrderSearch criteria)
    {
        // Freie Suche: jedes Wort muss im Titel oder in der Referenz vorkommen oder die Auftragsnummer sein,
        // als Zahl («30352648») oder in der Schreibweise der Liste («303-52648», auch «303-123»).
        foreach (var word in OrderRepositorySupport.Words(criteria.Text))
        {
            var pattern = "%" + Escape(word) + "%";
            if (OrderNumbering.TryParse(word, out var number))
            {
                query = query.Where(order =>
                    order.Number == number
                    || EF.Functions.ILike(order.Title, pattern, EscapeCharacter)
                    || EF.Functions.ILike(order.CustomerReference, pattern, EscapeCharacter));
            }
            else
            {
                query = query.Where(order =>
                    EF.Functions.ILike(order.Title, pattern, EscapeCharacter)
                    || EF.Functions.ILike(order.CustomerReference, pattern, EscapeCharacter));
            }
        }

        if (criteria.DepartmentId is { } departmentId)
        {
            query = query.Where(order => order.DepartmentId == departmentId);
        }

        if (criteria.BranchId is { } branchId)
        {
            query = query.Where(order => order.BranchId == branchId);
        }

        if (criteria.StatusNumbers is { Count: > 0 } statuses)
        {
            var wanted = statuses.Distinct().ToList();
            query = query.Where(order => wanted.Contains(order.Status));
        }

        if (criteria.CustomerId is { } customerId)
        {
            query = query.Where(order => order.CustomerId == customerId);
        }

        if (criteria.AddressId is { } addressId)
        {
            query = query.Where(order => order.CustomerAddressId == addressId);
        }

        if (criteria.DossierId is { } dossierId)
        {
            query = query.Where(order => order.DossierId == dossierId);
        }

        if (criteria.QuotationId is { } quotationId)
        {
            query = query.Where(order => order.QuotationId == quotationId);
        }

        if (criteria.ResponsibleUserId is { } responsibleUserId)
        {
            query = query.Where(order => order.ResponsibleUserId == responsibleUserId);
        }

        if (criteria.ExternalUserId is { } externalUserId)
        {
            query = query.Where(order => order.ExternalUserId == externalUserId);
        }

        if (criteria.OrderDateFrom is { } orderDateFrom)
        {
            query = query.Where(order => order.OrderDate >= orderDateFrom);
        }

        if (criteria.OrderDateTo is { } orderDateTo)
        {
            query = query.Where(order => order.OrderDate <= orderDateTo);
        }

        if (criteria.TaskDateFrom is not null || criteria.TaskDateTo is not null)
        {
            var from = criteria.TaskDateFrom ?? DateOnly.MinValue;
            var to = criteria.TaskDateTo ?? DateOnly.MaxValue;
            var tasks = context.Set<OrderTask>();
            query = query.Where(order => tasks.Any(task => task.OrderId == order.Id && task.DateFrom >= from && task.DateFrom <= to));
        }

        return query;
    }

    /// <summary>Suchmuster «enthält» zu einer Eingabe; <c>null</c> ohne Eingabe.</summary>
    private static string? Pattern(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : "%" + Escape(value.Trim()) + "%";

    /// <summary>Macht die Platzhalter der Suche in einer Eingabe wörtlich.</summary>
    private static string Escape(string value) =>
        value
            .Replace(EscapeCharacter, EscapeCharacter + EscapeCharacter, StringComparison.Ordinal)
            .Replace("%", EscapeCharacter + "%", StringComparison.Ordinal)
            .Replace("_", EscapeCharacter + "_", StringComparison.Ordinal);
}

/// <summary>Kleine gemeinsame Hilfen der Repositories des Moduls Auftrag.</summary>
internal static class OrderRepositorySupport
{
    /// <summary>Name in den Prüffeldern: der angemeldete Benutzer, sonst <see cref="AuditingInterceptor.SystemUser"/>.</summary>
    public static string Actor(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;

    /// <summary>Die Wörter der freien Suche; höchstens acht, damit die Abfrage überschaubar bleibt.</summary>
    public static IEnumerable<string> Words(string? text) =>
        (text ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(8);
}
