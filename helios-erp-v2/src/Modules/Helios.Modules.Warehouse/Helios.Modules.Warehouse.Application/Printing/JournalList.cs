using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>
/// «Lagerjournal» (<c>usp_RPLL_1514_GetWarehouseJournal</c>): die Bewegungen im Zeitraum je Artikel mit
/// Einlagerung, Auslagerung und Saldo. Mit Artikel gilt die Artikelgruppe nicht (wie im Original,
/// <c>SET @intType = NULL</c>). Die Auftrags-Nr. allein zeigt alle Arbeitsschritte des Auftrags, mit
/// Schein-Nr. nur diesen (wie im Original, <c>OD.intOrderTaskID = ISNULL(NULL, …)</c>). Berichtigt
/// gegenüber dem Original: Einlagerung und Auslagerung sind richtig beschriftet und der Saldo ist
/// Ein − Aus (dort vertauscht); Auftrag und Schein, die es nicht gibt, ergeben einen Fehler statt aller
/// Bewegungen; der Text steht immer. Abweichung: Der Bereich filtert die Bewegungen (dort leerte er nur
/// den Lagernamen, R-L05; Zuordnung nach <see cref="DepartmentLocations"/>). Der Leser sucht dazu über
/// die Orte des Bereichs und über die Namen seiner Lagerhäuser im gespeicherten Pfad; so erscheinen
/// auch übernommene Bewegungen ohne Ort und Bewegungen an gelöschten Orten.
/// </summary>
internal static class JournalList
{
    /// <summary>Titel der Liste.</summary>
    public const string Title = "Lagerjournal";

    /// <summary>Den Auftrag mit dieser Nummer gibt es nicht (das Original druckte dann alles).</summary>
    public const string OrderNotFound = "warehouse.list.order_not_found";

    /// <summary>Spalten der Tabelle (A4 quer).</summary>
    public static IReadOnlyList<PrintTableColumn> Columns { get; } =
    [
        new("Datum", 18),
        new("Zeit", 11),
        new("Art", 22),
        new("Menge", 16, PrintAlignment.Right),
        new("Von", 0),
        new("Nach", 0),
        new("Auftrag", 26),
        new("Kunde", 34),
        new("Text", 0),
    ];

    /// <summary>Baut die Liste.</summary>
    public static async Task<Result<WarehouseListDocument>> BuildAsync(WarehouseListSources sources, WarehouseListRequest request, CancellationToken ct)
    {
        var filter = request.Filter;
        var from = filter.From ?? throw new ArgumentException("Datum von fehlt.", nameof(request));
        var to = filter.To ?? throw new ArgumentException("Datum bis fehlt.", nameof(request));
        var settings = sources.Settings;

        Guid? orderId = null;
        Guid? taskId = null;
        var orderText = string.Empty;
        if (filter.OrderNumber is { } orderNumber)
        {
            if (!sources.Orders.IsAvailable)
            {
                return Result.Fail<WarehouseListDocument>(IntegrationErrors.Unavailable(UnavailableWarehouseOrderGateway.PortName));
            }

            if (filter.TaskNumber is { } taskNumber)
            {
                var task = await sources.Orders.FindTaskAsync(orderNumber, taskNumber, ct).ConfigureAwait(false);
                if (task is null)
                {
                    return Result.Fail<WarehouseListDocument>(WarehouseErrors.Rule(
                        WarehouseListRules.TaskNotFound,
                        $"Auftrag {WarehouseListFormat.TaskLabel(orderNumber, taskNumber)} gibt es nicht. Bitte Auftrags-Nr. und Schein-Nr. prüfen."));
                }

                orderId = task.OrderId;
                taskId = task.TaskId;
                orderText = WarehouseListFormat.TaskLabel(task.OrderNumber, task.TaskNumber);
            }
            else
            {
                // Ohne Schein-Nr.: alle Arbeitsschritte des Auftrags (Original: ISNULL(@intOrderTaskID, …)).
                var order = await sources.Orders.FindOrderAsync(orderNumber, ct).ConfigureAwait(false);
                if (order is not { } foundOrder || foundOrder == Guid.Empty)
                {
                    return Result.Fail<WarehouseListDocument>(WarehouseErrors.Rule(
                        OrderNotFound,
                        $"Auftrag {WarehouseListFormat.OrderNumber(orderNumber)} gibt es nicht. Bitte die Auftrags-Nr. prüfen."));
                }

                orderId = foundOrder;
                orderText = WarehouseListFormat.OrderNumber(orderNumber);
            }
        }

        // Mit Artikel gilt die Artikelgruppe nicht (Original: SET @intType = NULL).
        var groupFilter = filter.ItemId is null ? filter.ItemGroupId : null;
        var cap = groupFilter is not null
            ? settings.MaxListRows * WarehouseListRules.GroupScanFactor
            : settings.MaxListRows;
        DepartmentLocations? department = null;
        if (request.DepartmentId is { } departmentId)
        {
            var tree = await sources.Trees.LoadAsync(ct).ConfigureAwait(false);
            department = new DepartmentLocations(tree, departmentId);
        }

        var search = new StockMovementFilter(from, to, null, filter.ItemId, filter.CustomerId, orderId, taskId, null);
        var loaded = await WarehouseJournalLoader.LoadAsync(
            sources.Journal,
            search,
            department?.ToRead,
            department?.WarehouseNames,
            cap,
            settings.MaxListRows,
            ct).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return Result.Fail<WarehouseListDocument>(loaded.Errors);
        }

        var movements = loaded.Value;
        if (department is not null)
        {
            movements = movements.Where(department.Touches).ToList();
        }

        var itemIds = movements.Select(movement => movement.ItemId).ToList();
        if (filter.ItemId is { } wantedItem)
        {
            itemIds.Add(wantedItem);
        }

        var items = await WarehouseListLookups.ItemsAsync(sources.Items, itemIds, ct).ConfigureAwait(false);
        if (groupFilter is { } groupId)
        {
            if (!sources.Items.IsAvailable)
            {
                return Result.Fail<WarehouseListDocument>(WarehouseErrors.ItemUnavailable());
            }

            movements = movements.Where(movement => items.TryGetValue(movement.ItemId, out var item) && item.GroupId == groupId).ToList();
        }

        var groups = Group(movements, items);
        if (movements.Count + (2 * groups.Count) > settings.MaxListRows)
        {
            return Result.Fail<WarehouseListDocument>(WarehouseErrors.ListTooManyRows(settings.MaxListRows));
        }

        var orders = await WarehouseListLookups.OrdersAsync(sources.Orders, movements, ct).ConfigureAwait(false);
        if (orderId is { } knownOrder && filter.OrderNumber is { } number)
        {
            // Ohne Schein-Nr. ist nur der Auftrag bekannt; die Etappen kommen über die Positionen.
            orders.Add(knownOrder, number, taskId ?? Guid.Empty, filter.TaskNumber ?? 0);
        }

        var customerIds = movements.Select(movement => movement.CustomerId).OfType<Guid>().ToList();
        if (filter.CustomerId is { } wantedCustomer)
        {
            customerIds.Add(wantedCustomer);
        }

        var customers = await WarehouseListLookups.CustomersAsync(sources.Names, customerIds, ct).ConfigureAwait(false);

        var body = new List<PrintBlock>();
        if (groups.Count == 0)
        {
            body.Add(WarehouseListLayout.Note(WarehouseListLayout.NoEntries));
        }
        else
        {
            body.Add(new PrintTable(Columns, Rows(groups, orders, customers, request.Zone)));
        }

        var head = new List<string>
        {
            $"Zeitraum: {WarehouseListFormat.DateRange(from, to)}",
            $"Bereich: {request.DepartmentName}",
        };
        if (groupFilter is not null)
        {
            head.Add("nur die gewählte Artikelgruppe");
        }

        if (filter.ItemId is { } headItem)
        {
            head.Add($"Artikel: {WarehouseListFormat.Item(items.GetValueOrDefault(headItem))}");
        }

        if (filter.CustomerId is { } headCustomer)
        {
            var name = WarehouseListLookups.Customer(customers, headCustomer);
            head.Add($"Kunde: {(name.Length == 0 ? "(unbekannt)" : name)}");
        }

        if (orderText.Length > 0)
        {
            head.Add($"Auftrag: {orderText}");
        }

        var document = WarehouseListLayout.Compose(Title, head, request.Printed, WarehouseListLayout.Landscape, body);
        return Result.Ok(new WarehouseListDocument(document, WarehouseListFormat.FileName(Title, WarehouseListFormat.FileRange(from, to))));
    }

    /// <summary>Summen eines Artikels: Einlagerung, Auslagerung, Saldo = Ein − Aus (Umlagerungen neutral).</summary>
    public static (decimal In, decimal Out, decimal Balance) Totals(IEnumerable<StockMovement> movements)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var inbound = 0m;
        var outbound = 0m;
        foreach (var movement in movements)
        {
            if (movement.Kind == StockMovementKind.Inbound)
            {
                inbound += movement.Quantity;
            }
            else if (movement.Kind == StockMovementKind.Outbound)
            {
                outbound += movement.Quantity;
            }
        }

        return (inbound, outbound, inbound - outbound);
    }

    /// <summary>Die Bewegungen je Artikel, nach Artikelnummer und Bezeichnung.</summary>
    public static IReadOnlyList<(Guid ItemId, WarehouseItem? Item, IReadOnlyList<StockMovement> Rows)> Group(
        IEnumerable<StockMovement> movements,
        IReadOnlyDictionary<Guid, WarehouseItem> items) =>
        movements
            .GroupBy(movement => movement.ItemId)
            .Select(group => (ItemId: group.Key, Item: items.GetValueOrDefault(group.Key), Rows: (IReadOnlyList<StockMovement>)group.ToList()))
            .OrderBy(group => group.Item?.Number ?? "\xFFFF", StringComparer.Ordinal)
            .ThenBy(group => group.Item?.Name ?? string.Empty, WarehouseListFormat.NameOrder)
            .ThenBy(group => group.ItemId)
            .ToList();

    private static List<PrintTableRow> Rows(
        IReadOnlyList<(Guid ItemId, WarehouseItem? Item, IReadOnlyList<StockMovement> Rows)> groups,
        OrderLabels orders,
        IReadOnlyDictionary<Guid, WarehouseCustomer> customers,
        TimeZoneInfo zone)
    {
        var rows = new List<PrintTableRow>();
        foreach (var group in groups)
        {
            rows.Add(new PrintTableRow([WarehouseListFormat.Item(group.Item)], PrintRowStyle.GroupHeader));
            foreach (var movement in group.Rows)
            {
                rows.Add(new PrintTableRow(
                [
                    WarehouseListFormat.Date(movement.ValueDate),
                    WarehouseListFormat.Time(movement.BookedAt, zone),
                    WarehouseListFormat.Kind(movement.Kind),
                    WarehouseListFormat.Quantity(movement.Quantity),
                    movement.FromPath,
                    movement.ToPath,
                    orders.Of(movement.OrderId, movement.TaskId),
                    WarehouseListLookups.Customer(customers, movement.CustomerId),
                    movement.Text,
                ]));
            }

            var (inbound, outbound, balance) = Totals(group.Rows);
            rows.Add(new PrintTableRow(
            [
                "Total",
                string.Empty,
                "Saldo",
                WarehouseListFormat.Quantity(balance),
                $"Einlagerung {WarehouseListFormat.Quantity(inbound)}",
                $"Auslagerung {WarehouseListFormat.Quantity(outbound)}",
            ],
            PrintRowStyle.Subtotal));
        }

        return rows;
    }
}
