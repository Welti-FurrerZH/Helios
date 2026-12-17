using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.History;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports.Lists;

/// <summary>
/// L02 «Anzahl Paletten – Detail» (WR-M82; <c>usp_WMS_WARE_GetPalettePerCustomer</c> mit «nein»): Seriennummern im
/// Zustand 1 und 2 der Kundenartikel mit Seriennummern, ohne Zubehör, je Kundenartikel und Fach eine Zeile.
/// </summary>
internal sealed class L02PalletsDetailReport(IWmsReportStore store, WmsReportLocations locations, WmsReportSettings settings)
    : WmsReportBase(settings)
{
    /// <summary>Zustände «an Lager» und «an Lager über Auftrag» (<c>…GetPalettePerCustomer.sql:62-63</c>).</summary>
    internal static readonly SerialState[] States = [SerialState.InStock, SerialState.InStockReturned];

    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.PalletsDetail;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var clientId = ClientOf(filter);
        var items = (await store.ItemsAsync(clientId, true, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
        var groups = await store.SerialGroupsAsync(clientId, States, maxRows, cancellationToken).ConfigureAwait(false);
        if (groups.Count > maxRows)
        {
            return TooMany();
        }

        var shown = groups
            .Where(group => items.TryGetValue(group.ItemId, out var item) && WmsReportItems.IsPalletItem(item))
            .ToList();
        var paths = await locations.PathsAsync([.. shown.Where(group => group.LocationId is not null).Select(group => group.LocationId.GetValueOrDefault())], cancellationToken)
            .ConfigureAwait(false);
        var rows = shown
            .Select(group => (Item: items[group.ItemId], Location: WmsReportLocations.Of(paths, group.LocationId), group.Count))
            .OrderBy(row => row.Item.Number, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Item.Id)
            .ThenBy(row => row.Location, StringComparer.OrdinalIgnoreCase)
            .Select(row => (IReadOnlyList<object?>)[row.Item.Number, row.Item.Name, row.Location, row.Count])
            .ToList();
        return Result.Ok(Table(rows, [null, null, null, shown.Sum(group => group.Count)], WmsReportCatalog.PalletsDetailNote));
    }
}

/// <summary>
/// L03 «Anzahl Paletten – Total» (WR-M83): «Paletten (Seriennummern)» heute über den Vertrag von Teil 1
/// (<see cref="IWmsStockHistoryReader.CountSerialPalletsNowAsync"/>); OL zählt nicht selbst.
/// </summary>
internal sealed class L03PalletsTotalReport(IWmsStockHistoryReader history, WmsReportSettings settings) : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.PalletsTotal;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var count = await history.CountSerialPalletsNowAsync(ClientOf(filter), cancellationToken).ConfigureAwait(false);
        return Result.Ok(Table([[count.Pallets]]));
    }
}

/// <summary>
/// L04 «Anzahl Paletten – Lagerort Total Datum» (WR-M84): der Lauf der Bestandshistorie am Stichtag
/// (<see cref="IWmsStockHistoryReader.ListTotalsAsync"/>); nichts wird aus Bewegungen nachgerechnet.
/// </summary>
internal sealed class L04PalletsByLocationReport(IWmsStockHistoryReader history, WmsReportSettings settings) : WmsReportBase(settings)
{
    /// <summary>Hinweis ohne Lauf am Stichtag.</summary>
    public static string NoRunNote(DateOnly date) =>
        $"Für den {date.ToString("dd.MM.yyyy", CultureInfo.GetCultureInfo("de-CH"))} gibt es keinen Lauf der Bestandshistorie.";

    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.PalletsByLocationAtDate;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var date = filter.Date.GetValueOrDefault();
        var totals = await history.ListTotalsAsync(ClientOf(filter), date, date, cancellationToken).ConfigureAwait(false);
        var run = totals.Where(total => total.RunDate == date).OrderByDescending(total => total.Pallets).FirstOrDefault();
        if (run is null)
        {
            return Result.Ok(Table([], null, NoRunNote(date)));
        }

        return Result.Ok(Table([[run.LocationCount, run.Pallets, run.TotalQuantity]]));
    }
}

/// <summary>
/// L05 «Anzahl Paletten – Total Datum» (WR-M85): «Paletten (Lagerjournal)» am Ende des Stichtags über den Vertrag von
/// Teil 1 (<see cref="IWmsStockHistoryReader.CountJournalPalletsAsync"/>). Umlagerungen nach der Einstellung
/// <c>Helios:Warehouse:Wms:JournalPalletsRelocationAtBothBins</c>: ab dem Stichtag <c>true</c> (C-097, Q-WK-7 (c): ein
/// umgelagertes Stück zählt nur am neuen Fach, Berichtigung von FW-25); die Code-Vorgabe <c>false</c> rechnet wie das
/// Original.
/// </summary>
internal sealed class L05PalletsAtDateReport(IWmsStockHistoryReader history, WmsReportSettings settings) : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.PalletsAtDate;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var count = await history.CountJournalPalletsAsync(ClientOf(filter), filter.Date.GetValueOrDefault(), cancellationToken).ConfigureAwait(false);
        return Result.Ok(Table([[count]], null, WmsReportCatalog.JournalPalletsNote));
    }
}
