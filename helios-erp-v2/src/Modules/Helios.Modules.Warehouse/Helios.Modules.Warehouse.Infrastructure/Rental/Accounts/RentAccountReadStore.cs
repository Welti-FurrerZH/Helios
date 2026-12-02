using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Accounts;

/// <summary>
/// Umsetzung von <see cref="IRentAccountReadStore"/> über <see cref="WarehouseDbContext"/>: ohne Verfolgung, mit den
/// Filtern des Modells (Mandant, nicht gelöscht).
/// </summary>
/// <remarks>
/// Indizes (Entwurf «Mietkonto» 3.6): Suche nach Kunde über <c>ux_rent_accounts_customer_kind</c> und
/// (account_id, tenant_id), nach Auftr.-Nr. über (tenant, order_number), nach Dossier über (tenant, dossier_number),
/// nach Artikel über (tenant, item_id), offene Konti über den gefilterten Index (tenant, account_id) where
/// <c>quantity &lt;&gt; returned_quantity</c> (die Bedingung steht wörtlich in der Abfrage). Laden über
/// (tenant, order_id), Journal über (line_id, value_date). Die Suche nur nach Bereich braucht einen neuen Index
/// (Bericht MM). Jede Abfrage ist begrenzt: die Suche durch die Seite, die übrigen durch Blöcke zu 200 Ids und
/// <see cref="RowLimit"/>.
/// </remarks>
internal sealed class RentAccountReadStore(WarehouseDbContext context) : IRentAccountReadStore
{
    /// <summary>Obergrenze der Zeilen je Block (Schutz; heute 75'000 Positionen insgesamt).</summary>
    public const int RowLimit = 100_000;

    private IQueryable<RentAccountLine> Lines => context.Set<RentAccountLine>().AsNoTracking();

    private IQueryable<RentJournalEntry> Entries => context.Set<RentJournalEntry>().AsNoTracking();

    private IQueryable<RentAccount> Accounts => context.Set<RentAccount>().AsNoTracking();

    public async Task<RentSearchPage> SearchAsync(RentSearchFilter filter, int page, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var size = Math.Clamp(pageSize, 1, SearchRentAccounts.MaxPageSize);
        var number = Math.Max(1, page);
        var total = await SearchGroupsQuery(filter).CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0)
        {
            return new RentSearchPage([], 0, 0m);
        }

        var balance = await SearchBalanceQuery(filter).SumAsync(line => line.Quantity - line.ReturnedQuantity, cancellationToken).ConfigureAwait(false);
        var rows = await SearchPageQuery(filter, number, size).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new RentSearchPage(
            rows.Select(row => new RentSearchRow(
                    row.AccountId.Value,
                    row.CustomerId,
                    row.OrderId,
                    row.OrderNumber,
                    row.OrderDate,
                    row.DossierNumber,
                    row.ItemId,
                    row.Quantity,
                    row.ReturnedQuantity))
                .ToList(),
            total,
            balance);
    }

    public async Task<IReadOnlyList<RentLineView>> ListLinesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        var result = new List<RentLineView>();
        foreach (var chunk in RentIntegrationSupport.Chunks(orderIds))
        {
            var rows = await LinesQuery(chunk).ToListAsync(cancellationToken).ConfigureAwait(false);
            result.AddRange(rows.Select(row => new RentLineView(row.Line, row.CustomerId)));
        }

        return result;
    }

    public async Task<RentLineView?> FindLineAsync(Guid lineId, CancellationToken cancellationToken)
    {
        var row = await LineQuery(RentAccountLineId.From(lineId)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row is null ? null : new RentLineView(row.Line, row.CustomerId);
    }

    public async Task<IReadOnlyList<RentJournalEntry>> ListJournalAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lineIds);
        var result = new List<RentJournalEntry>();
        foreach (var chunk in RentIntegrationSupport.Chunks(lineIds))
        {
            result.AddRange(await JournalQuery([.. chunk.Select(RentAccountLineId.From)]).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        return result;
    }

    /// <summary>
    /// R-20 bis R-23: Positionen von Konten der Art «Miete», nicht gelöschter Aufträge, Artikel der Art 3 oder 9,
    /// eingeschränkt nach den Kriterien und dem Saldo-Status je Position.
    /// </summary>
    internal IQueryable<SearchLine> FilteredLinesQuery(RentSearchFilter filter)
    {
        var query =
            from line in Lines
            join account in Accounts on line.AccountId equals account.Id
            where account.Kind == RentAccountKind.Rent
                  && !line.IsOrderDeleted
                  && (line.ItemGroupTypeNumber == RentLineRules.RentGroupType || line.ItemGroupTypeNumber == RentLineRules.HelperGroupType)
            select new SearchLine { Line = line, CustomerId = account.CustomerId };

        if (filter.DepartmentId is { } department)
        {
            query = query.Where(item => item.Line.DepartmentId == department || item.Line.SchedulingDepartmentId == department);
        }

        if (filter.BranchId is { } branch)
        {
            query = query.Where(item => item.Line.BranchId == branch);
        }

        if (filter.CustomerId is { } customer)
        {
            query = query.Where(item => item.CustomerId == customer);
        }

        if (filter.DossierNumber is { } dossier)
        {
            query = query.Where(item => item.Line.DossierNumber == dossier);
        }

        if (filter.OrderNumber is { } order)
        {
            query = query.Where(item => item.Line.OrderNumber == order);
        }

        if (filter.ItemId is { } itemId)
        {
            query = query.Where(item => item.Line.ItemId == itemId);
        }

        return filter.Balance switch
        {
            RentBalanceFilter.Open => query.Where(item => item.Line.Quantity != item.Line.ReturnedQuantity),
            RentBalanceFilter.Settled => query.Where(item => item.Line.Quantity == item.Line.ReturnedQuantity),
            _ => query,
        };
    }

    /// <summary>R-24: je Konto, Auftrag und Artikel eine Zeile mit den Summen der gefilterten Positionen.</summary>
    internal IQueryable<SearchGroup> SearchGroupsQuery(RentSearchFilter filter) =>
        FilteredLinesQuery(filter)
            .GroupBy(item => new { item.Line.AccountId, item.CustomerId, item.Line.OrderId, item.Line.ItemId })
            .Select(group => new SearchGroup
            {
                AccountId = group.Key.AccountId,
                CustomerId = group.Key.CustomerId,
                OrderId = group.Key.OrderId,
                ItemId = group.Key.ItemId,
                OrderNumber = group.Max(item => item.Line.OrderNumber),
                OrderDate = group.Max(item => item.Line.OrderDate),
                DossierNumber = group.Max(item => item.Line.DossierNumber),
                Quantity = group.Sum(item => item.Line.Quantity),
                ReturnedQuantity = group.Sum(item => item.Line.ReturnedQuantity),
            });

    /// <summary>R-24: eine Seite, nach Auftragsdatum absteigend, dann Auftragsnummer (eindeutig ergänzt).</summary>
    internal IQueryable<SearchGroup> SearchPageQuery(RentSearchFilter filter, int page, int pageSize) =>
        SearchGroupsQuery(filter)
            .OrderByDescending(group => group.OrderDate)
            .ThenBy(group => group.OrderNumber)
            .ThenBy(group => group.OrderId)
            .ThenBy(group => group.ItemId)
            .ThenBy(group => group.AccountId)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize);

    /// <summary>Feld «Saldo» des Dialogs: Saldo aller gefilterten Positionen.</summary>
    internal IQueryable<RentAccountLine> SearchBalanceQuery(RentSearchFilter filter) =>
        FilteredLinesQuery(filter).Select(item => item.Line);

    /// <summary>R-25: Positionen der Aufträge (Konten der Art «Miete», nicht gelöschte Aufträge), über (tenant, order_id).</summary>
    internal IQueryable<SearchLine> LinesQuery(IReadOnlyCollection<Guid> orderIds)
    {
        var wanted = orderIds.ToList();
        return (from line in Lines
                where wanted.Contains(line.OrderId) && !line.IsOrderDeleted
                join account in Accounts on line.AccountId equals account.Id
                where account.Kind == RentAccountKind.Rent
                orderby line.OrderNumber, line.TaskNumber, line.EnteredAt, line.Id
                select new SearchLine { Line = line, CustomerId = account.CustomerId })
            .Take(RowLimit);
    }

    /// <summary>Eine Position über den Primärschlüssel, nur Konten der Art «Miete».</summary>
    internal IQueryable<SearchLine> LineQuery(RentAccountLineId lineId) =>
        from line in Lines
        where line.Id == lineId
        join account in Accounts on line.AccountId equals account.Id
        where account.Kind == RentAccountKind.Rent
        select new SearchLine { Line = line, CustomerId = account.CustomerId };

    /// <summary>R-25: Journal der Positionen nach Valuta und Datum absteigend, über (line_id, value_date).</summary>
    internal IQueryable<RentJournalEntry> JournalQuery(IReadOnlyCollection<RentAccountLineId> lineIds)
    {
        var wanted = lineIds.ToList();
        return Entries
            .Where(entry => wanted.Contains(entry.LineId))
            .OrderBy(entry => entry.LineId)
            .ThenByDescending(entry => entry.ValueDate)
            .ThenByDescending(entry => entry.MovedAt)
            .ThenBy(entry => entry.Id)
            .Take(RowLimit);
    }

    /// <summary>Position mit dem Kunden ihres Kontos.</summary>
    internal sealed class SearchLine
    {
        public required RentAccountLine Line { get; init; }

        public required Guid CustomerId { get; init; }
    }

    /// <summary>Trefferzeile der Suche (Klasse mit Eigenschaften, damit EF danach sortieren und blättern kann).</summary>
    internal sealed class SearchGroup
    {
        public required RentAccountId AccountId { get; init; }

        public required Guid CustomerId { get; init; }

        public required Guid OrderId { get; init; }

        public required Guid ItemId { get; init; }

        public required int OrderNumber { get; init; }

        public required DateOnly OrderDate { get; init; }

        public required long? DossierNumber { get; init; }

        public required decimal Quantity { get; init; }

        public required decimal ReturnedQuantity { get; init; }
    }
}
