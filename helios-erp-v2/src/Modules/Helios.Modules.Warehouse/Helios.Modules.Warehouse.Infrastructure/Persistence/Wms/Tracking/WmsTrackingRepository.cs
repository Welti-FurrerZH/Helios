using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;

/// <summary>
/// Datenzugriff auf die Einträge des Trackings (Entwurf «WMS-Tracking» 8.2): nur anhängen; geändert wird nur das
/// Zurücknehmen (verfolgte Entität). Die Listen nehmen neue, noch nicht gespeicherte Einträge derselben Anfrage dazu.
/// </summary>
internal sealed class WmsTrackingRepository(WarehouseDbContext context) : IWmsTrackingRepository
{
    private DbSet<WmsTrackingEntry> Entries => context.Set<WmsTrackingEntry>();

    public async Task<IReadOnlyList<WmsTrackingEntry>> ListByTaskAsync(Guid taskId, bool includeCancelled, CancellationToken cancellationToken)
    {
        var loaded = await ByTask(Entries, taskId, includeCancelled).ToListAsync(cancellationToken).ConfigureAwait(false);
        return Merge(loaded, Entries.Local.Where(entry => entry.TaskId == taskId), includeCancelled);
    }

    public async Task<IReadOnlyList<WmsTrackingEntry>> ListByOperationAsync(Guid operationId, CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty)
        {
            return [];
        }

        var loaded = await ByOperation(Entries, operationId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return Merge(loaded, Entries.Local.Where(entry => entry.OperationId == operationId), includeCancelled: true);
    }

    public async Task<WmsTrackingEntry?> GetAsync(WmsTrackingEntryId id, CancellationToken cancellationToken) =>
        Entries.Local.FirstOrDefault(entry => entry.Id == id)
        ?? await Entries.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken).ConfigureAwait(false);

    public void Add(WmsTrackingEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Entries.Add(entry);
    }

    /// <summary>Einträge einer Etappe nach Zeitpunkt, begrenzt (Index <c>task_direction_stage</c>).</summary>
    internal static IQueryable<WmsTrackingEntry> ByTask(IQueryable<WmsTrackingEntry> entries, Guid taskId, bool includeCancelled)
    {
        var query = entries.Where(entry => entry.TaskId == taskId);
        if (!includeCancelled)
        {
            query = query.Where(entry => !entry.IsCancelled);
        }

        return query
            .OrderBy(entry => entry.RecordedAt)
            .ThenBy(entry => entry.Id)
            .Take(WmsTrackingLimits.MaxEntriesPerQuery);
    }

    /// <summary>Einträge einer Erfassung, begrenzt (Index <c>operation</c>).</summary>
    internal static IQueryable<WmsTrackingEntry> ByOperation(IQueryable<WmsTrackingEntry> entries, Guid operationId) =>
        entries
            .Where(entry => entry.OperationId == operationId)
            .OrderBy(entry => entry.RecordedAt)
            .ThenBy(entry => entry.Id)
            .Take(WmsTrackingLimits.MaxEntriesPerQuery);

    /// <summary>
    /// Geladene und verfolgte Einträge zusammen, je Id einmal; massgebend ist der Zustand im Speicher (ein in dieser
    /// Anfrage zurückgenommener Eintrag gilt als zurückgenommen).
    /// </summary>
    internal static IReadOnlyList<WmsTrackingEntry> Merge(
        IEnumerable<WmsTrackingEntry> loaded,
        IEnumerable<WmsTrackingEntry> local,
        bool includeCancelled)
    {
        var result = new Dictionary<WmsTrackingEntryId, WmsTrackingEntry>();
        foreach (var entry in loaded.Concat(local))
        {
            result.TryAdd(entry.Id, entry);
        }

        return result.Values
            .Where(entry => includeCancelled || !entry.IsCancelled)
            .OrderBy(entry => entry.RecordedAt)
            .ThenBy(entry => entry.Id.Value)
            .Take(WmsTrackingLimits.MaxEntriesPerQuery)
            .ToList();
    }
}
