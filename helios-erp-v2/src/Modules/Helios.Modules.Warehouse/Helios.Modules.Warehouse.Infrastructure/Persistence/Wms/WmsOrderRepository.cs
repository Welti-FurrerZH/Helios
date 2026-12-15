using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// WMS-Teil der Aufträge (Entwurf «WMS-Kern» 3.9). GetByTask lädt alle Etappen, aber nur die Zeilen der Etappe.
internal sealed class WmsOrderRepository(WarehouseDbContext context) : IWmsOrderRepository
{
    /// <summary>Höchstens so viele Etappen je Liste.</summary>
    public const int MaxTasks = 1_000;

    public Task<WmsOrder?> GetAsync(WmsOrderId id, CancellationToken cancellationToken) =>
        context.Set<WmsOrder>()
            .Include(order => order.Tasks)
            .Include(order => order.Lines)
            .AsSplitQuery()
            .FirstOrDefaultAsync(order => order.Id == id, cancellationToken);

    public Task<WmsOrder?> GetByOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        context.Set<WmsOrder>()
            .Include(order => order.Tasks)
            .Include(order => order.Lines)
            .AsSplitQuery()
            .FirstOrDefaultAsync(order => order.OrderId == orderId, cancellationToken);

    public async Task<WmsOrder?> GetByTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        // Index (tenant_id, task_id) der Etappen, dann die Wurzel mit den Zeilen dieser Etappe (Index task_id, sequence).
        var orderId = await context.Set<WmsTask>()
            .Where(task => task.TaskId == taskId)
            .Select(task => (WmsOrderId?)task.WmsOrderId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (orderId is not { } id)
        {
            return null;
        }

        return await context.Set<WmsOrder>()
            .Include(order => order.Tasks)
            .Include(order => order.Lines.Where(line => line.TaskId == taskId))
            .AsSplitQuery()
            .FirstOrDefaultAsync(order => order.Id == id, cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<WmsOrder?> FindByRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        Guid? request = requestId;
        return context.Set<WmsOrder>()
            .Include(order => order.Tasks)
            .FirstOrDefaultAsync(order => order.RequestId == request, cancellationToken);
    }

    public async Task<IReadOnlyList<WmsTask>> ListLockedByAsync(Guid userId, CancellationToken cancellationToken)
    {
        Guid? user = userId;
        return await context.Set<WmsTask>()
            .AsNoTracking()
            .Where(task => task.LockedByUserId == user)
            .OrderBy(task => task.LockedAt)
            .Take(MaxTasks)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WmsTask>> ListPendingStatusSyncAsync(int take, CancellationToken cancellationToken) =>
        await context.Set<WmsTask>()
            .AsNoTracking()
            .Where(task => task.TaskStatusSync == SyncState.Pending)
            .OrderBy(task => task.ModifiedAt ?? task.CreatedAt)
            .Take(Math.Clamp(take, 1, MaxTasks))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(WmsOrder order) => context.Set<WmsOrder>().Add(order);

    public void Update(WmsOrder order) => WmsModelBuilding.EnsureTracked(context, order);

    public void Remove(WmsOrder order) => context.Set<WmsOrder>().Remove(order);

    public async Task<IReadOnlyList<WmsLineType>> ListLineTypesAsync(CancellationToken cancellationToken) =>
        await context.Set<WmsLineType>()
            .AsNoTracking()
            .OrderBy(type => type.Number)
            .Take(WmsModelBuilding.MaxTake)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<WmsLineType?> GetLineTypeAsync(int number, CancellationToken cancellationToken) =>
        context.Set<WmsLineType>().FirstOrDefaultAsync(type => type.Number == number, cancellationToken);

    public void AddLineType(WmsLineType lineType) => context.Set<WmsLineType>().Add(lineType);

    public Task<WmsTaskDocument?> GetDocumentAsync(Guid id, CancellationToken cancellationToken) =>
        context.Set<WmsTaskDocument>().FirstOrDefaultAsync(document => document.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WmsTaskDocument>> ListDocumentsAsync(Guid orderId, CancellationToken cancellationToken) =>
        await context.Set<WmsTaskDocument>()
            .AsNoTracking()
            .Where(document => document.OrderId == orderId)
            .OrderByDescending(document => document.CreatedAt)
            .Take(WmsModelBuilding.MaxTake)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void AddDocument(WmsTaskDocument document) => context.Set<WmsTaskDocument>().Add(document);
}
