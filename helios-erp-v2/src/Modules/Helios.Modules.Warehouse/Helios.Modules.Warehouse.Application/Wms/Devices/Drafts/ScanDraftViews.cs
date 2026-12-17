using System.Globalization;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;

/// <summary>Baut die Sicht einer Scanliste (auch für die Befehle von S3 und S4, die eine Liste zurückgeben).</summary>
public interface IScanDraftViews
{
    /// <param name="draft">Die Liste (geladen, mit Zeilen).</param>
    /// <param name="changedAt">Zeitpunkt der Änderung im laufenden Befehl; <c>null</c> = gespeicherter Stand.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    Task<ScanDraftDto> BuildAsync(ScanDraft draft, DateTimeOffset? changedAt, CancellationToken cancellationToken);
}

/// <summary>
/// Sicht einer Scanliste (Entwurf «Scanner-App» 8.2): Artikel mit Zeilen, Ist, bei Aufträgen Soll, Farbe und Fächer
/// (WR-S32; offene Positionen über <see cref="IWmsDeviceOrders.GetLinesAsync"/>), bei freien Funktionen B/L/H, Farbe und
/// Material wie <c>MoveInModel</c> des Originals. Liest mit wenigen Abfragen je Liste (Artikel in Blöcken zu 500).
/// </summary>
public sealed class ScanDraftViews(
    IWmsItemReader items,
    IWmsItemReadStore itemStore,
    IWmsClientDirectory clients,
    IWmsTaskDirectory tasks,
    IWmsDeviceOrders deviceOrders) : IScanDraftViews
{
    private const int MaxIdsPerCall = 500;

    /// <inheritdoc />
    public async Task<ScanDraftDto> BuildAsync(ScanDraft draft, DateTimeOffset? changedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var language = WmsValues.DefaultLanguage;
        var title = ScanFunctionTexts.Title(draft.Function);
        var clientId = draft.ClientId;
        var clientName = string.Empty;
        IReadOnlyList<WmsTaskLineView> orderLines = [];

        if (draft.TaskId is { } taskId && ScanFunctionTexts.DirectionOf(draft.Function) is { } direction)
        {
            var task = await tasks.GetTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
            if (task is not null)
            {
                title = $"{title} {BookingFormat.OrderTask(task.OrderNumber, task.TaskNumber)}".Trim();
                clientId = task.ClientId;
                clientName = task.ClientName;
            }

            // Nur offene Positionen (Stand 15 bis 21, usp_WMS_SD_ORDE_GetOrderDetailList.sql:92), wie die Regeln von S3:
            // Abgeschlossene Zeilen haben kein Soll mehr; ihr Artikel gilt beim Scan als Fremdartikel.
            var lines = await deviceOrders.GetLinesAsync(taskId, direction, language, cancellationToken).ConfigureAwait(false);
            orderLines = [.. (lines?.Lines ?? []).Where(line => line.State < WmsProcessingState.Completed)];
        }
        else if (clientId is { } client)
        {
            clientName = (await clients.GetAsync(client, cancellationToken).ConfigureAwait(false))?.Name ?? string.Empty;
        }

        var itemIds = draft.Lines.Select(line => line.ItemId)
            .Concat(draft.ItemId is { } selected ? [selected] : [])
            .Distinct()
            .ToList();
        var summaries = new Dictionary<Guid, WmsItemSummary>();
        foreach (var chunk in itemIds.Chunk(MaxIdsPerCall))
        {
            foreach (var summary in await items.GetManyAsync(chunk, language, cancellationToken).ConfigureAwait(false))
            {
                summaries[summary.ItemId] = summary;
            }
        }

        var cards = new Dictionary<Guid, WmsItem>();
        if (!draft.IsTaskDraft && draft.Lines.Count > 0)
        {
            foreach (var chunk in draft.Lines.Select(line => line.ItemId).Distinct().Chunk(MaxIdsPerCall))
            {
                foreach (var item in await itemStore.ListByIdsAsync(chunk, cancellationToken).ConfigureAwait(false))
                {
                    cards[item.Id.Value] = item;
                }
            }
        }

        var itemName = draft.ItemId is { } chosen && summaries.TryGetValue(chosen, out var chosenItem)
            ? $"{chosenItem.Number} {chosenItem.Name}".Trim()
            : string.Empty;
        var views = draft.IsTaskDraft
            ? OrderItems(draft, orderLines, summaries)
            : FreeItems(draft, summaries, cards);

        return new ScanDraftDto(
            draft.Id.Value,
            draft.Function,
            draft.TaskId,
            title,
            clientId,
            clientName,
            draft.ItemId,
            itemName,
            draft.TargetCode,
            views,
            CanComplete(draft),
            draft.UncommittedCount,
            changedAt ?? draft.UpdatedAt,
            draft.Version);
    }

    /// <summary>Abschluss möglich (WR-S25, WR-S37, WR-S40).</summary>
    public static bool CanComplete(ScanDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Lines.Count == 0)
        {
            return false;
        }

        return draft.Function switch
        {
            ScanFunction.AddSerials => draft.ItemId is not null,
            ScanFunction.StoreIn or ScanFunction.TransferIn => draft.TargetLocationId is not null,
            ScanFunction.OrderReceipt => draft.UncommittedCount == 0,
            _ => true,
        };
    }

    /// <summary>Menge ohne unnötige Nachkommastellen (z. B. «12», «2.5»).</summary>
    public static string FormatQuantity(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static List<ScanDraftItemDto> FreeItems(
        ScanDraft draft,
        Dictionary<Guid, WmsItemSummary> summaries,
        Dictionary<Guid, WmsItem> cards) =>
        [.. draft.Lines
            .GroupBy(line => line.ItemId)
            .OrderByDescending(group => group.Max(line => line.LineNumber))
            .Select(group =>
            {
                summaries.TryGetValue(group.Key, out var summary);
                cards.TryGetValue(group.Key, out var card);
                var dimensions = card is null
                    ? string.Empty
                    : $"{FormatQuantity(card.Width)}/{FormatQuantity(card.Length)}/{FormatQuantity(card.Height)}";
                return new ScanDraftItemDto(
                    group.Key,
                    summary?.Number ?? card?.Number ?? string.Empty,
                    summary?.Name ?? string.Empty,
                    group.First().IsSerial,
                    null,
                    group.Sum(line => line.Quantity),
                    OrderLineState.Open,
                    [],
                    dimensions,
                    card?.Color ?? string.Empty,
                    card?.Material ?? string.Empty,
                    Lines(group));
            })];

    private static List<ScanDraftItemDto> OrderItems(
        ScanDraft draft,
        IReadOnlyList<WmsTaskLineView> orderLines,
        Dictionary<Guid, WmsItemSummary> summaries)
    {
        var result = new List<ScanDraftItemDto>();
        var scanned = draft.Lines.GroupBy(line => line.ItemId).ToDictionary(group => group.Key, group => group.ToList());

        // Positionen der Etappe in ihrer Reihenfolge; dieselbe Nummer mehrfach zählt zusammen (Original: SUM(decQty)).
        foreach (var group in orderLines.GroupBy(line => line.ItemId))
        {
            var first = group.First();
            var ordered = group.Sum(line => line.Quantity);
            var lines = scanned.GetValueOrDefault(group.Key) ?? [];
            var hints = group.SelectMany(line => line.Hints)
                .GroupBy(hint => hint.LocationCode, StringComparer.OrdinalIgnoreCase)
                .Select(hint => $"{hint.First().LocationCode} ({FormatQuantity(hint.First().Quantity)})")
                .ToList();
            result.Add(new ScanDraftItemDto(
                group.Key,
                first.ItemNumber,
                first.ItemName,
                first.HasSerialNumbers,
                ordered,
                lines.Sum(line => line.Quantity),
                StateOf(ordered, lines, isForeign: false),
                hints,
                string.Empty,
                string.Empty,
                string.Empty,
                Lines(lines)));
        }

        // Fremdartikel (WR-S34): gescannt, aber nicht auf der Etappe.
        var onTask = orderLines.Select(line => line.ItemId).ToHashSet();
        foreach (var (itemId, lines) in scanned.Where(entry => !onTask.Contains(entry.Key))
                     .OrderByDescending(entry => entry.Value.Max(line => line.LineNumber)))
        {
            summaries.TryGetValue(itemId, out var summary);
            result.Add(new ScanDraftItemDto(
                itemId,
                summary?.Number ?? string.Empty,
                summary?.Name ?? string.Empty,
                lines[0].IsSerial,
                null,
                lines.Sum(line => line.Quantity),
                StateOf(0m, lines, isForeign: true),
                [],
                string.Empty,
                string.Empty,
                string.Empty,
                Lines(lines)));
        }

        return result;
    }

    private static OrderLineState StateOf(decimal ordered, IReadOnlyCollection<ScanDraftLine> lines, bool isForeign)
    {
        var state = OrderLineRules.StateOf(ordered, lines.Sum(line => line.Quantity), isForeign);
        return state is OrderLineState.Open or OrderLineState.Complete && lines.Count > 0 && lines.All(line => line.IsCommitted)
            ? OrderLineState.Committed
            : state;
    }

    private static List<ScanDraftLineDto> Lines(IEnumerable<ScanDraftLine> lines) =>
        [.. lines.OrderByDescending(line => line.LineNumber)
            .Select(line => new ScanDraftLineDto(line.Id, line.Code, line.Quantity, line.TargetCode, line.IsCommitted) { SourceCode = line.SourceCode })];
}
