using System.Linq.Expressions;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Serials;

/// <summary>
/// Leser der Angleichung an den Bestand (WR-97, C-097): ohne Verfolgung, je Aufruf höchstens
/// <see cref="WmsSerialSupport.ChunkSize"/> Ids bzw. Zellen. Indizes: <c>wms_items</c> Primärschlüssel,
/// <c>stock_balances (tenant_id, item_id)</c>, <c>serial_numbers (tenant_id, item_id)</c> und
/// <c>serial_number_journal (serial_number_id, created_at)</c>.
/// </summary>
/// <remarks>
/// Nachprüfung WN, offen 2: Die Abfragen filtern genau die Zellen (je Kundenartikel seine Fächer), nicht das Kreuzprodukt
/// «Artikel in (…) und Fach in (…)». Erst danach begrenzt <c>LIMIT</c>, die Kürzung ist an der Zahl der Zeilen sicher
/// erkennbar.
/// </remarks>
internal sealed class WmsSerialAlignReader(WarehouseDbContext context) : IWmsSerialAlignReader
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<SerialItemFact>> GetItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var ids = Checked(itemIds.Where(id => id != Guid.Empty).Distinct().ToList()).Select(WmsItemId.From).ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var rows = await Items(context, ids).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new SerialItemFact(row.Id.Value, row.ClientId.Value, row.Number, row.Name, row.HasSerialNumbers)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StockFact>> ListStockAsync(IReadOnlyCollection<SerialAlignCell> cells, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var wanted = Checked(cells.Distinct().ToList());
        if (wanted.Count == 0)
        {
            return [];
        }

        var balances = await Balances(context, wanted).ToListAsync(cancellationToken).ConfigureAwait(false);
        return balances
            .GroupBy(balance => new SerialAlignCell(balance.ItemId, balance.LocationId.Value))
            .Select(group => new StockFact(group.Key.ItemId, group.Key.LocationId, group.Sum(balance => balance.Quantity)))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SerialCountFact>> CountInStockAsync(IReadOnlyCollection<SerialAlignCell> cells, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var wanted = Checked(cells.Distinct().ToList());
        if (wanted.Count == 0)
        {
            return [];
        }

        var rows = await InStockCounts(context, wanted).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new SerialCountFact(row.ItemId, row.LocationId!.Value.Value, row.Count)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SerialAlignCandidate>> ListInStockAsync(IReadOnlyCollection<SerialAlignCell> cells, int maxRows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var wanted = Checked(cells.Distinct().ToList());
        if (wanted.Count == 0)
        {
            return [];
        }

        var serials = await InStock(context, wanted, Math.Max(maxRows, 0) + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        var last = new Dictionary<SerialNumberId, DateTimeOffset>();
        foreach (var chunk in serials.Select(serial => serial.Id).Chunk(WmsSerialSupport.ChunkSize))
        {
            foreach (var row in await LastMovements(context, chunk).ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                last[row.SerialNumberId] = row.LastAt;
            }
        }

        return serials
            .Select(serial => new SerialAlignCandidate(
                serial.Id.Value,
                serial.Number,
                serial.ItemId,
                serial.LocationId!.Value.Value,
                last.TryGetValue(serial.Id, out var at) ? at : null))
            .ToList();
    }

    /// <summary>Kundenartikel unter den Ids (Primärschlüssel).</summary>
    internal static IQueryable<WmsAlignItemRow> Items(WarehouseDbContext context, IReadOnlyCollection<WmsItemId> ids) =>
        context.Set<WmsItem>()
            .AsNoTracking()
            .Where(item => ids.Contains(item.Id))
            .Select(item => new WmsAlignItemRow(item.Id, item.ClientId, item.Number, item.Name, item.HasSerialNumbers));

    /// <summary>Bestände genau der Zellen; Index <c>stock_balances (tenant_id, item_id)</c>.</summary>
    internal static IQueryable<StockBalance> Balances(WarehouseDbContext context, IReadOnlyCollection<SerialAlignCell> cells)
    {
        var itemIds = cells.Select(cell => cell.ItemId).Distinct().ToList();
        return context.Set<StockBalance>()
            .AsNoTracking()
            .Where(balance => itemIds.Contains(balance.ItemId))
            .Where(BalanceInCells(cells));
    }

    /// <summary>
    /// Seriennummern an Lager genau der Zellen wie in der Abweichungsliste (Herkunft WMS, Art Seriennummer, Zustand 1
    /// oder 2, mit Fach); Index <c>serial_numbers (tenant_id, item_id)</c>, begrenzt.
    /// </summary>
    internal static IQueryable<SerialNumber> InStock(WarehouseDbContext context, IReadOnlyCollection<SerialAlignCell> cells, int take) =>
        InStockOf(context, cells)
            .OrderBy(serial => serial.Id)
            .Take(take);

    /// <summary>
    /// Zahl der Seriennummern an Lager genau der Zellen (gleicher Filter wie <see cref="InStock"/>), gruppiert in der
    /// Datenbank: höchstens eine Zeile je Zelle.
    /// </summary>
    internal static IQueryable<WmsSerialCountRow> InStockCounts(WarehouseDbContext context, IReadOnlyCollection<SerialAlignCell> cells) =>
        InStockOf(context, cells)
            .GroupBy(serial => new { serial.ItemId, serial.LocationId })
            .Select(group => new WmsSerialCountRow(group.Key.ItemId, group.Key.LocationId, group.Count()));

    /// <summary>Jüngste Journalzeile je Seriennummer; Index <c>serial_number_journal (serial_number_id, created_at)</c>.</summary>
    internal static IQueryable<WmsAlignLastMovementRow> LastMovements(WarehouseDbContext context, IReadOnlyCollection<SerialNumberId> serialIds) =>
        context.Set<SerialJournalEntry>()
            .AsNoTracking()
            .Where(entry => serialIds.Contains(entry.SerialNumberId))
            .GroupBy(entry => entry.SerialNumberId)
            .Select(group => new WmsAlignLastMovementRow(group.Key, group.Max(entry => entry.CreatedAt)));

    /// <summary>
    /// Bedingung «Seriennummer in einer der Zellen»: je Kundenartikel
    /// <c>item_id = @artikel AND location_id = ANY (@fächer)</c>, verknüpft mit <c>OR</c>.
    /// </summary>
    internal static Expression<Func<SerialNumber, bool>> SerialInCells(IReadOnlyCollection<SerialAlignCell> cells) =>
        AnyCell<SerialNumber>(cells, (item, bins) =>
        {
            var locations = bins.Select(id => (StorageLocationId?)StorageLocationId.From(id)).ToList();
            return serial => serial.ItemId == item && locations.Contains(serial.LocationId);
        });

    /// <summary>Bedingung «Bestand in einer der Zellen», gebaut wie <see cref="SerialInCells"/>.</summary>
    internal static Expression<Func<StockBalance, bool>> BalanceInCells(IReadOnlyCollection<SerialAlignCell> cells) =>
        AnyCell<StockBalance>(cells, (item, bins) =>
        {
            var locations = bins.Select(id => StorageLocationId.From(id)).ToList();
            return balance => balance.ItemId == item && locations.Contains(balance.LocationId);
        });

    private static IQueryable<SerialNumber> InStockOf(WarehouseDbContext context, IReadOnlyCollection<SerialAlignCell> cells)
    {
        var itemIds = cells.Select(cell => cell.ItemId).Distinct().ToList();
        return context.Set<SerialNumber>()
            .AsNoTracking()
            .Where(serial => itemIds.Contains(serial.ItemId)
                && serial.Origin == DataOrigin.Wms
                && serial.Kind == SerialKind.Serial
                && (serial.State == SerialState.InStock || serial.State == SerialState.InStockReturned)
                && serial.LocationId != null)
            .Where(SerialInCells(cells));
    }

    /// <summary>
    /// Verknüpft je Kundenartikel eine Bedingung mit <c>OR</c>, als ausgeglichener Baum (Tiefe höchstens log2 der Zahl
    /// der Artikel). Die Werte stehen in den Bedingungen als eingefangene Variablen und werden so zu Parametern der Abfrage.
    /// </summary>
    private static Expression<Func<T, bool>> AnyCell<T>(IReadOnlyCollection<SerialAlignCell> cells, Func<Guid, List<Guid>, Expression<Func<T, bool>>> term)
    {
        var parameter = Expression.Parameter(typeof(T), "row");
        var bodies = cells
            .GroupBy(cell => cell.ItemId)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var lambda = term(group.Key, group.Select(cell => cell.LocationId).Distinct().Order().ToList());
                return new ParameterSwap(lambda.Parameters[0], parameter).Visit(lambda.Body);
            })
            .ToList();
        return bodies.Count == 0
            ? Expression.Lambda<Func<T, bool>>(Expression.Constant(false), parameter)
            : Expression.Lambda<Func<T, bool>>(Balanced(bodies, 0, bodies.Count), parameter);
    }

    private static Expression Balanced(List<Expression> bodies, int start, int end)
    {
        if (end - start == 1)
        {
            return bodies[start];
        }

        var middle = start + ((end - start) / 2);
        return Expression.OrElse(Balanced(bodies, start, middle), Balanced(bodies, middle, end));
    }

    private static List<T> Checked<T>(List<T> values) =>
        values.Count <= WmsSerialSupport.ChunkSize
            ? values
            : throw new ArgumentOutOfRangeException(nameof(values), values.Count, $"Höchstens {WmsSerialSupport.ChunkSize} je Aufruf.");

    /// <summary>Ersetzt den Parameter einer Bedingung durch den gemeinsamen.</summary>
    private sealed class ParameterSwap(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}

/// <summary>Ein Kundenartikel der Angleichung.</summary>
internal sealed record WmsAlignItemRow(WmsItemId Id, WmsClientId ClientId, string Number, string Name, bool HasSerialNumbers);

/// <summary>Letzte Bewegung einer Seriennummer.</summary>
internal sealed record WmsAlignLastMovementRow(SerialNumberId SerialNumberId, DateTimeOffset LastAt);
