using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Feedback;

/// <summary>
/// Datenzugriff auf die Rückmeldungen der Etappen. Mandanten- und Löschfilter sowie das Mitladen der
/// (nicht gelöschten) Ist-Zeilen sind im Modell hinterlegt.
/// </summary>
internal sealed class OrderTaskReportRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderTaskReportRepository
{
    private DbSet<OrderTaskReport> Reports => context.Set<OrderTaskReport>();

    public Task<OrderTaskReport?> GetByIdAsync(OrderTaskReportId id, CancellationToken cancellationToken = default) =>
        Reports.FirstOrDefaultAsync(report => report.Id == id, cancellationToken);

    public async Task AddAsync(OrderTaskReport entity, CancellationToken cancellationToken = default) =>
        await Reports.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderTaskReport entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Reports.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete, samt den Ist-Zeilen.</summary>
    public void Remove(OrderTaskReport entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var now = clock.UtcNow;
        var actor = OrderRepositorySupport.Actor(currentUser);
        foreach (var row in entity.Resources)
        {
            if (!row.IsDeleted)
            {
                row.MarkDeleted(now, actor);
            }
        }

        entity.MarkDeleted(now, actor);
    }

    public Task<bool> ExistsAsync(OrderTaskReportId id, CancellationToken cancellationToken = default) =>
        Reports.AnyAsync(report => report.Id == id, cancellationToken);

    public Task<OrderTaskReport?> FindByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default) =>
        Reports.FirstOrDefaultAsync(report => report.TaskId == taskId, cancellationToken);

    public async Task<IReadOnlyList<OrderTaskReport>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default) =>
        await Reports.AsNoTracking()
            .Where(report => report.OrderId == orderId)
            .OrderBy(report => report.DateFrom)
            .ThenBy(report => report.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}

/// <summary>Datenzugriff auf Amortisationszeilen. Mandanten- und Löschfilter sind im Modell hinterlegt.</summary>
internal sealed class OrderPositionReportRepository(
    OrderDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOrderPositionReportRepository
{
    private DbSet<OrderPositionReport> Reports => context.Set<OrderPositionReport>();

    public Task<OrderPositionReport?> GetByIdAsync(OrderPositionReportId id, CancellationToken cancellationToken = default) =>
        Reports.FirstOrDefaultAsync(report => report.Id == id, cancellationToken);

    public async Task AddAsync(OrderPositionReport entity, CancellationToken cancellationToken = default) =>
        await Reports.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OrderPositionReport entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Reports.Update(entity);
        }
    }

    /// <summary>
    /// Löschen ist ein Soft Delete (RF-13; berichtigt F-Rm-13: Im Original ist das Löschen ohne
    /// Wirkung). Die Position erscheint danach wieder als Vorschlag; ihr Status bleibt.
    /// </summary>
    public void Remove(OrderPositionReport entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.MarkDeleted(clock.UtcNow, OrderRepositorySupport.Actor(currentUser));
    }

    public Task<bool> ExistsAsync(OrderPositionReportId id, CancellationToken cancellationToken = default) =>
        Reports.AnyAsync(report => report.Id == id, cancellationToken);

    public Task<OrderPositionReport?> FindByPositionAsync(OrderPositionId positionId, CancellationToken cancellationToken = default) =>
        Reports.FirstOrDefaultAsync(report => report.PositionId == positionId, cancellationToken);

    public async Task<IReadOnlyList<OrderPositionReport>> ListAsync(
        FeedbackPositionCriteria criteria,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (!FeedbackQueries.HasScope(criteria) || take <= 0)
        {
            return [];
        }

        return await ListQuery(criteria).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// RF-05, RF-06: die gespeicherten Zeilen der Auswahl, sortiert. Mandant: Filter des Modells für
    /// alle drei Tabellen (berichtigt F-Rm-11: Das Original liest gespeicherte Zeilen mit der festen
    /// Firma 1).
    /// </summary>
    internal IQueryable<OrderPositionReport> ListQuery(FeedbackPositionCriteria criteria)
    {
        var query =
            from report in Reports
            join task in context.Set<OrderTask>() on report.TaskId equals task.Id
            join order in context.Set<OrderEntry>() on report.OrderId equals order.Id
            select new { report, task, order };

        if (FeedbackQueries.Id(criteria.DossierId) is { } dossierId)
        {
            query = query.Where(row => row.order.DossierId == dossierId);
        }

        if (FeedbackQueries.OrderId(criteria) is { } orderId)
        {
            query = query.Where(row => row.report.OrderId == orderId);
        }

        if (FeedbackQueries.TaskId(criteria) is { } taskId)
        {
            query = query.Where(row => row.report.TaskId == taskId);
        }

        return query
            .OrderBy(row => row.order.Number)
            .ThenBy(row => row.task.Number)
            .ThenBy(row => row.report.ItemName)
            .ThenBy(row => row.report.Id)
            .Select(row => row.report);
    }
}

/// <summary>Gemeinsame Auslegung der Auswahl «Dossier und/oder Auftrag, Etappe nur mit Auftrag» (RF-01).</summary>
internal static class FeedbackQueries
{
    /// <summary>RF-01: Ohne Dossier und ohne Auftrag erscheint nichts.</summary>
    public static bool HasScope(FeedbackPositionCriteria criteria) =>
        Id(criteria.DossierId) is not null || Id(criteria.OrderId) is not null;

    public static OrderEntryId? OrderId(FeedbackPositionCriteria criteria) =>
        Id(criteria.OrderId) is { } id ? new OrderEntryId(id) : null;

    /// <summary>RF-01: Die Etappe wirkt nur zusammen mit dem Auftrag.</summary>
    public static OrderTaskId? TaskId(FeedbackPositionCriteria criteria) =>
        Id(criteria.OrderId) is not null && Id(criteria.TaskId) is { } id ? new OrderTaskId(id) : null;

    public static Guid? Id(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}
