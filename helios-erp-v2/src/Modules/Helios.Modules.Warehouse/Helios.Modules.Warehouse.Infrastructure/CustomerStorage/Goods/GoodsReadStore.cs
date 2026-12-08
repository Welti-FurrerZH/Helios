using System.Globalization;
using Helios.Modules.Warehouse.Application.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Goods;

/// <summary>
/// Lesesicht der Maske «Güter» (R-KL-34, 5.8): ohne Verfolgung, je Kunde über den Index
/// <c>(tenant_id, customer_id, label_number)</c>, geblättert bzw. begrenzt; die Aufträge der Lagermiete-Zeilen über
/// den Primärschlüssel in Blöcken zu höchstens 200 Ids. Die Textsuche (Beschreibung, Eigentümer) wirkt innerhalb des
/// Kunden; für sie gibt es keinen eigenen Index (Trigramm-Index als SQL von Hand, siehe Bericht).
/// </summary>
internal sealed class GoodsReadStore(WarehouseDbContext context) : IGoodsReadStore
{
    public async Task<CustomerGoodsPage> SearchAsync(Guid customerId, string? search, int page, int pageSize, CancellationToken ct = default)
    {
        var query = SearchQuery(context.Set<CustomerGood>(), customerId, search);
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        if (total == 0)
        {
            return new CustomerGoodsPage([], 0);
        }

        var skip = (Math.Max(1, page) - 1) * Math.Max(1, pageSize);
        var goods = await PageQuery(query, skip, Math.Max(1, pageSize)).ToListAsync(ct).ConfigureAwait(false);
        return new CustomerGoodsPage(goods, total);
    }

    public async Task<CustomerGood?> FindAsync(CustomerGoodId id, CancellationToken ct = default) =>
        await context.Set<CustomerGood>()
            .AsNoTracking()
            .FirstOrDefaultAsync(good => good.Id == id, ct)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<CustomerGood>> ListByIdsAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<CustomerGood>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(ids.Where(id => !id.IsEmpty)))
        {
            result.AddRange(await ByIdsQuery(context.Set<CustomerGood>(), chunk).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyList<CustomerGood>> ListForPrintAsync(Guid customerId, int maxRows, CancellationToken ct = default) =>
        await PrintQuery(context.Set<CustomerGood>(), customerId, maxRows).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<RentAccountLineId, GoodsLineOrder>> OrdersOfLinesAsync(
        IReadOnlyCollection<RentAccountLineId> lineIds,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var result = new Dictionary<RentAccountLineId, GoodsLineOrder>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(lineIds.Where(id => !id.IsEmpty)))
        {
            var rows = await LineOrdersQuery(context.Set<RentAccountLine>(), chunk).ToListAsync(ct).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result[row.Id] = new GoodsLineOrder(row.OrderId, row.OrderNumber);
            }
        }

        return result;
    }

    /// <summary>
    /// R-KL-34: Güter des Kunden; eine ganze Zahl trifft Etiketten-Nr. und Nr. genau, jeder Text Beschreibung und
    /// Eigentümer als Teiltext (ILIKE mit maskierten Platzhaltern, als Parameter).
    /// </summary>
    internal static IQueryable<CustomerGood> SearchQuery(IQueryable<CustomerGood> goods, Guid customerId, string? search)
    {
        var query = goods.AsNoTracking().Where(good => good.CustomerId == customerId);
        var term = (search ?? string.Empty).Trim();
        if (term.Length == 0)
        {
            return query;
        }

        var pattern = "%" + StorageLocationRepository.EscapeLike(term) + "%";
        if (int.TryParse(term, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return query.Where(good =>
                good.LabelNumber == number
                || good.UniqueNumber == number
                || EF.Functions.ILike(good.Description, pattern, "\\")
                || EF.Functions.ILike(good.Owner, pattern, "\\"));
        }

        return query.Where(good =>
            EF.Functions.ILike(good.Description, pattern, "\\")
            || EF.Functions.ILike(good.Owner, pattern, "\\"));
    }

    /// <summary>Sortiert nach Etiketten-Nr. (PostgreSQL: leere zuletzt), Nr. und Id (stabil beim Blättern).</summary>
    internal static IOrderedQueryable<CustomerGood> Ordered(IQueryable<CustomerGood> goods) =>
        goods.OrderBy(good => good.LabelNumber).ThenBy(good => good.UniqueNumber).ThenBy(good => good.Id);

    /// <summary>Eine Seite.</summary>
    internal static IQueryable<CustomerGood> PageQuery(IQueryable<CustomerGood> query, int skip, int take) =>
        Ordered(query).Skip(skip).Take(take);

    /// <summary>Güter nach Id über den Primärschlüssel.</summary>
    internal static IQueryable<CustomerGood> ByIdsQuery(IQueryable<CustomerGood> goods, CustomerGoodId[] ids) =>
        goods.AsNoTracking().Where(good => ids.Contains(good.Id));

    /// <summary>Güterliste: Güter des Kunden in der Reihenfolge der Liste, begrenzt.</summary>
    internal static IQueryable<CustomerGood> PrintQuery(IQueryable<CustomerGood> goods, Guid customerId, int maxRows) =>
        Ordered(goods.AsNoTracking().Where(good => good.CustomerId == customerId)).Take(Math.Max(1, maxRows));

    /// <summary>Auftrag der Zeilen über den Primärschlüssel.</summary>
    internal static IQueryable<LineOrderRow> LineOrdersQuery(IQueryable<RentAccountLine> lines, RentAccountLineId[] ids) =>
        lines.AsNoTracking()
            .Where(line => ids.Contains(line.Id))
            .Select(line => new LineOrderRow(line.Id, line.OrderId, line.OrderNumber));

    /// <summary>Zeile, Auftrag und Auftrags-Nr.</summary>
    internal sealed record LineOrderRow(RentAccountLineId Id, Guid OrderId, int OrderNumber);
}
