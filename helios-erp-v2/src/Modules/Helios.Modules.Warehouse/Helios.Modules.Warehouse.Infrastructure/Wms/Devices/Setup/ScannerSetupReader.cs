using Helios.Modules.Warehouse.Application.Wms.Devices.Setup;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Devices.Setup;

/// <summary>
/// Leser der Maske «Handscanner» (Paket S5) über <see cref="WarehouseDbContext"/> ohne Verfolgung. Fremde Mandanten und
/// gelöschte Aufträge blendet der Filter des Kontexts aus (Etappen über ihren Auftrag). Gesperrte Etappen über den
/// Teilindex <c>wms_tasks (locked_by_user_id) WHERE locked_by_user_id IS NOT NULL</c>, die Scanliste der Etappe über
/// <c>wms_scan_drafts (tenant_id, task_id, function)</c>; jede Seite ist begrenzt.
/// </summary>
internal sealed class ScannerSetupReader(WarehouseDbContext context) : IScannerSetupReader
{
    /// <inheritdoc />
    public async Task<(IReadOnlyList<LockedScanTaskRow> Items, int Total)> SearchLockedWithoutDraftAsync(int skip, int take, CancellationToken cancellationToken)
    {
        var query = LockedWithoutDraftQuery(context.Set<WmsTask>(), context.Set<WmsOrder>(), context.Set<ScanDraft>());
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            .Skip(Math.Max(0, skip))
            .Take(Math.Clamp(take, 1, ScannerSetupLimits.MaxPageSize))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return (items, total);
    }

    /// <summary>
    /// Etappen mit Sperre, zu deren gesperrter Richtung keine Scanliste besteht (Auslagern = Funktion 6, Einlagern = 7);
    /// älteste Sperre zuerst.
    /// </summary>
    internal static IQueryable<LockedScanTaskRow> LockedWithoutDraftQuery(IQueryable<WmsTask> tasks, IQueryable<WmsOrder> orders, IQueryable<ScanDraft> drafts) =>
        from task in tasks.AsNoTracking()
        join order in orders.AsNoTracking() on task.WmsOrderId equals order.Id
        where task.LockedByUserId != null && task.LockedDirection != null
        where !drafts.Any(draft => draft.TaskId == task.TaskId
            && ((task.LockedDirection == WmsDirection.Issue && draft.Function == ScanFunction.OrderIssue)
                || (task.LockedDirection == WmsDirection.Receipt && draft.Function == ScanFunction.OrderReceipt)))
        orderby task.LockedAt, task.Id
        select new LockedScanTaskRow(task.TaskId, task.LockedDirection!.Value, task.LockedByUserId!.Value, task.LockedAt);
}
