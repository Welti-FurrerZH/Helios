using Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Corrections;

/// <summary>
/// Lesesicht der Korrektur (R-KL-40, R-KL-41): ohne Verfolgung. Die Suche verbindet Güter und Lagermiete-Zeilen über
/// <c>ix_customer_goods_rent_account_line</c>; die Zeilen findet sie über <c>(tenant_id, order_number)</c>,
/// <c>ix_rent_account_lines_department</c> bzw. die Güter des Kunden über <c>(tenant_id, customer_id, label_number)</c>.
/// Güter, Zeilen und Journal in Blöcken zu höchstens 200 Ids; das Journal über
/// <c>ix_customer_goods_journal_good_moved_at</c>, begrenzt.
/// </summary>
internal sealed class CorrectionReadStore(WarehouseDbContext context) : ICorrectionReadStore
{
    public async Task<CorrectionGoodsPage> SearchAsync(CorrectionGoodsFilter filter, int page, int pageSize, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = SearchQuery(context, filter);
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        if (total == 0)
        {
            return new CorrectionGoodsPage([], 0);
        }

        var skip = (Math.Max(1, page) - 1) * Math.Max(1, pageSize);
        var goods = await GoodsReadStore.PageQuery(query, skip, Math.Max(1, pageSize)).ToListAsync(ct).ConfigureAwait(false);
        return new CorrectionGoodsPage(goods, total);
    }

    public async Task<IReadOnlyList<CustomerGood>> ListGoodsAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<CustomerGood>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(ids.Where(id => !id.IsEmpty)))
        {
            result.AddRange(await GoodsQuery(context.Set<CustomerGood>(), chunk).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyList<CorrectionLine>> ListLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var result = new List<CorrectionLine>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(lineIds.Where(id => !id.IsEmpty)))
        {
            result.AddRange(await LinesQuery(context.Set<RentAccountLine>(), chunk).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyList<GoodsJournalEntry>> ListJournalAsync(IReadOnlyCollection<CustomerGoodId> goodIds, int maxRows, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(goodIds);
        var limit = Math.Max(1, maxRows);
        var result = new List<GoodsJournalEntry>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(goodIds.Where(id => !id.IsEmpty)))
        {
            var take = limit - result.Count;
            if (take <= 0)
            {
                break;
            }

            result.AddRange(await JournalQuery(context.Set<GoodsJournalEntry>(), chunk, take).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    /// <summary>
    /// R-KL-40: Güter mit Lagermiete-Zeile. Mit Auftrags-Nr.: Zeilen des nicht gelöschten Auftrags und Güter des Kunden
    /// ihres Kontos (der gewählte Kunde gilt dann nicht, wie im Original); Bereich und Sparte filtern die Zeilen.
    /// </summary>
    internal static IQueryable<CustomerGood> SearchQuery(WarehouseDbContext context, CorrectionGoodsFilter filter)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(filter);
        var goods = context.Set<CustomerGood>().AsNoTracking();
        var lines = context.Set<RentAccountLine>().AsNoTracking();
        if (filter.DepartmentId is { } departmentId)
        {
            lines = lines.Where(line => line.DepartmentId == departmentId);
        }

        if (filter.BranchId is { } branchId)
        {
            lines = lines.Where(line => line.BranchId == branchId);
        }

        if (filter.OrderNumber is { } orderNumber)
        {
            lines = lines.Where(line => line.OrderNumber == orderNumber && !line.IsOrderDeleted);
            return from good in goods
                   join line in lines on good.RentAccountLineId equals (RentAccountLineId?)line.Id
                   join account in context.Set<RentAccount>().AsNoTracking() on line.AccountId equals account.Id
                   where good.CustomerId == account.CustomerId
                   select good;
        }

        if (filter.CustomerId is { } customerId)
        {
            goods = goods.Where(good => good.CustomerId == customerId);
        }

        return from good in goods
               join line in lines on good.RentAccountLineId equals (RentAccountLineId?)line.Id
               select good;
    }

    /// <summary>Güter über den Primärschlüssel.</summary>
    internal static IQueryable<CustomerGood> GoodsQuery(IQueryable<CustomerGood> goods, CustomerGoodId[] ids) =>
        goods.AsNoTracking().Where(good => ids.Contains(good.Id));

    /// <summary>R-KL-41: Zeilen nicht gelöschter Aufträge über den Primärschlüssel.</summary>
    internal static IQueryable<CorrectionLine> LinesQuery(IQueryable<RentAccountLine> lines, RentAccountLineId[] ids) =>
        lines.AsNoTracking()
            .Where(line => ids.Contains(line.Id) && !line.IsOrderDeleted)
            .Select(line => new CorrectionLine(
                line.Id,
                line.OrderId,
                line.ItemId,
                line.OrderNumber,
                line.OrderDate,
                line.DossierNumber,
                line.Quantity,
                line.ReturnedQuantity));

    /// <summary>Journal der Güter, je Gut neueste zuerst, begrenzt.</summary>
    internal static IQueryable<GoodsJournalEntry> JournalQuery(IQueryable<GoodsJournalEntry> journal, CustomerGoodId[] ids, int take) =>
        journal.AsNoTracking()
            .Where(entry => ids.Contains(entry.GoodId))
            .OrderBy(entry => entry.GoodId)
            .ThenByDescending(entry => entry.MovedAt)
            .ThenByDescending(entry => entry.Id)
            .Take(take);
}
