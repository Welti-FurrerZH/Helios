using System.Globalization;
using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Storage;

/// <summary>
/// Umsetzung von <see cref="ICustomerStorageReadStore"/> über <see cref="WarehouseDbContext"/>: ohne Verfolgung, mit den
/// Filtern des Modells (Mandant, nicht gelöscht).
/// </summary>
/// <remarks>
/// Indizes: Zeilen des Auftrags über (tenant_id, order_id) von <c>rent_account_lines</c>, verknüpfte Positionen über
/// (tenant_id, order_id) von <c>customer_storage_positions</c>, Güter der Zeilen über
/// <c>ix_customer_goods_rent_account_line</c>, Journal der Zeilen über (line_id, value_date), Güterjournal über
/// <c>ix_customer_goods_journal_good_moved_at</c>, Auswahl über (tenant_id, customer_id, label_number), Objekt-Nr. über
/// (tenant_id, unique_number), Lagerliste über den gefilterten Index (tenant_id, account_id) where
/// <c>quantity &lt;&gt; returned_quantity</c> bzw. <c>ix_rent_account_lines_department</c>. Die Suche über den
/// Eigentümer (Teilwort) braucht einen Trigramm-Index (Bericht KS). Jede Abfrage ist begrenzt: Seiten, Blöcke zu 200 Ids,
/// <see cref="RowLimit"/> oder das übergebene <c>limit</c>.
/// </remarks>
internal sealed class StorageReadStore(WarehouseDbContext context) : ICustomerStorageReadStore
{
    /// <summary>Obergrenze der Zeilen je Abfrage (Schutz).</summary>
    public const int RowLimit = CustomerStorageModelBuilding.MaxRowsPerQuery;

    private IQueryable<RentAccountLine> Lines => context.Set<RentAccountLine>().AsNoTracking();

    private IQueryable<RentAccount> Accounts => context.Set<RentAccount>().AsNoTracking();

    private IQueryable<RentJournalEntry> RentEntries => context.Set<RentJournalEntry>().AsNoTracking();

    private IQueryable<CustomerGood> Goods => context.Set<CustomerGood>().AsNoTracking();

    private IQueryable<GoodsJournalEntry> GoodsEntries => context.Set<GoodsJournalEntry>().AsNoTracking();

    private IQueryable<CustomerStoragePosition> Links => context.Set<CustomerStoragePosition>().AsNoTracking();

    public async Task<IReadOnlyList<StorageLineView>> ListOrderLinesAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var rows = await OrderLinesQuery(orderId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new StorageLineView(row.Line, row.CustomerId)).ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListLinkedPositionIdsAsync(Guid orderId, CancellationToken cancellationToken) =>
        await LinkedPositionsQuery(orderId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<CustomerGood>> ListGoodsOfLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var result = new List<CustomerGood>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(lineIds))
        {
            result.AddRange(await GoodsOfLinesQuery(chunk).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        return result
            .DistinctBy(good => good.Id)
            .OrderBy(good => good.LabelNumber ?? int.MaxValue)
            .ThenBy(good => good.UniqueNumber)
            .ToList();
    }

    public async Task<StoragePage<RentJournalEntry>> ListRentJournalPageAsync(
        IReadOnlyCollection<RentAccountLineId> lineIds,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        if (lineIds.Count == 0)
        {
            return new StoragePage<RentJournalEntry>([], 0);
        }

        var total = await RentJournalQuery(lineIds).CountAsync(cancellationToken).ConfigureAwait(false);
        var items = total == 0
            ? []
            : await RentJournalPageQuery(lineIds, page, pageSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new StoragePage<RentJournalEntry>(items, total);
    }

    public async Task<IReadOnlyList<RentJournalEntry>> ListRentJournalAsync(IReadOnlyCollection<RentAccountLineId> lineIds, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        return lineIds.Count == 0
            ? []
            : await RentJournalAllQuery(lineIds, limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<StoragePage<StorageGoodsJournalRow>> ListGoodsJournalPageAsync(
        IReadOnlyCollection<RentAccountLineId> lineIds,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        if (lineIds.Count == 0)
        {
            return new StoragePage<StorageGoodsJournalRow>([], 0);
        }

        var total = await GoodsJournalQuery(lineIds).CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = total == 0
            ? []
            : await GoodsJournalPageQuery(lineIds, page, pageSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new StoragePage<StorageGoodsJournalRow>(
            rows.Select(row => new StorageGoodsJournalRow(row.Entry, row.Description, row.UniqueNumber, row.LabelNumber)).ToList(),
            total);
    }

    public async Task<IReadOnlyList<GoodsJournalEntry>> ListGoodsJournalAsync(IReadOnlyCollection<CustomerGoodId> goodIds, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(goodIds);
        var result = new List<GoodsJournalEntry>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(goodIds))
        {
            result.AddRange(await GoodsJournalOfGoodsQuery(chunk, limit - result.Count + 1).ToListAsync(cancellationToken).ConfigureAwait(false));
            if (result.Count > limit)
            {
                break;
            }
        }

        return result;
    }

    public async Task<StoragePage<CustomerGood>> ListSelectableGoodsPageAsync(
        Guid customerId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var total = await SelectableQuery(customerId, search).CountAsync(cancellationToken).ConfigureAwait(false);
        var items = total == 0
            ? []
            : await SelectablePageQuery(customerId, search, page, pageSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new StoragePage<CustomerGood>(items, total);
    }

    public async Task<IReadOnlyList<Guid>> FindOrderIdsByGoodsAsync(string? owner, int? goodNumber, int limit, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(owner) && goodNumber is null)
        {
            return [];
        }

        return await OrderIdsByGoodsQuery(owner, goodNumber, limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StorageLineView>> ListBalanceLinesAsync(Guid? departmentId, int limit, CancellationToken cancellationToken)
    {
        var rows = await BalanceLinesQuery(departmentId, limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(row => new StorageLineView(row.Line, row.CustomerId)).ToList();
    }

    public async Task<IReadOnlyList<StoredGoodPlace>> ListStoredPlacesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var result = new List<StoredGoodPlace>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(lineIds))
        {
            var rows = await StoredPlacesQuery(chunk).ToListAsync(cancellationToken).ConfigureAwait(false);
            result.AddRange(rows
                .Where(row => row.LineId is not null && row.LocationId is not null)
                .Select(row => new StoredGoodPlace(row.LineId!.Value, row.LocationId!.Value, row.LabelNumber, row.UniqueNumber)));
        }

        return result;
    }

    // ---- Abfragen (auch für die Prüfung der erzeugten Anweisung ohne Datenbank) -------------------------------------

    /// <summary>Lagermiete-Zeilen (Art 2) des Auftrags über (tenant_id, order_id), nach Etappe, Eingang und Id.</summary>
    internal IQueryable<StorageLineRow> OrderLinesQuery(Guid orderId) =>
        (from line in Lines
         where line.OrderId == orderId
         join account in Accounts on line.AccountId equals account.Id
         where account.Kind == RentAccountKind.CustomerStorage
         orderby line.TaskNumber, line.EnteredAt, line.Id
         select new StorageLineRow { Line = line, CustomerId = account.CustomerId })
        .Take(RowLimit);

    /// <summary>Verknüpfte Positionen des Auftrags über (tenant_id, order_id).</summary>
    internal IQueryable<Guid> LinkedPositionsQuery(Guid orderId) =>
        Links.Where(link => link.OrderId == orderId).Select(link => link.PositionId).Take(RowLimit);

    /// <summary>Güter der Zeilen über <c>ix_customer_goods_rent_account_line</c>.</summary>
    internal IQueryable<CustomerGood> GoodsOfLinesQuery(IReadOnlyCollection<RentAccountLineId> lineIds)
    {
        var wanted = Nullable(lineIds);
        return Goods
            .Where(good => wanted.Contains(good.RentAccountLineId))
            .OrderBy(good => good.LabelNumber)
            .ThenBy(good => good.UniqueNumber)
            .ThenBy(good => good.Id)
            .Take(RowLimit);
    }

    /// <summary>Journal der Zeilen über (line_id, value_date).</summary>
    internal IQueryable<RentJournalEntry> RentJournalQuery(IReadOnlyCollection<RentAccountLineId> lineIds)
    {
        var wanted = lineIds.Distinct().ToList();
        return RentEntries.Where(entry => wanted.Contains(entry.LineId));
    }

    /// <summary>Eine Seite des Journals, nach Valuta und Zeitpunkt absteigend.</summary>
    internal IQueryable<RentJournalEntry> RentJournalPageQuery(IReadOnlyCollection<RentAccountLineId> lineIds, int page, int pageSize) =>
        RentJournalQuery(lineIds)
            .OrderByDescending(entry => entry.ValueDate)
            .ThenByDescending(entry => entry.MovedAt)
            .ThenBy(entry => entry.Id)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize);

    /// <summary>Das ganze Journal (Druck), nach Valuta und Zeitpunkt.</summary>
    internal IQueryable<RentJournalEntry> RentJournalAllQuery(IReadOnlyCollection<RentAccountLineId> lineIds, int limit) =>
        RentJournalQuery(lineIds)
            .OrderBy(entry => entry.ValueDate)
            .ThenBy(entry => entry.MovedAt)
            .ThenBy(entry => entry.Id)
            .Take(Math.Max(1, limit));

    /// <summary>A-KL-14: Journalzeilen der Güter, die diesen Zeilen zugeordnet sind.</summary>
    internal IQueryable<GoodsJournalRowData> GoodsJournalQuery(IReadOnlyCollection<RentAccountLineId> lineIds)
    {
        var wanted = Nullable(lineIds);
        return from entry in GoodsEntries
               join good in Goods on entry.GoodId equals good.Id
               where wanted.Contains(good.RentAccountLineId)
               select new GoodsJournalRowData
               {
                   Entry = entry,
                   Description = good.Description,
                   UniqueNumber = good.UniqueNumber,
                   LabelNumber = good.LabelNumber,
               };
    }

    /// <summary>Eine Seite des Güterjournals nach Etiketten-Nr. (ohne Nummer am Schluss), Nr. und Zeitpunkt absteigend.</summary>
    internal IQueryable<GoodsJournalRowData> GoodsJournalPageQuery(IReadOnlyCollection<RentAccountLineId> lineIds, int page, int pageSize) =>
        GoodsJournalQuery(lineIds)
            .OrderBy(row => row.LabelNumber)
            .ThenBy(row => row.UniqueNumber)
            .ThenByDescending(row => row.Entry.MovedAt)
            .ThenBy(row => row.Entry.Id)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize);

    /// <summary>Journal der Güter (Druck, Stichtag) über <c>ix_customer_goods_journal_good_moved_at</c>.</summary>
    internal IQueryable<GoodsJournalEntry> GoodsJournalOfGoodsQuery(IReadOnlyCollection<CustomerGoodId> goodIds, int limit)
    {
        var wanted = goodIds.Distinct().ToList();
        return GoodsEntries
            .Where(entry => wanted.Contains(entry.GoodId))
            .OrderBy(entry => entry.GoodId)
            .ThenBy(entry => entry.MovedAt)
            .ThenBy(entry => entry.Id)
            .Take(Math.Max(1, limit));
    }

    /// <summary>
    /// R-KL-20 über (tenant_id, customer_id, label_number): Güter des Kunden ohne Lagerort mit Menge grösser als 0;
    /// der Suchtext trifft Beschreibung und Eigentümer als Teilwort (ohne Gross/Klein, als Parameter) und als Zahl die
    /// Etiketten-Nr. oder die Nr.
    /// </summary>
    internal IQueryable<CustomerGood> SelectableQuery(Guid customerId, string? search)
    {
        var query = Goods.Where(good => good.CustomerId == customerId && good.LocationId == null && good.Quantity > 0m);
        var term = (search ?? string.Empty).Trim();
        if (term.Length == 0)
        {
            return query;
        }

        var pattern = "%" + EscapeLike(term) + "%";
        if (int.TryParse(term, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return query.Where(good =>
                good.LabelNumber == number
                || good.UniqueNumber == number
                || EF.Functions.ILike(good.Description, pattern, "\\")
                || EF.Functions.ILike(good.Owner, pattern, "\\"));
        }

        return query.Where(good => EF.Functions.ILike(good.Description, pattern, "\\") || EF.Functions.ILike(good.Owner, pattern, "\\"));
    }

    /// <summary>Eine Seite der Auswahl nach Etiketten-Nr. (ohne Nummer am Schluss) und Nr.</summary>
    internal IQueryable<CustomerGood> SelectablePageQuery(Guid customerId, string? search, int page, int pageSize) =>
        SelectableQuery(customerId, search)
            .OrderBy(good => good.LabelNumber)
            .ThenBy(good => good.UniqueNumber)
            .ThenBy(good => good.Id)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize);

    /// <summary>
    /// 5.1 (b): Aufträge der Lagermiete-Zeilen (Art 2), denen ein Gut mit dem Eigentümer (Teilwort, als Parameter;
    /// berichtigt F-KL-19) und der Nr. (über (tenant_id, unique_number)) zugeordnet ist; wie das Original über die Zeile
    /// des Guts (<c>usp_ORDE_GetOrderListWarehouse.sql:149-151</c>).
    /// </summary>
    internal IQueryable<Guid> OrderIdsByGoodsQuery(string? owner, int? goodNumber, int limit)
    {
        var goods = Goods.Where(good => good.RentAccountLineId != null);
        var term = (owner ?? string.Empty).Trim();
        if (term.Length > 0)
        {
            var pattern = "%" + EscapeLike(term) + "%";
            goods = goods.Where(good => EF.Functions.ILike(good.Owner, pattern, "\\"));
        }

        if (goodNumber is { } number)
        {
            goods = goods.Where(good => good.UniqueNumber == number);
        }

        return (from line in Lines
                join account in Accounts on line.AccountId equals account.Id
                where account.Kind == RentAccountKind.CustomerStorage
                      && goods.Any(good => good.RentAccountLineId == line.Id)
                select line.OrderId)
            .Distinct()
            .OrderBy(orderId => orderId)
            .Take(Math.Max(1, limit));
    }

    /// <summary>
    /// Liste 12: Zeilen (Art 2) mit Saldo ungleich 0, auch geschlossene; die Bedingung steht wörtlich wie im gefilterten
    /// Index; Bereich des Auftrags über <c>ix_rent_account_lines_department</c>.
    /// </summary>
    internal IQueryable<StorageLineRow> BalanceLinesQuery(Guid? departmentId, int limit)
    {
        var lines = Lines.Where(line => line.Quantity != line.ReturnedQuantity);
        if (departmentId is { } department)
        {
            lines = lines.Where(line => line.DepartmentId == department);
        }

        return (from line in lines
                join account in Accounts on line.AccountId equals account.Id
                where account.Kind == RentAccountKind.CustomerStorage
                orderby line.DepartmentId, line.OrderNumber, line.TaskNumber, line.Id
                select new StorageLineRow { Line = line, CustomerId = account.CustomerId })
            .Take(Math.Max(1, limit));
    }

    /// <summary>Liste 12: Orte der Güter an Lager der Zeilen.</summary>
    internal IQueryable<StoredPlaceRow> StoredPlacesQuery(IReadOnlyCollection<RentAccountLineId> lineIds)
    {
        var wanted = Nullable(lineIds);
        return Goods
            .Where(good => wanted.Contains(good.RentAccountLineId) && good.LocationId != null)
            .OrderBy(good => good.LabelNumber)
            .ThenBy(good => good.UniqueNumber)
            .Select(good => new StoredPlaceRow
            {
                LineId = good.RentAccountLineId,
                LocationId = good.LocationId,
                LabelNumber = good.LabelNumber,
                UniqueNumber = good.UniqueNumber,
            })
            .Take(RowLimit);
    }

    /// <summary>Platzhalter von LIKE als Zeichen (Escape «\»).</summary>
    internal static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private static List<RentAccountLineId?> Nullable(IEnumerable<RentAccountLineId> lineIds) =>
        lineIds.Distinct().Select(id => (RentAccountLineId?)id).ToList();

    /// <summary>Zeile mit dem Kunden ihres Kontos.</summary>
    internal sealed class StorageLineRow
    {
        public required RentAccountLine Line { get; init; }

        public required Guid CustomerId { get; init; }
    }

    /// <summary>Journalzeile mit den Angaben ihres Guts (Klasse mit Eigenschaften, damit EF danach sortieren kann).</summary>
    internal sealed class GoodsJournalRowData
    {
        public required GoodsJournalEntry Entry { get; init; }

        public required string Description { get; init; }

        public required int UniqueNumber { get; init; }

        public required int? LabelNumber { get; init; }
    }

    /// <summary>Ort eines Guts an Lager.</summary>
    internal sealed class StoredPlaceRow
    {
        public required RentAccountLineId? LineId { get; init; }

        public required StorageLocationId? LocationId { get; init; }

        public required int? LabelNumber { get; init; }

        public required int UniqueNumber { get; init; }
    }
}
