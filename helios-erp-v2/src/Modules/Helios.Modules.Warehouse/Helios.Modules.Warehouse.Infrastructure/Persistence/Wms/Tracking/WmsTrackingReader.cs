using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Domain.Wms.Tracking.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;

/// <summary>
/// Umsetzung von <see cref="IWmsTrackingReader"/> (Entwurf «WMS-Tracking» 6.3): nur lesend, zurückgenommene Einträge
/// zählen nicht, Ids in Abschnitten zu 500.
/// </summary>
internal sealed class WmsTrackingReader(WarehouseDbContext context, IWmsTrackingStageTexts stageTexts) : IWmsTrackingReader
{
    private IQueryable<WmsTrackingEntry> Entries => context.Set<WmsTrackingEntry>().AsNoTracking();

    public async Task<bool> HasInboundTrackingAsync(Guid taskId, CancellationToken cancellationToken) =>
        taskId != Guid.Empty
        && await InboundTracking(Entries, taskId).AnyAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WmsSerialTrackingState>> GetLastStagesAsync(
        IReadOnlyCollection<Guid> serialNumberIds,
        string language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serialNumberIds);
        var rows = new List<WmsLastStageRow>();
        foreach (var chunk in StockModelBuilding.InChunks(serialNumberIds.Where(id => id != Guid.Empty)))
        {
            rows.AddRange(await LastStages(Entries, chunk).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        if (rows.Count == 0)
        {
            return [];
        }

        var catalog = await WmsTrackingStageCatalog.LoadAsync(stageTexts, language, cancellationToken).ConfigureAwait(false);
        return rows
            .OrderBy(row => row.SerialNumberId)
            .Select(row => new WmsSerialTrackingState(row.SerialNumberId, row.OrderId, row.TaskId, row.Stage, catalog.Label(row.Stage), row.RecordedAt))
            .ToList();
    }

    public async Task<IReadOnlyList<WmsTaskTrackingSummary>> SummarizeAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        var totals = new List<WmsStageTotal>();
        foreach (var chunk in StockModelBuilding.InChunks(taskIds.Where(id => id != Guid.Empty)))
        {
            totals.AddRange(await StageTotals(Entries, chunk).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        return Summarize(totals);
    }

    /// <summary>Stufen 21..29 der Einlagerung einer Etappe (Index <c>task_direction_stage</c>).</summary>
    internal static IQueryable<WmsTrackingEntry> InboundTracking(IQueryable<WmsTrackingEntry> entries, Guid taskId) =>
        entries.Where(entry => entry.TaskId == taskId
            && entry.Direction == TrackingDirection.Inbound
            && entry.Stage > WmsTrackingKeys.InboundBase
            && entry.Stage <= WmsTrackingKeys.InboundFirst
            && !entry.IsCancelled);

    /// <summary>
    /// WR-T74: je Seriennummer der jüngste nicht zurückgenommene Eintrag (bei gleichem Zeitpunkt die grössere Id, UUID v7);
    /// höchstens eine Zeile je Seriennummer (Index <c>serial_recorded_at</c>).
    /// </summary>
    internal static IQueryable<WmsLastStageRow> LastStages(IQueryable<WmsTrackingEntry> entries, Guid[] serialNumberIds) =>
        entries
            .Where(entry => entry.SerialNumberId != null && serialNumberIds.Contains(entry.SerialNumberId.Value) && !entry.IsCancelled)
            .GroupBy(entry => entry.SerialNumberId!.Value)
            .Select(group => group
                .OrderByDescending(entry => entry.RecordedAt)
                .ThenByDescending(entry => entry.Id)
                .Select(entry => new WmsLastStageRow(group.Key, entry.OrderId, entry.TaskId, entry.Stage, entry.RecordedAt))
                .First());

    /// <summary>Menge je Etappe, Richtung und Stufe (nicht zurückgenommene; Index <c>task_direction_stage</c> mit Menge und Zustand).</summary>
    internal static IQueryable<WmsStageTotal> StageTotals(IQueryable<WmsTrackingEntry> entries, Guid[] taskIds) =>
        entries
            .Where(entry => taskIds.Contains(entry.TaskId) && !entry.IsCancelled)
            .GroupBy(entry => new { entry.TaskId, entry.Direction, entry.Stage })
            .Select(group => new WmsStageTotal(group.Key.TaskId, group.Key.Direction, group.Key.Stage, group.Sum(entry => entry.Quantity)));

    /// <summary>Aktuelle Stufe (WR-T54) und Menge darauf je Etappe und Richtung.</summary>
    internal static IReadOnlyList<WmsTaskTrackingSummary> Summarize(IEnumerable<WmsStageTotal> totals) =>
        totals
            .GroupBy(total => (total.TaskId, total.Direction))
            .Select(group =>
            {
                var current = TrackingStageRules.CurrentStage(group.Key.Direction, group.Select(total => total.Stage).ToList());
                var pieces = current is null ? 0m : group.Where(total => total.Stage == current).Sum(total => total.Quantity);
                return new WmsTaskTrackingSummary(group.Key.TaskId, group.Key.Direction, current, pieces);
            })
            .Where(summary => summary.CurrentStage is not null)
            .OrderBy(summary => summary.TaskId)
            .ThenBy(summary => summary.Direction)
            .ToList();
}

/// <summary>Letzter Eintrag einer Seriennummer.</summary>
internal sealed record WmsLastStageRow(Guid SerialNumberId, Guid OrderId, Guid TaskId, int Stage, DateTimeOffset RecordedAt);

/// <summary>Menge je Etappe, Richtung und Stufe.</summary>
internal sealed record WmsStageTotal(Guid TaskId, TrackingDirection Direction, int Stage, decimal Quantity);
