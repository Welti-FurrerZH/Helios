using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>
/// «Artikel Lagerbestand» (R-L50, <c>usp_RPLL_1514_GetItemOnStock</c>): aktive Artikel der Gruppenarten 1
/// und 3 mit Artikelnummer kleiner als <c>ItemStockNumberBelow</c> (Textvergleich, leer = alle), nach
/// Gruppenart und Bezeichnung, «(V)» Verkauf und «(M)» Miete. Ohne Stichtag heutiger Bestand und Summe des
/// Journals nebeneinander; mit Stichtag der Bestand am Ende dieses Tages (rückwärts vom heutigen Bestand;
/// Umlagerungen neutral, F-L34). Firmenweit wie im Original.
/// </summary>
internal static class ItemStockList
{
    /// <summary>Titel der Liste.</summary>
    public const string Title = "Artikel Lagerbestand";

    /// <summary>Gruppenart Verkauf.</summary>
    public const int SalesGroupType = 1;

    /// <summary>Gruppenart Miete.</summary>
    public const int RentGroupType = 3;

    /// <summary>Hinweis zur Spalte «Journal»: Das Journal ist ab 2020 übernommen (A-L09).</summary>
    public const string JournalNote = "«Journal»: Summe der Bewegungen ab der Übernahme 2020 (ältere im Altsystem)";

    /// <summary>Baut die Liste.</summary>
    public static async Task<Result<WarehouseListDocument>> BuildAsync(WarehouseListSources sources, WarehouseListRequest request, CancellationToken ct)
    {
        if (!sources.Items.IsAvailable)
        {
            return Result.Fail<WarehouseListDocument>(WarehouseErrors.ItemUnavailable());
        }

        var settings = sources.Settings;
        var valueDate = request.Filter.ValueDate;
        var tree = await sources.Trees.LoadAsync(ct).ConfigureAwait(false);
        var stockLocations = tree.Nodes.Where(node => node.IsStockLocation).Select(node => node.Id).Distinct().ToList();
        var current = new Dictionary<Guid, decimal>();
        foreach (var chunk in stockLocations.Chunk(WarehouseListLookups.ChunkSize))
        {
            foreach (var balance in await sources.Stock.ListAtAsync(chunk, ct).ConfigureAwait(false))
            {
                current[balance.ItemId] = current.GetValueOrDefault(balance.ItemId) + balance.Quantity;
            }
        }

        IReadOnlyDictionary<Guid, decimal> journalTotals = new Dictionary<Guid, decimal>();
        IReadOnlyList<MovementDelta> after = [];
        if (valueDate is { } day)
        {
            after = await sources.Journal.ListAfterAsync(day, null, ct).ConfigureAwait(false);
        }
        else
        {
            journalTotals = await sources.Journal.JournalTotalsAsync(null, ct).ConfigureAwait(false);
        }

        var candidates = current.Keys
            .Concat(journalTotals.Keys)
            .Concat(after.Select(movement => movement.ItemId))
            .Distinct()
            .ToList();
        var items = await WarehouseListLookups.ItemsAsync(sources.Items, candidates, ct).ConfigureAwait(false);
        var listed = items.Values
            .Where(item => IsListed(item, settings.ItemStockNumberBelow))
            .OrderBy(item => item.GroupTypeNumber)
            .ThenBy(item => item.Name, WarehouseListFormat.NameOrder)
            .ThenBy(item => item.Number, StringComparer.Ordinal)
            .ToList();
        if (listed.Count > settings.MaxListRows)
        {
            return Result.Fail<WarehouseListDocument>(WarehouseErrors.ListTooManyRows(settings.MaxListRows));
        }

        var afterByItem = after.ToLookup(movement => movement.ItemId);
        var rows = listed.Select(item =>
        {
            var stock = current.GetValueOrDefault(item.Id);
            return valueDate is null
                ? new PrintTableRow([item.Number, Label(item), WarehouseListFormat.Quantity(stock), WarehouseListFormat.Quantity(journalTotals.GetValueOrDefault(item.Id))])
                : new PrintTableRow([item.Number, Label(item), WarehouseListFormat.Quantity(StockAtDate.Total(stock, afterByItem[item.Id]))]);
        }).ToList();

        IReadOnlyList<PrintTableColumn> columns = valueDate is { } date
            ?
            [
                new("Artikel-Nr.", 28),
                new("Bezeichnung", 0),
                new($"Bestand per {WarehouseListFormat.Date(date)}", 34, PrintAlignment.Right),
            ]
            :
            [
                new("Artikel-Nr.", 28),
                new("Bezeichnung", 0),
                new("Bestand", 24, PrintAlignment.Right),
                new("Journal", 24, PrintAlignment.Right),
            ];
        IReadOnlyList<PrintBlock> body = rows.Count == 0
            ? [WarehouseListLayout.Note(WarehouseListLayout.NoEntries)]
            : [new PrintTable(columns, rows)];

        var below = string.IsNullOrWhiteSpace(settings.ItemStockNumberBelow) ? string.Empty : $"Artikel-Nr. kleiner als {settings.ItemStockNumberBelow.Trim()}";
        var head = new[]
        {
            valueDate is { } stichtag ? $"Stichtag: {WarehouseListFormat.Date(stichtag)} (Ende des Tages)" : "Stichtag: heute, mit Summe des Journals",
            valueDate is null ? JournalNote : string.Empty,
            below,
        };
        var document = WarehouseListLayout.Compose(Title, head, request.Printed, WarehouseListLayout.Portrait, body);
        var suffix = valueDate is { } fileDay ? WarehouseListFormat.FileDay(fileDay) : "heute";
        return Result.Ok(new WarehouseListDocument(document, WarehouseListFormat.FileName(Title, suffix)));
    }

    /// <summary>Aktiver Artikel der Gruppenart 1 oder 3 mit Nummer kleiner als die Grenze (Textvergleich; leer = alle).</summary>
    public static bool IsListed(WarehouseItem item, string? numberBelow)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.IsActive || item.GroupTypeNumber is not (SalesGroupType or RentGroupType))
        {
            return false;
        }

        var limit = numberBelow?.Trim() ?? string.Empty;
        return limit.Length == 0 || string.CompareOrdinal(item.Number.Trim(), limit) < 0;
    }

    /// <summary>Bezeichnung mit «(V)» für Verkauf oder «(M)» für Miete (wie im Original).</summary>
    public static string Label(WarehouseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return LocationRules.StockLabel(item.Name, item.GroupTypeNumber);
    }
}
