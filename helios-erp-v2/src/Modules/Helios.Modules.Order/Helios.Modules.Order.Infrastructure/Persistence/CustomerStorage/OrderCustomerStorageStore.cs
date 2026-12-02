using Helios.Modules.Order.Application.Integration.CustomerStorage;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.CustomerStorage;

/// <summary>
/// Datenzugriff der Abfragen für das Kundenlager (<see cref="IOrderCustomerStorageStore"/>). Die Suche
/// nutzt die Filter des Modells (Mandant, nicht gelöscht); die Listen nach Ids liefern auch gelöschte Zeilen,
/// umgehen die Filter und schränken den Mandanten selbst ein.
/// </summary>
/// <remarks>
/// Die Suche prüft «hat Lagermiete-Position» mit <c>EXISTS</c> über den Teilindex
/// <c>ix_order_positions_warehouse_rent</c> (<c>order_id</c>, <c>is_warehouse_rent AND NOT is_deleted</c>);
/// das Etappendatum mit <c>EXISTS</c> über den Index (<c>order_id, number</c>) der Etappen. Alle Texte gehen
/// als Parameter an die Datenbank (berichtigt F-KL-19). Die Listen nehmen höchstens 200 Aufträge über den
/// Primärschlüssel bzw. den Index auf <c>order_positions.order_id</c>.
/// </remarks>
internal sealed class OrderCustomerStorageStore(OrderDbContext context) : IOrderCustomerStorageStore
{
    private const string EscapeCharacter = "\\";

    public async Task<PagedResult<StorageRentOrderDto>> SearchOrdersAsync(
        StorageRentOrderCriteria criteria,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (criteria.FindsNothing)
        {
            return PagedResult<StorageRentOrderDto>.Empty(page, pageSize);
        }

        var query = SearchQuery(criteria);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0)
        {
            return PagedResult<StorageRentOrderDto>.Empty(page, pageSize);
        }

        var rows = await Project(query).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        return PagedResult<StorageRentOrderDto>.Create(rows.Select(ToDto).ToList(), page, pageSize, total);
    }

    public async Task<IReadOnlyList<StorageRentOrderDto>> ListOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var rows = await Project(OrdersByIdQuery(orderIds)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<StorageRentPositionDto>> ListPositionsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var rows = await PositionsQuery(orderIds).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row => new StorageRentPositionDto(
                row.PositionId.Value,
                row.OrderId.Value,
                row.TaskId.Value,
                row.TaskNumber,
                row.SchedulingDepartmentId,
                row.ItemId,
                row.ItemNumber,
                row.ItemName,
                row.GroupTypeNumber,
                row.IsWarehouseRent,
                row.Quantity,
                row.IsDeleted))
            .ToList();
    }

    // ---- Abfragen (auch für die Prüfung der erzeugten Anweisung) ---------------------------------

    /// <summary>Kundenlager-Aufträge nach den Einschränkungen, nach Auftragsdatum absteigend und Nummer.</summary>
    internal IQueryable<OrderEntry> SearchQuery(StorageRentOrderCriteria criteria)
    {
        var tenantId = context.CurrentTenantId;
        var rentPositions = context.Set<OrderPosition>().Where(StorageRentPositionRules.IsStorageRentPosition);
        var orders = context.Set<OrderEntry>()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId)
            .Where(order => rentPositions.Any(position => position.OrderId == order.Id));

        if (criteria.DepartmentId is { } departmentId)
        {
            orders = orders.Where(order => order.DepartmentId == departmentId);
        }

        if (criteria.BranchId is { } branchId)
        {
            orders = orders.Where(order => order.BranchId == branchId);
        }

        if (criteria.OrderNumberMin is { } numberMin)
        {
            orders = orders.Where(order => order.Number >= numberMin);
        }

        if (criteria.OrderNumberMax is { } numberMax)
        {
            orders = orders.Where(order => order.Number <= numberMax);
        }

        if (criteria.TaskDateMin is not null || criteria.TaskDateMax is not null)
        {
            var dateMin = criteria.TaskDateMin ?? DateOnly.MinValue;
            var dateMax = criteria.TaskDateMax ?? DateOnly.MaxValue;
            var tasks = context.Set<OrderTask>();
            orders = orders.Where(order => tasks.Any(task => task.OrderId == order.Id && task.DateFrom >= dateMin && task.DateFrom <= dateMax));
        }

        if (criteria.TitleContains is { } title)
        {
            var pattern = "%" + Escape(title) + "%";
            orders = orders.Where(order => EF.Functions.ILike(order.Title, pattern, EscapeCharacter));
        }

        if (criteria.DossierIds is { } dossierIds)
        {
            var wanted = dossierIds.Select(id => (Guid?)id).ToList();
            orders = orders.Where(order => wanted.Contains(order.DossierId));
        }

        if (criteria.CustomerIds is { } customerIds)
        {
            var wanted = customerIds.Select(id => (Guid?)id).ToList();
            orders = orders.Where(order => wanted.Contains(order.CustomerId));
        }

        if (criteria.ResponsibleUserId is { } responsibleUserId)
        {
            orders = orders.Where(order => order.ResponsibleUserId == responsibleUserId);
        }

        if (criteria.ExternalUserId is { } externalUserId)
        {
            orders = orders.Where(order => order.ExternalUserId == externalUserId);
        }

        if (criteria.OrderIds is { } orderIds)
        {
            var wanted = orderIds.Select(OrderEntryId.From).ToList();
            orders = orders.Where(order => wanted.Contains(order.Id));
        }

        return orders
            .OrderByDescending(order => order.OrderDate)
            .ThenBy(order => order.Number)
            .ThenBy(order => order.Id);
    }

    /// <summary>Aufträge über den Primärschlüssel, auch gelöschte.</summary>
    internal IQueryable<OrderEntry> OrdersByIdQuery(IReadOnlyCollection<Guid> orderIds)
    {
        var tenantId = context.CurrentTenantId;
        var wanted = orderIds.Distinct().Select(OrderEntryId.From).ToList();
        return context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId && wanted.Contains(order.Id));
    }

    /// <summary>Lagermiete-Positionen der Aufträge mit ihrer Etappe, auch gelöschte.</summary>
    internal IQueryable<PositionRow> PositionsQuery(IReadOnlyCollection<Guid> orderIds)
    {
        var tenantId = context.CurrentTenantId;
        var wanted = orderIds.Distinct().Select(OrderEntryId.From).ToList();
        var positions = context.Set<OrderPosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId && wanted.Contains(position.OrderId))
            .Where(StorageRentPositionRules.IsStorageRentPosition);
        var tasks = context.Set<OrderTask>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(task => task.TenantId == tenantId);
        return
            from position in positions
            join task in tasks on position.TaskId equals task.Id
            orderby position.OrderId, task.Number, position.Sequence, position.Id
            select new PositionRow
            {
                PositionId = position.Id,
                OrderId = position.OrderId,
                TaskId = task.Id,
                TaskNumber = task.Number,
                SchedulingDepartmentId = task.SchedulingDepartmentId,
                ItemId = position.ItemId,
                ItemNumber = position.ItemNumber,
                ItemName = position.ItemName,
                GroupTypeNumber = position.GroupTypeNumber,
                IsWarehouseRent = position.IsWarehouseRent,
                Quantity = position.Quantity,
                IsDeleted = position.IsDeleted || task.IsDeleted,
            };
    }

    /// <summary>Macht die Platzhalter der Suche in einer Eingabe wörtlich.</summary>
    internal static string Escape(string value) =>
        value
            .Replace(EscapeCharacter, EscapeCharacter + EscapeCharacter, StringComparison.Ordinal)
            .Replace("%", EscapeCharacter + "%", StringComparison.Ordinal)
            .Replace("_", EscapeCharacter + "_", StringComparison.Ordinal);

    private static IQueryable<OrderRow> Project(IQueryable<OrderEntry> orders) =>
        orders.Select(order => new OrderRow
        {
            Id = order.Id,
            Number = order.Number,
            Title = order.Title,
            OrderDate = order.OrderDate,
            DepartmentId = order.DepartmentId,
            BranchId = order.BranchId,
            CustomerId = order.CustomerId,
            CustomerAddressId = order.CustomerAddressId,
            DossierId = order.DossierId,
            CreatedBy = order.CreatedBy,
            CreatedAt = order.CreatedAt,
            ModifiedBy = order.ModifiedBy,
            ModifiedAt = order.ModifiedAt,
            IsDeleted = order.IsDeleted,
        });

    private static StorageRentOrderDto ToDto(OrderRow row) =>
        new(
            row.Id.Value,
            row.Number,
            row.Title,
            row.OrderDate,
            row.DepartmentId,
            row.BranchId,
            row.CustomerId,
            row.CustomerAddressId,
            row.DossierId,
            row.CreatedBy,
            row.CreatedAt,
            row.ModifiedBy,
            row.ModifiedAt,
            row.IsDeleted);

    internal sealed class OrderRow
    {
        public OrderEntryId Id { get; init; }

        public int Number { get; init; }

        public string Title { get; init; } = string.Empty;

        public DateOnly OrderDate { get; init; }

        public Guid DepartmentId { get; init; }

        public Guid? BranchId { get; init; }

        public Guid? CustomerId { get; init; }

        public Guid? CustomerAddressId { get; init; }

        public Guid? DossierId { get; init; }

        public string CreatedBy { get; init; } = string.Empty;

        public DateTimeOffset CreatedAt { get; init; }

        public string? ModifiedBy { get; init; }

        public DateTimeOffset? ModifiedAt { get; init; }

        public bool IsDeleted { get; init; }
    }

    internal sealed class PositionRow
    {
        public OrderPositionId PositionId { get; init; }

        public OrderEntryId OrderId { get; init; }

        public OrderTaskId TaskId { get; init; }

        public int TaskNumber { get; init; }

        public Guid? SchedulingDepartmentId { get; init; }

        public Guid ItemId { get; init; }

        public string ItemNumber { get; init; } = string.Empty;

        public string ItemName { get; init; } = string.Empty;

        public int GroupTypeNumber { get; init; }

        public bool IsWarehouseRent { get; init; }

        public decimal Quantity { get; init; }

        public bool IsDeleted { get; init; }
    }
}
