using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports.Lists;

/// <summary>Bewegungen und Bestand eines Kundenartikels in einem Zeitraum.</summary>
internal sealed class WmsItemFlow
{
    /// <summary>Einlagerungen.</summary>
    public decimal Receipt { get; set; }

    /// <summary>Auslagerungen.</summary>
    public decimal Issue { get; set; }

    /// <summary>Entsorgungen.</summary>
    public decimal Disposal { get; set; }

    /// <summary>Änderung des Bestands.</summary>
    public decimal Stock { get; set; }
}

/// <summary>
/// Bewegungen je Kundenartikel ohne Zubehör (WR-M86 bis WR-M89, WR-M91): Artikel mit Seriennummern aus dem
/// Seriennummern-Journal (eine Zeile = ein Stück), Mengenartikel aus den Lagerbewegungen. Zeitraum der Journalzeilen nach
/// Tagen in Zürich, der Bewegungen nach Valuta. Korrekturen (Angleichung Art 9, Inventur) und Umlagerungen sind keine
/// Ein-, Aus- oder Entsorgungen; Korrekturen ändern den Bestand, Umlagerungen nicht (<see cref="WmsReportRules"/>).
/// </summary>
internal static class WmsReportFlows
{
    /// <summary>Rechnet die Bewegungen; <paramref name="from"/> leer = seit Beginn (Bestand).</summary>
    public static async Task<IReadOnlyDictionary<Guid, WmsItemFlow>> ComputeAsync(
        IWmsReportStore store,
        Guid clientId,
        IReadOnlyDictionary<Guid, WmsReportItemRow> items,
        DateOnly? from,
        DateOnly to,
        TimeZoneInfo zone,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WmsItemFlow>();
        WmsItemFlow FlowOf(Guid itemId)
        {
            if (!result.TryGetValue(itemId, out var flow))
            {
                flow = new WmsItemFlow();
                result[itemId] = flow;
            }

            return flow;
        }

        var fromUtc = from is { } start ? WmsReportRules.DayStart(start, zone) : (DateTimeOffset?)null;
        var toUtc = WmsReportRules.DayStart(to.AddDays(1), zone);
        foreach (var sum in await store.JournalSumsAsync(clientId, fromUtc, toUtc, cancellationToken).ConfigureAwait(false))
        {
            if (!items.TryGetValue(sum.ItemId, out var item) || !WmsReportItems.IsPalletItem(item))
            {
                continue;
            }

            var flowClass = WmsReportRules.ClassifySerialJournal(sum.Move, sum.State, sum.BookingKind);
            Add(FlowOf(sum.ItemId), flowClass, sum.Count, WmsReportRules.SerialStockDelta(flowClass) * sum.Count);
        }

        var quantityItems = items.Values.Where(item => !item.HasSerialNumbers && !item.IsAccessories).Select(item => item.Id).ToList();
        if (quantityItems.Count > 0)
        {
            foreach (var sum in await store.MovementSumsAsync(quantityItems, from, to, cancellationToken).ConfigureAwait(false))
            {
                var flowClass = WmsReportRules.ClassifyMovement(sum.Kind, sum.BookingKind, sum.RelocationText == 1, sum.RelocationText == 2, sum.IsInventory);
                Add(FlowOf(sum.ItemId), flowClass, sum.Quantity, WmsReportRules.MovementStockDelta(sum.Kind, sum.Quantity, flowClass));
            }
        }

        return result;
    }

    private static void Add(WmsItemFlow flow, WmsFlowClass flowClass, decimal quantity, decimal stockDelta)
    {
        switch (flowClass)
        {
            case WmsFlowClass.Receipt:
                flow.Receipt += quantity;
                break;
            case WmsFlowClass.Issue:
                flow.Issue += quantity;
                break;
            case WmsFlowClass.Disposal:
                flow.Disposal += quantity;
                break;
        }

        flow.Stock += stockDelta;
    }
}

/// <summary>
/// Gemeinsame Form der Listen L06 bis L09: Artikelnummer, Bezeichnung, Menge, «davon Seriennummern» (F-WM-2: die Zahl
/// des Originals, das nur Artikel mit Seriennummer zählte), Summe.
/// </summary>
internal abstract class WmsItemFlowReport(IWmsReportStore store, IDateTimeProvider clock, WmsReportSettings settings) : WmsReportBase(settings)
{
    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var clientId = ClientOf(filter);
        var items = (await store.ItemsAsync(clientId, true, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
        var (from, to) = Period(filter);
        var flows = await WmsReportFlows.ComputeAsync(store, clientId, items, from, to, clock.SwissTimeZone, cancellationToken).ConfigureAwait(false);
        var rows = new List<IReadOnlyList<object?>>();
        decimal total = 0m, serialTotal = 0m;
        foreach (var item in WmsReportItems.Ordered(items.Values.Where(item => !item.IsAccessories)))
        {
            var value = Value(flows.GetValueOrDefault(item.Id) ?? new WmsItemFlow());
            if (value == 0m)
            {
                continue;
            }

            var serials = item.HasSerialNumbers ? value : 0m;
            total += value;
            serialTotal += serials;
            rows.Add([item.Number, item.Name, value, serials]);
            if (rows.Count > maxRows)
            {
                return TooMany();
            }
        }

        return Result.Ok(Table(rows, [null, null, total, serialTotal]));
    }

    /// <summary>Zeitraum der Bewegungen.</summary>
    protected virtual (DateOnly? From, DateOnly To) Period(WmsReportFilter filter) => (filter.From, filter.To.GetValueOrDefault());

    /// <summary>Menge der Zeile; 0 = keine Zeile.</summary>
    protected abstract decimal Value(WmsItemFlow flow);
}

/// <summary>
/// L06 «Artikel – Anzahl» (WR-M86; <c>usp_WMS_WARE_GetPalettePerCustomerDate</c>): Bestand je Kundenartikel am Ende des
/// Stichtags (Einlagerungen minus Aus- und Entsorgungen), ohne Zubehör; Mengenartikel aus den Bewegungen (neu, F-WM-2).
/// </summary>
internal sealed class L06ItemCountReport(IWmsReportStore store, IDateTimeProvider clock, WmsReportSettings settings)
    : WmsItemFlowReport(store, clock, settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.ItemCountAtDate;

    /// <inheritdoc />
    protected override (DateOnly? From, DateOnly To) Period(WmsReportFilter filter) => (null, filter.Date.GetValueOrDefault());

    /// <inheritdoc />
    protected override decimal Value(WmsItemFlow flow) => flow.Stock;
}

/// <summary>
/// L07 «Artikel – Auslagerungen» (WR-M87; <c>usp_WMS_ITEM_GetItemMoveOut</c>): Auslagerungen und Entsorgungen im
/// Zeitraum (Original: Bewegung 2 mit Zustand 3 oder 4), ohne Zubehör; Mengenartikel neu dabei (FW-18).
/// </summary>
internal sealed class L07ItemsIssuedReport(IWmsReportStore store, IDateTimeProvider clock, WmsReportSettings settings)
    : WmsItemFlowReport(store, clock, settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.ItemsIssued;

    /// <inheritdoc />
    protected override decimal Value(WmsItemFlow flow) => flow.Issue + flow.Disposal;
}

/// <summary>
/// L08 «Artikel – Einlagerungen» (WR-M88; <c>usp_WMS_ITEM_GetItemMoveIn</c>): Einlagerungen im Zeitraum (Original:
/// Bewegung 1 mit Zustand 1 oder 2), ohne Zubehör; Mengenartikel neu dabei (FW-18).
/// </summary>
internal sealed class L08ItemsReceivedReport(IWmsReportStore store, IDateTimeProvider clock, WmsReportSettings settings)
    : WmsItemFlowReport(store, clock, settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.ItemsReceived;

    /// <inheritdoc />
    protected override decimal Value(WmsItemFlow flow) => flow.Receipt;
}

/// <summary>
/// L09 «Artikel – Entsorgung» (WR-M89; <c>usp_WMS_ITEM_GetItemMoveOutRemoval</c>): Entsorgungen im Zeitraum (Original:
/// Bewegung 2 mit Zustand 4), ohne Zubehör; Mengenartikel mit der Buchungsart «Entsorgen».
/// </summary>
internal sealed class L09ItemsDisposedReport(IWmsReportStore store, IDateTimeProvider clock, WmsReportSettings settings)
    : WmsItemFlowReport(store, clock, settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.ItemsDisposed;

    /// <inheritdoc />
    protected override decimal Value(WmsItemFlow flow) => flow.Disposal;
}

/// <summary>
/// L11 «Artikel – Lagerumschlag» (WR-M91; <c>usp_WMS_ITEM_GetInventoryTurnover</c>): Bestand am Ende des Tags vor «von»
/// aus Journal bzw. Bewegungen (das Original las ab 3.4.2023 die Historie des Vortags, FW-17), Auslagerungen im Zeitraum
/// (Original: Bewegung 2 mit Zustand 3) und Umschlag = Auslagerungen ÷ Bestand × 100; Bestand 0 → «–». Bestand und
/// Auslagerungen je mit «davon Seriennummern» (F-WM-2).
/// </summary>
internal sealed class L11TurnoverReport(IWmsReportStore store, IDateTimeProvider clock, WmsReportSettings settings) : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.Turnover;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var clientId = ClientOf(filter);
        var from = filter.From.GetValueOrDefault();
        var to = filter.To.GetValueOrDefault();
        var items = (await store.ItemsAsync(clientId, true, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
        var stock = await WmsReportFlows.ComputeAsync(store, clientId, items, null, from.AddDays(-1), clock.SwissTimeZone, cancellationToken).ConfigureAwait(false);
        var period = await WmsReportFlows.ComputeAsync(store, clientId, items, from, to, clock.SwissTimeZone, cancellationToken).ConfigureAwait(false);
        var rows = new List<IReadOnlyList<object?>>();
        decimal stockTotal = 0m, serialStockTotal = 0m, issuedTotal = 0m, serialIssuedTotal = 0m;
        foreach (var item in WmsReportItems.Ordered(items.Values.Where(item => !item.IsAccessories)))
        {
            var before = stock.GetValueOrDefault(item.Id)?.Stock ?? 0m;
            var issued = period.GetValueOrDefault(item.Id)?.Issue ?? 0m;
            if (before == 0m && issued == 0m)
            {
                continue;
            }

            var (serialStock, serialIssued) = item.HasSerialNumbers ? (before, issued) : (0m, 0m);
            stockTotal += before;
            serialStockTotal += serialStock;
            issuedTotal += issued;
            serialIssuedTotal += serialIssued;
            rows.Add([item.Number, item.Name, before, serialStock, issued, serialIssued, TurnoverCell(before, issued)]);
            if (rows.Count > maxRows)
            {
                return TooMany();
            }
        }

        return Result.Ok(Table(rows, [null, null, stockTotal, serialStockTotal, issuedTotal, serialIssuedTotal, TurnoverCell(stockTotal, issuedTotal)]));
    }

    /// <summary>Zelle des Umschlags: Prozent oder «–».</summary>
    internal static object TurnoverCell(decimal stock, decimal issued) =>
        WmsReportRules.Turnover(stock, issued) is { } percent ? percent : WmsReportRules.NoTurnover;
}
