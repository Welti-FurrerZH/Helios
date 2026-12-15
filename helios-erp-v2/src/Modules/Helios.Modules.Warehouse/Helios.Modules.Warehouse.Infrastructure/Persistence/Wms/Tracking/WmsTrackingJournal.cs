using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;

/// <summary>
/// Umsetzung von <see cref="IWmsTrackingJournal"/> (Entwurf «WMS-Tracking» 6.3, WR-T68): ändert verfolgte Entitäten,
/// speichert nicht. Die Prüfung auf vorhandene Stücke liest je Etappe und Stufe nur die Seriennummern bzw. Artikel der
/// Eingaben (Abschnitte zu 500 Ids, eindeutige Indizes <c>task_stage_serial</c>, <c>task_stage_item</c>) und nimmt die
/// neuen und die in dieser Anfrage zurückgenommenen Einträge aus dem Speicher dazu.
/// </summary>
internal sealed class WmsTrackingJournal(
    WarehouseDbContext context,
    IDateTimeProvider clock,
    ILogger<WmsTrackingJournal> logger) : IWmsTrackingJournal
{
    private DbSet<WmsTrackingEntry> Entries => context.Set<WmsTrackingEntry>();

    public async Task<int> RecordBaseStagesAsync(IReadOnlyList<WmsBaseStageInput> inputs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Count == 0)
        {
            return 0;
        }

        var complete = inputs.Where(WmsBaseStagePlan.IsComplete).ToList();
        var existing = await ExistingKeysAsync(complete, cancellationToken).ConfigureAwait(false);
        var plan = WmsBaseStagePlan.Plan(inputs, existing);
        if (plan.Incomplete.Count > 0)
        {
            logger.LogWarning(
                "Tracking: {Count} Grundstufen ohne Auftrag, Etappe, Lagerkunde, Artikel oder Richtung übergangen.",
                plan.Incomplete.Count);
        }

        var added = 0;
        foreach (var data in plan.Entries)
        {
            var entry = WmsTrackingEntry.RecordBaseStage(data);
            if (entry.IsFailed)
            {
                logger.LogWarning(
                    "Tracking: Grundstufe der Etappe {TaskId} für Artikel {ItemId} übergangen: {Rule}.",
                    data.TaskId,
                    data.ItemId,
                    entry.Rule);
                continue;
            }

            Entries.Add(entry.Value);
            added++;
        }

        return added;
    }

    public async Task<int> CancelBaseStagesAsync(
        Guid taskId,
        TrackingDirection direction,
        IReadOnlyCollection<Guid> itemIds,
        IReadOnlyCollection<Guid> serialNumberIds,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        ArgumentNullException.ThrowIfNull(serialNumberIds);
        if (taskId == Guid.Empty || !Enum.IsDefined(direction))
        {
            return 0;
        }

        var stage = WmsTrackingKeys.BaseStage(direction);
        var serials = serialNumberIds.Where(id => id != Guid.Empty).ToHashSet();
        var items = itemIds.Where(id => id != Guid.Empty).ToHashSet();
        var found = new Dictionary<WmsTrackingEntryId, WmsTrackingEntry>();
        foreach (var chunk in StockModelBuilding.InChunks(serials))
        {
            var loaded = await BookedSerials(Entries, taskId, stage, chunk).ToListAsync(cancellationToken).ConfigureAwait(false);
            loaded.ForEach(entry => found.TryAdd(entry.Id, entry));
        }

        foreach (var chunk in StockModelBuilding.InChunks(items))
        {
            var loaded = await BookedQuantities(Entries, taskId, stage, chunk).ToListAsync(cancellationToken).ConfigureAwait(false);
            loaded.ForEach(entry => found.TryAdd(entry.Id, entry));
        }

        foreach (var entry in Entries.Local.Where(entry => entry.TaskId == taskId && entry.Stage == stage && entry.Source == TrackingSource.Booking))
        {
            if (entry.SerialNumberId is { } serial ? serials.Contains(serial) : items.Contains(entry.ItemId))
            {
                found.TryAdd(entry.Id, entry);
            }
        }

        var now = clock.UtcNow;
        var cancelled = 0;
        foreach (var entry in found.Values)
        {
            if (entry.WithdrawBaseStage(userId, now))
            {
                cancelled++;
            }
        }

        return cancelled;
    }

    /// <summary>Vorhandene Grundstufen von Seriennummern einer Etappe (nur lesend, Schlüssel und Id).</summary>
    internal static IQueryable<WmsStageRow> ExistingSerials(IQueryable<WmsTrackingEntry> entries, Guid taskId, int stage, Guid[] serialNumberIds) =>
        entries
            .AsNoTracking()
            .Where(entry => entry.TaskId == taskId
                && entry.Stage == stage
                && !entry.IsCancelled
                && entry.SerialNumberId != null
                && serialNumberIds.Contains(entry.SerialNumberId.Value))
            .Select(entry => new WmsStageRow(entry.Id, entry.TaskId, entry.Stage, entry.ItemId, entry.SerialNumberId))
            .Take(WmsTrackingLimits.MaxEntriesPerQuery);

    /// <summary>Vorhandene Grundstufen von Mengenartikeln einer Etappe (nur lesend, Schlüssel und Id).</summary>
    internal static IQueryable<WmsStageRow> ExistingQuantities(IQueryable<WmsTrackingEntry> entries, Guid taskId, int stage, Guid[] itemIds) =>
        entries
            .AsNoTracking()
            .Where(entry => entry.TaskId == taskId
                && entry.Stage == stage
                && !entry.IsCancelled
                && entry.SerialNumberId == null
                && itemIds.Contains(entry.ItemId))
            .Select(entry => new WmsStageRow(entry.Id, entry.TaskId, entry.Stage, entry.ItemId, entry.SerialNumberId))
            .Take(WmsTrackingLimits.MaxEntriesPerQuery);

    /// <summary>Grundstufen aus der Buchung von Seriennummern einer Etappe (verfolgt, zum Zurücknehmen).</summary>
    internal static IQueryable<WmsTrackingEntry> BookedSerials(IQueryable<WmsTrackingEntry> entries, Guid taskId, int stage, Guid[] serialNumberIds) =>
        entries
            .Where(entry => entry.TaskId == taskId
                && entry.Stage == stage
                && entry.Source == TrackingSource.Booking
                && !entry.IsCancelled
                && entry.SerialNumberId != null
                && serialNumberIds.Contains(entry.SerialNumberId.Value))
            .Take(WmsTrackingLimits.MaxEntriesPerQuery);

    /// <summary>Grundstufen aus der Buchung von Mengenartikeln einer Etappe (verfolgt, zum Zurücknehmen).</summary>
    internal static IQueryable<WmsTrackingEntry> BookedQuantities(IQueryable<WmsTrackingEntry> entries, Guid taskId, int stage, Guid[] itemIds) =>
        entries
            .Where(entry => entry.TaskId == taskId
                && entry.Stage == stage
                && entry.Source == TrackingSource.Booking
                && !entry.IsCancelled
                && entry.SerialNumberId == null
                && itemIds.Contains(entry.ItemId))
            .Take(WmsTrackingLimits.MaxEntriesPerQuery);

    /// <summary>
    /// Die Schlüssel der schon vorhandenen, nicht zurückgenommenen Grundstufen: gespeicherte (ohne die in dieser Anfrage
    /// zurückgenommenen) und neue im Speicher.
    /// </summary>
    internal static HashSet<WmsStageKey> CombineExisting(IEnumerable<WmsStageRow> stored, IEnumerable<WmsTrackingEntry> local)
    {
        var tracked = local.ToDictionary(entry => entry.Id);
        var keys = new HashSet<WmsStageKey>();
        foreach (var row in stored)
        {
            if (tracked.TryGetValue(row.Id, out var entry) && entry.IsCancelled)
            {
                continue;
            }

            keys.Add(new WmsStageKey(row.TaskId, row.Stage, row.ItemId, row.SerialNumberId));
        }

        foreach (var entry in tracked.Values.Where(entry => !entry.IsCancelled))
        {
            keys.Add(WmsStageKey.Of(entry));
        }

        return keys;
    }

    private async Task<HashSet<WmsStageKey>> ExistingKeysAsync(List<WmsBaseStageInput> inputs, CancellationToken cancellationToken)
    {
        var stored = new List<WmsStageRow>();
        foreach (var group in inputs.GroupBy(input => (input.TaskId, Stage: WmsTrackingKeys.BaseStage(input.Direction))))
        {
            var serials = group.Select(input => input.SerialNumberId).OfType<Guid>().Where(id => id != Guid.Empty);
            foreach (var chunk in StockModelBuilding.InChunks(serials))
            {
                stored.AddRange(await ExistingSerials(Entries, group.Key.TaskId, group.Key.Stage, chunk)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false));
            }

            var items = group.Where(input => input.SerialNumberId is null || input.SerialNumberId == Guid.Empty).Select(input => input.ItemId);
            foreach (var chunk in StockModelBuilding.InChunks(items))
            {
                stored.AddRange(await ExistingQuantities(Entries, group.Key.TaskId, group.Key.Stage, chunk)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false));
            }
        }

        var taskIds = inputs.Select(input => input.TaskId).ToHashSet();
        var local = Entries.Local.Where(entry => taskIds.Contains(entry.TaskId) && entry.Stage is WmsTrackingKeys.InboundBase or WmsTrackingKeys.OutboundBase);
        return CombineExisting(stored, local);
    }
}

/// <summary>Schlüssel und Id eines gespeicherten Eintrags.</summary>
/// <param name="Id">Die Id.</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Stage">Die Stufe.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="SerialNumberId">Die Seriennummer; leer bei Mengenartikeln.</param>
internal sealed record WmsStageRow(WmsTrackingEntryId Id, Guid TaskId, int Stage, Guid ItemId, Guid? SerialNumberId);
