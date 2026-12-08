using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>
/// «Artikel Kontoblatt» (R-L52, <c>usp_RPLL_1514_GetItemAccountBalanceSheet</c>): Anfangsbestand am Ende
/// des Tages vor «Datum von» (R-L50), danach die Bewegungen des Zeitraums mit laufendem Saldo. Firmenweit
/// für alle wie im Original (der Dialog hat keinen Bereich, <c>clsWarehouse</c> übergibt 0); Umlagerungen
/// stehen in der Liste, zählen aber weder als Ein- noch als Ausgang (wie dort). Der Artikel ist Pflicht
/// (das Original mischte ohne Artikel alle Artikel in einen Saldo); Lagermiete-Artikel gehören dazu (dort
/// ausgeschlossen); die Pfade stehen (dort fehlte stets der Lagername), ohne Administratorrecht nur die
/// des eigenen Bereichs (R-L05, Zuordnung nach <see cref="DepartmentLocations"/>).
/// </summary>
internal static class ItemAccountList
{
    /// <summary>Titel der Liste.</summary>
    public const string Title = "Artikel Kontoblatt";

    /// <summary>Statt des Pfads eines Orts ausserhalb des eigenen Bereichs (R-L05).</summary>
    public const string OtherDepartment = "(anderer Bereich)";

    /// <summary>Hinweis im Kopf, wenn Pfade verborgen sind.</summary>
    public const string MaskedNote = "Pfade nur für Orte Ihres Bereichs";

    /// <summary>Spalten der Tabelle (A4 quer).</summary>
    public static IReadOnlyList<PrintTableColumn> Columns { get; } =
    [
        new("Datum", 18),
        new("Zeit", 11),
        new("Art", 22),
        new("Ein", 17, PrintAlignment.Right),
        new("Aus", 17, PrintAlignment.Right),
        new("Saldo", 19, PrintAlignment.Right),
        new("Von", 0),
        new("Nach", 0),
        new("Auftrag", 26),
        new("Text", 0),
    ];

    /// <summary>Baut die Liste.</summary>
    public static async Task<Result<WarehouseListDocument>> BuildAsync(WarehouseListSources sources, WarehouseListRequest request, CancellationToken ct)
    {
        var filter = request.Filter;
        var from = filter.From ?? throw new ArgumentException("Datum von fehlt.", nameof(request));
        var to = filter.To ?? throw new ArgumentException("Datum bis fehlt.", nameof(request));
        var itemId = filter.ItemId ?? throw new ArgumentException("Artikel fehlt.", nameof(request));
        var settings = sources.Settings;

        // Zwei Zeilen kommen dazu: Saldovortrag und Total.
        var take = Math.Clamp(settings.MaxListRows - 2, 1, WarehouseJournalLoader.PageSize);
        var (movements, total) = await sources.Journal
            .SearchAsync(new StockMovementFilter(from, to, null, itemId, null, null, null, null), 0, take, ct)
            .ConfigureAwait(false);
        if (total > take)
        {
            return Result.Fail<WarehouseListDocument>(WarehouseErrors.ListTooManyRows(settings.MaxListRows));
        }

        DepartmentLocations? visible = null;
        if (!request.Scope.SeesAll && request.Scope.DepartmentId is { } own)
        {
            var tree = await sources.Trees.LoadAsync(ct).ConfigureAwait(false);
            visible = new DepartmentLocations(tree, own);
        }

        string PathOf(StorageLocationId? locationId, string path) =>
            visible is null || path.Length == 0 || visible.Contains(locationId, path) ? path : OtherDepartment;

        var current = await sources.Stock.ListOfItemAsync(itemId, ct).ConfigureAwait(false);
        var after = await sources.Journal.ListAfterAsync(from.AddDays(-1), [itemId], ct).ConfigureAwait(false);
        var opening = Opening(current, after);
        var lines = Lines(movements);

        var items = await WarehouseListLookups.ItemsAsync(sources.Items, [itemId], ct).ConfigureAwait(false);
        var item = items.GetValueOrDefault(itemId);
        var orders = await WarehouseListLookups.OrdersAsync(sources.Orders, lines.Select(line => line.Movement), ct).ConfigureAwait(false);

        var rows = new List<PrintTableRow>(lines.Count + 2)
        {
            new([WarehouseListFormat.Date(from.AddDays(-1)), string.Empty, "Saldovortrag", string.Empty, string.Empty, WarehouseListFormat.Quantity(opening)]),
        };
        var balance = opening;
        var inbound = 0m;
        var outbound = 0m;
        foreach (var line in lines)
        {
            balance += line.In - line.Out;
            inbound += line.In;
            outbound += line.Out;
            var movement = line.Movement;
            rows.Add(new PrintTableRow(
            [
                WarehouseListFormat.Date(movement.ValueDate),
                WarehouseListFormat.Time(movement.BookedAt, request.Zone),
                WarehouseListFormat.Kind(movement.Kind),
                line.In == 0m ? string.Empty : WarehouseListFormat.Quantity(line.In),
                line.Out == 0m ? string.Empty : WarehouseListFormat.Quantity(line.Out),
                WarehouseListFormat.Quantity(balance),
                PathOf(movement.FromLocationId, movement.FromPath),
                PathOf(movement.ToLocationId, movement.ToPath),
                orders.Of(movement.OrderId, movement.TaskId),
                movement.Text,
            ]));
        }

        rows.Add(new PrintTableRow(
            [$"Bestand {WarehouseListFormat.Date(to)}", string.Empty, "Total", WarehouseListFormat.Quantity(inbound), WarehouseListFormat.Quantity(outbound), WarehouseListFormat.Quantity(balance)],
            PrintRowStyle.Total));

        var head = new[]
        {
            $"Artikel: {WarehouseListFormat.Item(item)}",
            $"Zeitraum: {WarehouseListFormat.DateRange(from, to)}",
            "Bereich: alle",
            visible is null ? string.Empty : MaskedNote,
        };
        var document = WarehouseListLayout.Compose(Title, head, request.Printed, WarehouseListLayout.Landscape, [new PrintTable(Columns, rows)]);
        var suffix = $"{item?.Number ?? string.Empty} {WarehouseListFormat.FileRange(from, to)}";
        return Result.Ok(new WarehouseListDocument(document, WarehouseListFormat.FileName(Title, suffix)));
    }

    /// <summary>Anfangsbestand am Ende des Tages vor dem Zeitraum (R-L50), firmenweit; Umlagerungen neutral.</summary>
    /// <param name="current">Heutige Bestände des Artikels.</param>
    /// <param name="movementsAfter">Bewegungen des Artikels nach dem Stichtag.</param>
    public static decimal Opening(IReadOnlyList<StockBalance> current, IReadOnlyList<MovementDelta> movementsAfter)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(movementsAfter);
        return StockAtDate.Total(current.Sum(balance => balance.Quantity), movementsAfter);
    }

    /// <summary>
    /// Die Zeilen mit Ein- und Ausgang: Einlagerung Ein, Auslagerung Aus; eine Umlagerung steht in der
    /// Liste ohne Ein und Aus (Original: <c>decQty</c> nur Art 1, <c>decQtyOut</c> nur Art 2).
    /// </summary>
    public static IReadOnlyList<(StockMovement Movement, decimal In, decimal Out)> Lines(IEnumerable<StockMovement> movements)
    {
        ArgumentNullException.ThrowIfNull(movements);
        return movements
            .Select(movement => movement.Kind switch
            {
                StockMovementKind.Inbound => (movement, movement.Quantity, 0m),
                StockMovementKind.Outbound => (movement, 0m, movement.Quantity),
                _ => (movement, 0m, 0m),
            })
            .ToList();
    }
}
