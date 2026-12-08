using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.PaperLists;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.PaperLists;

/// <summary>
/// Lesesicht der Masken rund um den Materialschein (Entwurf Materialschein 4.3, 8.3). Liest ohne
/// Verfolgung und ändert nichts; Mandanten- und Löschfilter sind im Modell hinterlegt und gelten für
/// jede der verbundenen Tabellen (nicht gelöschte Positionen und Zuteilungen nicht gelöschter Etappen
/// nicht gelöschter Aufträge). Die Abfragen selbst stehen in <see cref="OrderPaperListQueries"/>.
/// </summary>
internal sealed class OrderPaperListReader(OrderDbContext context) : IOrderPaperListReader
{
    private IQueryable<OrderEntry> Orders => context.Set<OrderEntry>().AsNoTracking();

    private IQueryable<OrderTask> Tasks => context.Set<OrderTask>().AsNoTracking();

    private IQueryable<OrderPosition> Positions => context.Set<OrderPosition>().AsNoTracking();

    private IQueryable<OrderTaskAssignment> Assignments => context.Set<OrderTaskAssignment>().AsNoTracking();

    public async Task<PaperTaskPage> ListMaterialSlipTasksAsync(
        MaterialSlipTaskCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (!OrderPaperListQueries.HasScope(criteria))
        {
            return new PaperTaskPage([], 0);
        }

        var matches = MaterialSlipMatches(criteria);
        var total = await matches.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0 || take <= 0)
        {
            return new PaperTaskPage([], total);
        }

        var rows = await OrderPaperListQueries
            .MaterialSlipPage(matches, Math.Max(skip, 0), take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PaperTaskPage(OrderPaperListQueries.ToRecords(rows), total);
    }

    public async Task<IReadOnlyList<PaperTaskRecord>> ListDeliveryNoteTasksAsync(
        DeliveryNoteTaskCriteria criteria,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (take <= 0)
        {
            return [];
        }

        var rows = await DeliveryNoteRows(criteria, take).ToListAsync(cancellationToken).ConfigureAwait(false);
        return OrderPaperListQueries.ToRecords(rows);
    }

    public async Task<IReadOnlyList<PaperTaskRecord>> ListOrderSlipTasksAsync(
        OrderSlipTaskCriteria criteria,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (take <= 0 || criteria.StatusTo < criteria.StatusFrom)
        {
            return [];
        }

        var rows = await OrderSlipRows(criteria, take).ToListAsync(cancellationToken).ConfigureAwait(false);
        return OrderPaperListQueries.ToRecords(rows);
    }

    /// <summary>L-02, L-03: die Treffer der Maske «Materialschein bearbeiten» (für die Prüfung der Anweisung in den Tests).</summary>
    internal IQueryable<OrderPaperListQueries.Match> MaterialSlipMatches(MaterialSlipTaskCriteria criteria) =>
        OrderPaperListQueries.MaterialSlipMatches(Tasks, Orders, Positions, criteria);

    /// <summary>L-07, L-08: die Zeilen der Maske «Materialschein drucken».</summary>
    internal IQueryable<OrderPaperListQueries.Row> DeliveryNoteRows(DeliveryNoteTaskCriteria criteria, int take) =>
        OrderPaperListQueries.DeliveryNoteRows(Tasks, Orders, Positions, criteria, take);

    /// <summary>L-09, L-10: die Zeilen der Maske «Auftragsscheine drucken».</summary>
    internal IQueryable<OrderPaperListQueries.Row> OrderSlipRows(OrderSlipTaskCriteria criteria, int take) =>
        OrderPaperListQueries.OrderSlipRows(Tasks, Orders, Assignments, criteria, take);
}

/// <summary>
/// Sammelzugriff auf Etappen zum Ändern (<see cref="IOrderPaperTaskStore"/>): eine Abfrage über den
/// Primärschlüssel, verfolgt, mit den Filtern des Modells (Mandant, nicht gelöscht).
/// </summary>
internal sealed class OrderPaperTaskStore(OrderDbContext context) : IOrderPaperTaskStore
{
    public async Task<IReadOnlyList<OrderTask>> ListForUpdateAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var wanted = taskIds.Distinct().ToList();
        return await ForUpdate(wanted).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Die Abfrage (für die Prüfung der Anweisung in den Tests).</summary>
    internal IQueryable<OrderTask> ForUpdate(List<OrderTaskId> wanted) =>
        context.Set<OrderTask>().Where(task => wanted.Contains(task.Id));
}
