using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>Datenzugriff auf Etappen. Mandanten- und Löschfilter sind im Modell hinterlegt.</summary>
internal sealed class OrderTaskRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderTaskRepository
{
    private DbSet<OrderTask> Tasks => context.Set<OrderTask>();

    public Task<OrderTask?> GetByIdAsync(OrderTaskId id, CancellationToken cancellationToken = default) =>
        Tasks.FirstOrDefaultAsync(task => task.Id == id, cancellationToken);

    public async Task AddAsync(OrderTask entity, CancellationToken cancellationToken = default) =>
        await Tasks.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderTask entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Tasks.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(OrderTask entity) => entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));

    public Task<bool> ExistsAsync(OrderTaskId id, CancellationToken cancellationToken = default) =>
        Tasks.AnyAsync(task => task.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrderTask>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        await Tasks
            .Where(task => task.OrderId == orderId)
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.Number)
            .ThenBy(task => task.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OrderTask>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var wanted = orderIds.Distinct().ToList();
        return await Tasks.AsNoTracking()
            .Where(task => wanted.Contains(task.OrderId))
            .OrderBy(task => task.OrderId)
            .ThenBy(task => task.DateFrom)
            .ThenBy(task => task.Number)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> NextNumberAsync(OrderEntryId orderId, CancellationToken cancellationToken = default)
    {
        var highest = await Tasks
            .Where(task => task.OrderId == orderId)
            .MaxAsync(task => (int?)task.Number, cancellationToken)
            .ConfigureAwait(false);

        return checked((highest ?? 0) + 1);
    }

    public async Task<IReadOnlyList<OrderTask>> ListByDateAsync(
        DateOnly from,
        DateOnly to,
        Guid? schedulingDepartmentId,
        CancellationToken cancellationToken = default)
    {
        var query = Tasks.AsNoTracking()
            .Where(task => task.DateFrom <= to && (task.DateTo ?? task.DateFrom) >= from);
        if (schedulingDepartmentId is { } departmentId)
        {
            query = query.Where(task => task.SchedulingDepartmentId == departmentId);
        }

        return await query
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.OrderId)
            .ThenBy(task => task.Number)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<OrderEntryId, int>> CountByOrdersAsync(
        IReadOnlyCollection<OrderEntryId> orderIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        if (orderIds.Count == 0)
        {
            return new Dictionary<OrderEntryId, int>();
        }

        var wanted = orderIds.Distinct().ToList();
        var counts = await Tasks.AsNoTracking()
            .Where(task => wanted.Contains(task.OrderId))
            .GroupBy(task => task.OrderId)
            .Select(group => new { OrderId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return counts.ToDictionary(entry => entry.OrderId, entry => entry.Count);
    }

    // ---- Tafel der Disposition (Entwurf Disposition 6.2) --------------------------------------

    public async Task<IReadOnlyList<OrderTask>> ListByIdsAsync(IReadOnlyCollection<OrderTaskId> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        var wanted = ids.Distinct().ToList();
        return await Tasks.AsNoTracking()
            .Where(task => wanted.Contains(task.Id))
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.OrderId)
            .ThenBy(task => task.Number)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OrderTask>> ListUntimedAsync(
        DateOnly upTo,
        Guid? schedulingDepartmentId,
        int take,
        CancellationToken cancellationToken = default) =>
        await UntimedQuery(upTo, schedulingDepartmentId, take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    /// Die Abfrage von <see cref="ListUntimedAsync"/>. Alle Bedingungen stehen in der Datenbank, die
    /// Statusgrenze als feste Zahl (ein Teilindex mit derselben Bedingung bleibt so nutzbar); sortiert
    /// wie der Index (Dispositionsbereich, «Datum von»), damit die Suche nach <paramref name="take"/>
    /// Treffern endet.
    /// </summary>
    internal IQueryable<OrderTask> UntimedQuery(DateOnly upTo, Guid? schedulingDepartmentId, int take)
    {
        var query = Tasks.AsNoTracking()
            .Where(task => task.ShowInScheduling
                && task.DateFrom <= upTo
                && task.Status < OrderStatusRules.Dispatched
                && task.DepotTimeFrom == null
                && task.CustomerTimeFrom == null);
        if (schedulingDepartmentId is { } departmentId)
        {
            query = query.Where(task => task.SchedulingDepartmentId == departmentId);
        }

        return query
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.OrderId)
            .ThenBy(task => task.Number)
            .Take(Math.Max(take, 0));
    }

    public void Touch(OrderTask entity)
    {
        var entry = context.Entry(entity);
        if (entry.State == EntityState.Detached)
        {
            Tasks.Update(entity);
        }
        else if (entry.State == EntityState.Unchanged)
        {
            // Die Zeile wird mit unveränderten Werten geschrieben: xmin (die Versionsmarke) wechselt,
            // und die Prüfung der Marke gilt auch für diesen Schreibvorgang.
            entry.State = EntityState.Modified;
        }
    }
}

/// <summary>Datenzugriff auf Positionen. Mandanten- und Löschfilter sind im Modell hinterlegt (ausser bei <see cref="NextSequenceAsync"/>).</summary>
internal sealed class OrderPositionRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderPositionRepository
{
    private DbSet<OrderPosition> Positions => context.Set<OrderPosition>();

    public Task<OrderPosition?> GetByIdAsync(OrderPositionId id, CancellationToken cancellationToken = default) =>
        Positions.FirstOrDefaultAsync(position => position.Id == id, cancellationToken);

    public async Task AddAsync(OrderPosition entity, CancellationToken cancellationToken = default) =>
        await Positions.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderPosition entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Positions.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(OrderPosition entity) => entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));

    public Task<bool> ExistsAsync(OrderPositionId id, CancellationToken cancellationToken = default) =>
        Positions.AnyAsync(position => position.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrderPosition>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        await Positions
            .Where(position => position.OrderId == orderId)
            .OrderBy(position => position.TaskId)
            .ThenBy(position => position.Sequence)
            .ThenBy(position => position.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OrderPosition>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        await Positions
            .Where(position => position.TaskId == taskId)
            .OrderBy(position => position.Sequence)
            .ThenBy(position => position.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OrderPosition>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default) =>
        await Positions
            .Where(position => position.InvoiceId == invoiceId)
            .OrderBy(position => position.OrderId)
            .ThenBy(position => position.TaskId)
            .ThenBy(position => position.Sequence)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<int> NextSequenceAsync(OrderTaskId taskId, CancellationToken cancellationToken = default)
    {
        // Auch gelöschte Positionen zählen, damit die Reihenfolge der Erfassung eindeutig bleibt.
        var tenantId = context.CurrentTenantId;
        var highest = await Positions
            .IgnoreQueryFilters()
            .Where(position => position.TenantId == tenantId && position.TaskId == taskId)
            .MaxAsync(position => (int?)position.Sequence, cancellationToken)
            .ConfigureAwait(false);

        return checked((highest ?? 0) + 1);
    }

    public async Task<IReadOnlyList<OrderPosition>> ListByTasksAsync(
        IReadOnlyCollection<OrderTaskId> taskIds,
        int groupTypeNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var wanted = taskIds.Distinct().ToList();
        return await Positions.AsNoTracking()
            .Where(position => wanted.Contains(position.TaskId) && position.GroupTypeNumber == groupTypeNumber)
            .OrderBy(position => position.TaskId)
            .ThenBy(position => position.Sequence)
            .ThenBy(position => position.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Datenzugriff auf Adressen der Etappen. Mandanten- und Löschfilter sind im Modell hinterlegt.</summary>
internal sealed class OrderTaskAddressRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderTaskAddressRepository
{
    private DbSet<OrderTaskAddress> Addresses => context.Set<OrderTaskAddress>();

    public Task<OrderTaskAddress?> GetByIdAsync(OrderTaskAddressId id, CancellationToken cancellationToken = default) =>
        Addresses.FirstOrDefaultAsync(address => address.Id == id, cancellationToken);

    public async Task AddAsync(OrderTaskAddress entity, CancellationToken cancellationToken = default) =>
        await Addresses.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderTaskAddress entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Addresses.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(OrderTaskAddress entity) => entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));

    public Task<bool> ExistsAsync(OrderTaskAddressId id, CancellationToken cancellationToken = default) =>
        Addresses.AnyAsync(address => address.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrderTaskAddress>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        await Addresses
            .Where(address => address.TaskId == taskId)
            .OrderBy(address => address.SortOrder)
            .ThenBy(address => address.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OrderTaskAddress>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var wanted = taskIds.Distinct().ToList();
        return await Addresses.AsNoTracking()
            .Where(address => wanted.Contains(address.TaskId))
            .OrderBy(address => address.TaskId)
            .ThenBy(address => address.SortOrder)
            .ThenBy(address => address.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> NextSortOrderAsync(OrderTaskId taskId, CancellationToken cancellationToken = default)
    {
        var highest = await Addresses
            .Where(address => address.TaskId == taskId)
            .MaxAsync(address => (int?)address.SortOrder, cancellationToken)
            .ConfigureAwait(false);

        return checked((highest ?? 0) + 1);
    }
}

/// <summary>Datenzugriff auf den Bedarf der Etappen. Mandanten- und Löschfilter sind im Modell hinterlegt.</summary>
internal sealed class OrderTaskRequirementRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderTaskRequirementRepository
{
    private DbSet<OrderTaskRequirement> Requirements => context.Set<OrderTaskRequirement>();

    public Task<OrderTaskRequirement?> GetByIdAsync(OrderTaskRequirementId id, CancellationToken cancellationToken = default) =>
        Requirements.FirstOrDefaultAsync(requirement => requirement.Id == id, cancellationToken);

    public async Task AddAsync(OrderTaskRequirement entity, CancellationToken cancellationToken = default) =>
        await Requirements.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderTaskRequirement entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Requirements.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(OrderTaskRequirement entity) => entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));

    public Task<bool> ExistsAsync(OrderTaskRequirementId id, CancellationToken cancellationToken = default) =>
        Requirements.AnyAsync(requirement => requirement.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrderTaskRequirement>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        await Requirements
            .Where(requirement => requirement.TaskId == taskId)
            .OrderBy(requirement => requirement.LegacyId ?? int.MaxValue)
            .ThenBy(requirement => requirement.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OrderTaskRequirement>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var wanted = taskIds.Distinct().ToList();
        return await Requirements.AsNoTracking()
            .Where(requirement => wanted.Contains(requirement.TaskId))
            .OrderBy(requirement => requirement.TaskId)
            .ThenBy(requirement => requirement.LegacyId ?? int.MaxValue)
            .ThenBy(requirement => requirement.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<int> CountByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Requirements.CountAsync(requirement => requirement.TaskId == taskId, cancellationToken);
}

/// <summary>Datenzugriff auf Zuteilungen. Mandanten- und Löschfilter sind im Modell hinterlegt.</summary>
internal sealed class OrderTaskAssignmentRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderTaskAssignmentRepository
{
    private DbSet<OrderTaskAssignment> Assignments => context.Set<OrderTaskAssignment>();

    public Task<OrderTaskAssignment?> GetByIdAsync(OrderTaskAssignmentId id, CancellationToken cancellationToken = default) =>
        Assignments.FirstOrDefaultAsync(assignment => assignment.Id == id, cancellationToken);

    public async Task AddAsync(OrderTaskAssignment entity, CancellationToken cancellationToken = default) =>
        await Assignments.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderTaskAssignment entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Assignments.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(OrderTaskAssignment entity) => entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));

    public Task<bool> ExistsAsync(OrderTaskAssignmentId id, CancellationToken cancellationToken = default) =>
        Assignments.AnyAsync(assignment => assignment.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrderTaskAssignment>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        await Assignments
            .Where(assignment => assignment.TaskId == taskId)
            .OrderBy(assignment => assignment.LegacyId ?? int.MaxValue)
            .ThenBy(assignment => assignment.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OrderTaskAssignment>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var wanted = taskIds.Distinct().ToList();
        return await Assignments.AsNoTracking()
            .Where(assignment => wanted.Contains(assignment.TaskId))
            .OrderBy(assignment => assignment.TaskId)
            .ThenBy(assignment => assignment.LegacyId ?? int.MaxValue)
            .ThenBy(assignment => assignment.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OrderTaskAssignment>> ListBusyAsync(
        DateOnly from,
        DateOnly to,
        int? resourceKind,
        CancellationToken cancellationToken = default)
    {
        var query = Assignments.AsNoTracking()
            .Where(assignment => assignment.DateFrom <= to && assignment.DateTo >= from);
        if (resourceKind is { } kind)
        {
            query = query.Where(assignment => assignment.ResourceKind == kind);
        }

        return await query
            .OrderBy(assignment => assignment.ResourceKind)
            .ThenBy(assignment => assignment.ResourceId)
            .ThenBy(assignment => assignment.DateFrom)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
