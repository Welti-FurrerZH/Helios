using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports.Lists;

/// <summary>
/// L10 «Artikel – Falsche Umbuchungen» (WR-M90; <c>usp_WMS_WARE_GetWrongRelocation</c>): Seriennummern des Lagerkunden
/// mit offener Umlagerung (ungerade Zahl Umlagerungsbuchungen oder Zustand «Umlagerung») mit allen Journalzeilen; Namen
/// statt Ids.
/// </summary>
internal sealed class L10OpenRelocationsReport(
    IWmsReportStore store,
    IWmsTaskDirectory tasks,
    WmsReportLocations locations,
    WmsReportSettings settings)
    : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.OpenRelocations;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var clientId = ClientOf(filter);
        var odd = await store.RelocationCountsAsync(clientId, maxRows, cancellationToken).ConfigureAwait(false);
        var inTransit = await store.SerialsAsync(clientId, [SerialState.InTransit], false, maxRows, cancellationToken).ConfigureAwait(false);
        if (odd.Count > maxRows || inTransit.Count > maxRows)
        {
            return TooMany();
        }

        var counts = odd.ToDictionary(row => row.SerialId, row => row.Count);
        var serials = (await store.SerialsByIdAsync([.. counts.Keys], cancellationToken).ConfigureAwait(false))
            .Concat(inTransit)
            .GroupBy(serial => serial.SerialId)
            .Select(group => group.First())
            .Where(serial => WmsReportRules.HasOpenRelocation(counts.GetValueOrDefault(serial.SerialId), (int)serial.State))
            .ToDictionary(serial => serial.SerialId);
        if (serials.Count == 0)
        {
            return Result.Ok(Table([]));
        }

        var journal = await store.JournalOfSerialsAsync([.. serials.Keys], maxRows, cancellationToken).ConfigureAwait(false);
        if (journal.Count > maxRows)
        {
            return TooMany();
        }

        var items = (await store.ItemsAsync(clientId, true, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
        var taskOfLine = await store.TasksOfLinesAsync([.. journal.Where(row => row.OrderLineId is not null).Select(row => row.OrderLineId.GetValueOrDefault())], cancellationToken)
            .ConfigureAwait(false);
        var taskViews = await WmsReportTasks.GetAsync(tasks, [.. taskOfLine.Values], cancellationToken).ConfigureAwait(false);
        var paths = await locations.PathsAsync([.. journal.Where(row => row.LocationId is not null).Select(row => row.LocationId.GetValueOrDefault())], cancellationToken)
            .ConfigureAwait(false);

        var rows = journal
            .Select(row => (Serial: serials[row.SerialId], Row: row))
            .OrderBy(entry => entry.Serial.Number, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Serial.SerialId)
            .ThenBy(entry => entry.Row.CreatedAt)
            .Select(entry =>
            {
                var item = items.GetValueOrDefault(entry.Serial.ItemId);
                var task = entry.Row.OrderLineId is { } lineId && taskOfLine.TryGetValue(lineId, out var taskId) ? taskViews.GetValueOrDefault(taskId) : null;
                return (IReadOnlyList<object?>)
                [
                    entry.Serial.Number,
                    item?.Number ?? string.Empty,
                    item?.Name ?? string.Empty,
                    task is null ? string.Empty : WmsReportRules.OrderTask(task.OrderNumber, task.TaskNumber),
                    entry.Row.LocationId is null ? string.Empty : WmsReportLocations.Of(paths, entry.Row.LocationId),
                    WmsReportRules.MoveText(entry.Row.Move),
                    SerialStateRules.Text(entry.Row.State, "de"),
                    entry.Row.Remarks,
                    entry.Row.CreatedByName,
                    entry.Row.CreatedAt,
                ];
            })
            .ToList();
        return Result.Ok(Table(rows));
    }
}

/// <summary>
/// L12 «Artikel – Serien-Nr Auslagerung» (WR-M92; <c>usp_WMS_ITEM_GetItemSerialJournalExcel</c>): Auslagerungen der
/// Seriennummern auf eine Kundenartikel-Zeile einer Etappe mit Datum im Zeitraum, wahlweise nur eines Auftrags; alle
/// Etappen, nicht nur die der Disposition (wie das Original). Das Verzeichnis liest höchstens
/// <see cref="WmsOrderLimits.MaxTasksPerPeriod"/> Etappen; wer die Grenze erreicht, erhält «Bitte Filter einschränken»
/// statt einer unvollständigen Liste. Dossier- und Auftragsnummer als Text in der Schreibweise von Helios.
/// </summary>
internal sealed class L12SerialsIssuedReport(IWmsReportStore store, IWmsTaskDirectory tasks, WmsReportSettings settings) : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.SerialsIssued;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var clientId = ClientOf(filter);
        var listed = await tasks.ListTasksAsync(clientId, filter.From.GetValueOrDefault(), filter.To.GetValueOrDefault(), false, cancellationToken).ConfigureAwait(false);
        if (listed.Count >= WmsOrderLimits.MaxTasksPerPeriod)
        {
            return Result.Fail<WmsReportTable>(WmsReportRules.TooManyTasks(WmsOrderLimits.MaxTasksPerPeriod));
        }

        var taskList = listed
            .Where(task => filter.OrderNumber is not { } number || task.OrderNumber == number)
            .GroupBy(task => task.TaskId)
            .ToDictionary(group => group.Key, group => group.First());
        if (taskList.Count == 0)
        {
            return Result.Ok(Table([]));
        }

        var lines = await store.LinesOfTasksAsync([.. taskList.Keys], maxRows, cancellationToken).ConfigureAwait(false);
        if (lines.Count > maxRows)
        {
            return TooMany();
        }

        var issued = lines.Count == 0 ? [] : await store.IssuedSerialsAsync(clientId, [.. lines.Keys], maxRows, cancellationToken).ConfigureAwait(false);
        if (issued.Count > maxRows)
        {
            return TooMany();
        }

        var items = (await store.ItemsAsync(clientId, true, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
        var rows = issued
            .Select(row => (Row: row, Task: taskList[lines[row.OrderLineId]], Item: items.GetValueOrDefault(row.ItemId)))
            .OrderBy(entry => entry.Task.DateFrom)
            .ThenBy(entry => entry.Task.OrderNumber)
            .ThenBy(entry => entry.Task.TaskNumber)
            .ThenBy(entry => entry.Item?.Number ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Row.Number, StringComparer.OrdinalIgnoreCase)
            .Select(entry => (IReadOnlyList<object?>)
            [
                WmsReportRules.DossierNumber(entry.Task.DossierNumber),
                WmsReportRules.OrderNumber(entry.Task.OrderNumber),
                entry.Task.TaskName,
                entry.Task.DateFrom,
                entry.Item?.Name ?? string.Empty,
                entry.Item?.Number ?? string.Empty,
                entry.Row.Number,
                entry.Row.AssetNumber,
            ])
            .ToList();
        return Result.Ok(Table(rows));
    }
}

/// <summary>
/// L13 «Artikel – Serien-Nr Status» (WR-M93; <c>usp_WMS_ITEM_GetItemSerialExcel</c>): je Seriennummer die letzte Ein-
/// oder Auslagerung; Anzeige alle / mit Auftrag / ohne Auftrag; die Auftragsnummer filtert in jeder Anzeige (FW-21).
/// Wie das Original ohne Seriennummern gelöschter Kundenartikel (:54) und ohne Seriennummern ohne Ein- oder Auslagerung
/// (:64, Vergleich mit NULL). Auftragsnummer als Text «150-00123».
/// </summary>
internal sealed class L13SerialStatusReport(IWmsReportStore store, IWmsTaskDirectory tasks, WmsReportSettings settings) : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.SerialStatus;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var clientId = ClientOf(filter);
        var serials = await store.SerialStatusAsync(clientId, maxRows, cancellationToken).ConfigureAwait(false);
        if (serials.Count > maxRows)
        {
            return TooMany();
        }

        var taskOfLine = await store.TasksOfLinesAsync([.. serials.Where(row => row.OrderLineId is not null).Select(row => row.OrderLineId.GetValueOrDefault())], cancellationToken)
            .ConfigureAwait(false);
        var taskViews = await WmsReportTasks.GetAsync(tasks, [.. taskOfLine.Values], cancellationToken).ConfigureAwait(false);
        var items = (await store.ItemsAsync(clientId, true, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
        var show = filter.SerialOrder ?? WmsSerialOrderFilter.All;
        var rows = serials
            .Where(row => row.HasMove)
            .Select(row => (Row: row, Task: row.OrderLineId is { } lineId && taskOfLine.TryGetValue(lineId, out var taskId) ? taskViews.GetValueOrDefault(taskId) : null, Item: items.GetValueOrDefault(row.ItemId)))
            .Where(entry => entry.Item is { IsDeleted: false })
            .Where(entry => show switch
            {
                WmsSerialOrderFilter.WithOrder => entry.Row.OrderLineId is not null,
                WmsSerialOrderFilter.WithoutOrder => entry.Row.OrderLineId is null,
                _ => true,
            })
            .Where(entry => filter.OrderNumber is not { } number || entry.Task?.OrderNumber == number)
            .OrderBy(entry => entry.Item?.Number ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Row.Number, StringComparer.OrdinalIgnoreCase)
            .Select(entry => (IReadOnlyList<object?>)
            [
                entry.Item?.Name ?? string.Empty,
                entry.Item?.Number ?? string.Empty,
                entry.Row.Number,
                entry.Row.AssetNumber ?? string.Empty,
                SerialStateRules.Text(entry.Row.State, "de"),
                entry.Task is null ? string.Empty : WmsReportRules.OrderNumber(entry.Task.OrderNumber),
                entry.Task?.TaskName ?? string.Empty,
                entry.Task?.DateFrom,
            ])
            .ToList();
        return Result.Ok(Table(rows));
    }
}

/// <summary>
/// L14 «Artikel – Serien-Nr» (WR-M94; <c>usp_WMS_ITEM_GetItemSerialList</c>): alle Seriennummern (Menge 1) und die
/// Mengenartikel ohne Seriennummer mit Bestand &gt; 0; Zeilen der Artikelcodes zählen nicht als Seriennummer. Wie das
/// Original ohne gelöschte Kundenartikel (:40).
/// </summary>
internal sealed class L14SerialListReport(IWmsReportStore store, WmsReportSettings settings) : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.SerialList;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var clientId = ClientOf(filter);
        var serials = await store.SerialsAsync(clientId, null, false, maxRows, cancellationToken).ConfigureAwait(false);
        if (serials.Count > maxRows)
        {
            return TooMany();
        }

        var items = (await store.ItemsAsync(clientId, true, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
        var quantityItems = items.Values.Where(item => !item.IsDeleted && !item.HasSerialNumbers).Select(item => item.Id).ToList();
        var stock = quantityItems.Count == 0 ? new Dictionary<Guid, decimal>() : await store.StockAsync(quantityItems, cancellationToken).ConfigureAwait(false);

        var entries = serials
            .Select(serial => (Item: items.GetValueOrDefault(serial.ItemId), Serial: serial.Number, State: SerialStateRules.Text(serial.State, "de"), Quantity: 1m))
            .Where(entry => entry.Item is { IsDeleted: false })
            .Concat(stock.Where(entry => entry.Value > 0m && items.ContainsKey(entry.Key))
                .Select(entry => (Item: (WmsReportItemRow?)items[entry.Key], Serial: string.Empty, State: string.Empty, Quantity: entry.Value)))
            .OrderBy(entry => entry.Item?.Number ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Serial, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (entries.Count > maxRows)
        {
            return TooMany();
        }

        var rows = entries
            .Select(entry => (IReadOnlyList<object?>)[entry.Item?.Number ?? string.Empty, entry.Item?.Name ?? string.Empty, entry.Serial, entry.State, entry.Quantity])
            .ToList();
        return Result.Ok(Table(rows, [null, null, null, null, entries.Sum(entry => entry.Quantity)]));
    }
}

/// <summary>
/// L15 «Lagerplatz-Information» (WR-M95; <c>usp_WMS_WARE_GetBinInfoAll</c>): Seriennummern im Zustand 1 oder 2 mit Fach;
/// ein Lagerkunde oder alle sichtbaren (ohne die festen Lagerkunden des Originals, FW-20); nach Lagerort.
/// </summary>
internal sealed class L15BinInformationReport(
    IWmsReportStore store,
    IWmsClientDirectory clients,
    WmsReportLocations locations,
    WmsReportSettings settings)
    : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.BinInformation;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<Guid>? wanted = [ClientOf(filter)];
        if (filter.AllClients)
        {
            // null = alle Lagerkunden (WR-M99).
            wanted = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        }

        var clientRows = await store.ClientsAsync(wanted, cancellationToken).ConfigureAwait(false);
        var found = new List<(WmsReportClientRow Client, WmsReportSerialRow Serial, WmsReportItemRow? Item)>();
        foreach (var client in clientRows)
        {
            var serials = await store.SerialsAsync(client.Id, L02PalletsDetailReport.States, true, maxRows - found.Count, cancellationToken).ConfigureAwait(false);
            if (serials.Count == 0)
            {
                continue;
            }

            var items = (await store.ItemsAsync(client.Id, true, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
            found.AddRange(serials.Select(serial => (client, serial, items.GetValueOrDefault(serial.ItemId))));
            if (found.Count > maxRows)
            {
                return TooMany();
            }
        }

        var paths = await locations.PathsAsync([.. found.Select(entry => entry.Serial.LocationId.GetValueOrDefault())], cancellationToken).ConfigureAwait(false);
        var rows = found
            .Select(entry => (entry.Client, entry.Serial, entry.Item, Path: WmsReportLocations.Of(paths, entry.Serial.LocationId)))
            .OrderBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Item?.Number ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Serial.Number, StringComparer.OrdinalIgnoreCase)
            .Select(entry => (IReadOnlyList<object?>)
            [
                entry.Path,
                entry.Item?.Number ?? string.Empty,
                entry.Serial.Number,
                entry.Item?.Name ?? string.Empty,
                string.Create(CultureInfo.InvariantCulture, $"{entry.Client.Number} {entry.Client.Name}").TrimEnd(),
                entry.Item is null ? string.Empty : WmsReportRules.Dimensions(entry.Item.Width, entry.Item.Length, entry.Item.Height),
                entry.Item?.Color ?? string.Empty,
                entry.Item?.Material ?? string.Empty,
            ])
            .ToList();
        return Result.Ok(Table(rows));
    }
}

/// <summary>
/// L16 «Reservierte Artikel» (WR-M96; <c>usp_WMS_ORDE_GetItemReserved</c>): offene Kundenartikel-Zeilen vom Typ
/// «Auslagern» im Stand &lt; 25 mit Menge minus Liefermenge &gt; 0 (dieselbe Regel <see cref="ReservedQuantity.Of"/> wie
/// Teil 1); Auftrag und Etappe nicht gelöscht (FW-19). Auftragsnummer als Text «150-00123».
/// </summary>
internal sealed class L16ReservedItemsReport(IWmsReportStore store, IWmsTaskDirectory tasks, WmsReportSettings settings) : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.ReservedItems;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var clientId = ClientOf(filter);
        var items = (await store.ItemsAsync(clientId, false, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
        if (items.Count == 0)
        {
            return Result.Ok(Table([]));
        }

        var lines = await store.OpenIssueLinesAsync(clientId, [.. items.Keys], maxRows, cancellationToken).ConfigureAwait(false);
        if (lines.Count > maxRows)
        {
            return TooMany();
        }

        var taskViews = await WmsReportTasks.GetAsync(tasks, [.. lines.Select(line => line.TaskId)], cancellationToken).ConfigureAwait(false);
        var lineTypes = (await tasks.ListLineTypesAsync("de", cancellationToken).ConfigureAwait(false))
            .GroupBy(type => type.Number)
            .ToDictionary(group => group.Key, group => group.First().Name);
        var entries = lines
            .Select(line => (Line: line, Task: taskViews.GetValueOrDefault(line.TaskId), Item: items[line.ItemId], Reserved: ReservedQuantity.Of([new LineOpen(line.LineId, line.Quantity, line.DeliveredQuantity)])))
            .Where(entry => entry.Task is { IsDeleted: false } && entry.Reserved > 0m)
            .OrderBy(entry => entry.Task!.OrderNumber)
            .ThenBy(entry => entry.Task!.TaskNumber)
            .ThenBy(entry => entry.Item.Number, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var rows = entries
            .Select(entry => (IReadOnlyList<object?>)
            [
                WmsReportRules.OrderNumber(entry.Task!.OrderNumber),
                entry.Task.OrderTitle,
                entry.Item.Number,
                entry.Item.Name,
                entry.Reserved,
                entry.Line.Room,
                lineTypes.GetValueOrDefault(entry.Line.LineTypeNumber) ?? entry.Line.LineTypeNumber.ToString(CultureInfo.InvariantCulture),
            ])
            .ToList();
        return Result.Ok(Table(rows, [null, null, null, null, entries.Sum(entry => entry.Reserved), null, null]));
    }
}
