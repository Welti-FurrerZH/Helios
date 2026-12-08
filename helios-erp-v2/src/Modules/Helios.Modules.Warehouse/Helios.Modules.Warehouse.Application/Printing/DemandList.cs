using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>
/// «Mietartikelbestellungen» und «Verkaufsartikelbestellung» (R-L53, <c>usp_WARE_LL_InitRentItemsPerDay</c>,
/// <c>…InitSalesItemsPerPeriod</c>): bestellte Mengen im Zeitraum je Bereich des Auftrags über P-L5, Summe
/// je Artikel (nach Bezeichnung) und Einzelzeilen – Miete nach Auftrag, Etappe, Bezeichnung; Verkauf nach
/// Datum, Auftrag, Etappe, Bezeichnung und mit Datum (wie <c>ORDER BY … udf_ITEM_ItemDescr</c>). Gelöschte
/// Aufträge zählen nicht (Angebot des Auftrags).
/// </summary>
internal static class DemandList
{
    /// <summary>Titel der Mietartikelbestellungen.</summary>
    public const string RentTitle = "Mietartikelbestellungen";

    /// <summary>Titel der Verkaufsartikelbestellung.</summary>
    public const string SalesTitle = "Verkaufsartikelbestellung";

    /// <summary>Spalten der Summen je Artikel.</summary>
    public static IReadOnlyList<PrintTableColumn> TotalColumns { get; } =
    [
        new("Artikel-Nr.", 28),
        new("Bezeichnung", 0),
        new("Menge", 22, PrintAlignment.Right),
    ];

    /// <summary>Baut die Liste der Gruppenart 3 (Miete) oder 1 (Verkauf).</summary>
    public static async Task<Result<WarehouseListDocument>> BuildAsync(
        WarehouseListSources sources,
        WarehouseListRequest request,
        bool rent,
        CancellationToken ct)
    {
        var filter = request.Filter;
        var from = filter.From ?? throw new ArgumentException("Datum von fehlt.", nameof(request));
        var to = filter.To ?? throw new ArgumentException("Datum bis fehlt.", nameof(request));
        if (request.DepartmentId is not { } departmentId)
        {
            return Result.Fail<WarehouseListDocument>(new ValidationError(
                $"{nameof(BuildWarehouseList.Filter)}.{nameof(WarehouseListFilter.DepartmentId)}",
                "Bitte einen Bereich wählen."));
        }

        var groupType = rent ? ItemStockList.RentGroupType : ItemStockList.SalesGroupType;
        var demand = await sources.Demand.ListDemandAsync(from, to, departmentId, groupType, ct).ConfigureAwait(false);
        if (demand.IsFailed)
        {
            return Result.Fail<WarehouseListDocument>(demand.Errors);
        }

        var rows = demand.Value;
        var items = await WarehouseListLookups.ItemsAsync(sources.Items, rows.Select(row => row.ItemId), ct).ConfigureAwait(false);
        var customers = await WarehouseListLookups.CustomersAsync(sources.Names, rows.Select(row => row.CustomerId).OfType<Guid>(), ct).ConfigureAwait(false);

        var totals = Totals(rows, items);
        var details = Details(rows, items, rent);
        if (totals.Count + details.Count > sources.Settings.MaxListRows)
        {
            return Result.Fail<WarehouseListDocument>(WarehouseErrors.ListTooManyRows(sources.Settings.MaxListRows));
        }

        var body = new List<PrintBlock>();
        if (rows.Count == 0)
        {
            body.Add(WarehouseListLayout.Note(WarehouseListLayout.NoEntries));
        }
        else
        {
            body.Add(new PrintHeading("Total je Artikel", 2));
            body.Add(new PrintTable(
                TotalColumns,
                totals.Select(total => new PrintTableRow([total.Item?.Number ?? string.Empty, Name(total.Item), WarehouseListFormat.Quantity(total.Quantity)])).ToList()));
            body.Add(new PrintHeading("Einzelzeilen", 2));
            body.Add(new PrintTable(DetailColumns(rent), details.Select(row => DetailRow(row, items, customers, rent)).ToList()));
        }

        var title = rent ? RentTitle : SalesTitle;
        var head = new[]
        {
            $"Zeitraum: {WarehouseListFormat.DateRange(from, to)}",
            $"Bereich: {request.DepartmentName}",
        };
        var document = WarehouseListLayout.Compose(title, head, request.Printed, WarehouseListLayout.Portrait, body);
        return Result.Ok(new WarehouseListDocument(document, WarehouseListFormat.FileName(title, WarehouseListFormat.FileRange(from, to))));
    }

    /// <summary>Summe je Artikel, nach Bezeichnung und Nummer.</summary>
    public static IReadOnlyList<(Guid ItemId, WarehouseItem? Item, decimal Quantity)> Totals(
        IEnumerable<WarehouseDemandRow> rows,
        IReadOnlyDictionary<Guid, WarehouseItem> items) =>
        rows.GroupBy(row => row.ItemId)
            .Select(group => (ItemId: group.Key, Item: items.GetValueOrDefault(group.Key), Quantity: group.Sum(row => row.Quantity)))
            .OrderBy(total => total.Item?.Name ?? "\xFFFF", WarehouseListFormat.NameOrder)
            .ThenBy(total => total.Item?.Number ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(total => total.ItemId)
            .ToList();

    /// <summary>Einzelzeilen: Miete nach Auftrag, Etappe, Bezeichnung (dann Nummer); Verkauf zuerst nach Datum.</summary>
    public static IReadOnlyList<WarehouseDemandRow> Details(
        IEnumerable<WarehouseDemandRow> rows,
        IReadOnlyDictionary<Guid, WarehouseItem> items,
        bool rent)
    {
        var ordered = rent
            ? rows.OrderBy(row => row.OrderNumber)
            : rows.OrderBy(row => row.DateFrom).ThenBy(row => row.OrderNumber);
        return ordered
            .ThenBy(row => row.TaskNumber)
            .ThenBy(row => items.GetValueOrDefault(row.ItemId)?.Name ?? "\xFFFF", WarehouseListFormat.NameOrder)
            .ThenBy(row => items.GetValueOrDefault(row.ItemId)?.Number ?? "\xFFFF", StringComparer.Ordinal)
            .ToList();
    }

    private static IReadOnlyList<PrintTableColumn> DetailColumns(bool rent) =>
        rent
            ?
            [
                new("Auftrag", 30),
                new("Kunde", 46),
                new("Artikel-Nr.", 26),
                new("Bezeichnung", 0),
                new("Menge", 20, PrintAlignment.Right),
            ]
            :
            [
                new("Datum", 18),
                new("Auftrag", 30),
                new("Kunde", 40),
                new("Artikel-Nr.", 26),
                new("Bezeichnung", 0),
                new("Menge", 20, PrintAlignment.Right),
            ];

    private static PrintTableRow DetailRow(
        WarehouseDemandRow row,
        IReadOnlyDictionary<Guid, WarehouseItem> items,
        IReadOnlyDictionary<Guid, WarehouseCustomer> customers,
        bool rent)
    {
        var item = items.GetValueOrDefault(row.ItemId);
        var cells = new List<string>(6);
        if (!rent)
        {
            cells.Add(WarehouseListFormat.Date(row.DateFrom));
        }

        cells.Add(WarehouseListFormat.TaskLabel(row.OrderNumber, row.TaskNumber));
        cells.Add(WarehouseListLookups.Customer(customers, row.CustomerId));
        cells.Add(item?.Number ?? string.Empty);
        cells.Add(Name(item));
        cells.Add(WarehouseListFormat.Quantity(row.Quantity));
        return new PrintTableRow(cells);
    }

    private static string Name(WarehouseItem? item) => item is null ? "(Artikel unbekannt)" : item.Name.Trim();
}
