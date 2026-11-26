using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Infrastructure.Persistence.Tablet;

/// <summary>
/// Datenzugriff der Angebote an die Schnittstelle zum Tablet (Entwurf XOR 6.2). Mandanten- und
/// Löschfilter sind im Modell hinterlegt und gelten für Etappe, Auftrag und Zuteilung.
/// </summary>
/// <remarks>
/// Die beiden Auswahlen beginnen beim Teilindex <c>ix_order_tasks_tablet_marked</c> (Mandant,
/// «Datum von») mit der Bedingung <c>transfer_status = 1 AND is_deleted = false</c>: Unter 422'000
/// Etappen sind nur die wenigen markierten darin. Die Zahlen 1, 25 und 99 stehen als feste Werte in
/// der Abfrage, damit der Teilindex nutzbar bleibt; Auftrag und Zuteilung kommen über ihre Indizes
/// (Primärschlüssel, <c>order_task_assignments(task_id)</c>).
/// </remarks>
internal sealed class OrderTabletStore(OrderDbContext context) : IOrderTabletStore
{
    public async Task<IReadOnlyList<Guid>> ListMarkedTaskIdsAsync(int take, CancellationToken cancellationToken = default) =>
        (await MarkedQuery(null, take).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(id => id.Value).ToList();

    public async Task<IReadOnlyList<Guid>> ListAutoCloseTaskIdsAsync(DateOnly upTo, int take, CancellationToken cancellationToken = default) =>
        (await MarkedQuery(upTo, take).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(id => id.Value).ToList();

    public async Task<IReadOnlyList<OrderTask>> LoadTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        if (taskIds.Count == 0)
        {
            return [];
        }

        var wanted = taskIds.Distinct().Select(OrderTaskId.From).ToList();
        return await context.Set<OrderTask>()
            .Where(task => wanted.Contains(task.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// XR-01 ohne Dossier (und mit <paramref name="upTo"/> XR-14): markiert, «In Disposition anzeigen»,
    /// Status 25 bis 99, Auftrag nicht gelöscht, mindestens eine nicht gelöschte Zuteilung; nach
    /// «Datum von» und Id, höchstens <paramref name="take"/>.
    /// </summary>
    internal IQueryable<OrderTaskId> MarkedQuery(DateOnly? upTo, int take)
    {
        var orders = context.Set<OrderEntry>();
        var assignments = context.Set<OrderTaskAssignment>();
        var query = context.Set<OrderTask>().AsNoTracking()
            .Where(task => task.TransferStatus == OrderTask.TransferStatusScheduled
                && task.ShowInScheduling
                && task.Status >= OrderStatusRules.Dispatched
                && task.Status <= OrderStatusRules.MarkedInvoiced
                && orders.Any(order => order.Id == task.OrderId)
                && assignments.Any(assignment => assignment.TaskId == task.Id));
        if (upTo is { } lastDay)
        {
            query = query.Where(task => task.DateFrom <= lastDay);
        }

        return query
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.Id)
            .Take(Math.Max(take, 0))
            .Select(task => task.Id);
    }
}
