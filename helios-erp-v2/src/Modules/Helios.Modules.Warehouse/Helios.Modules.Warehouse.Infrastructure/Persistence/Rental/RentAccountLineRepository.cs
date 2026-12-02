using System.Linq.Expressions;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;

/// <summary>
/// Datenzugriff auf die Positionen des Mietkontos mit ihrem Journal (Entwurf Mietkonto 8.3). Mandanten- und
/// Löschfilter sind im Modell hinterlegt. Jede Abfrage ist begrenzt (Ids in Blöcken zu 200, Aufträge,
/// <c>take</c>) und läuft über einen Index (<see cref="RentAccountLineConfiguration"/>).
/// </summary>
/// <remarks>
/// Abfragen nach Zustand liefern die verfolgten Instanzen und prüfen sie nach ihrem aktuellen Stand; neu
/// angelegte, noch nicht gespeicherte Positionen derselben Arbeitseinheit werden bei den Abfragen nach Auftrag,
/// Konto und Id mitgefunden (eine Lagerbuchung bucht mehrere Bewegungen im selben Befehl). Die geblätterten
/// Abfragen der Nachtläufe (<c>after</c>, <c>take</c>) lesen nur Gespeichertes.
/// </remarks>
internal sealed class RentAccountLineRepository(
    WarehouseDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IRentAccountLineRepository
{
    /// <summary>R-46 in SQL (Filter des Index <see cref="RentAccountLineConfiguration.AutoCloseIndexName"/>).</summary>
    internal static readonly Expression<Func<RentAccountLine, bool>> AutoCloseCandidate = line =>
        line.PositionId != null
        && line.ItemGroupTypeNumber == RentLineRules.RentGroupType
        && !line.IsWarehouseRent
        && !line.HasSerialNumbers
        && line.Quantity > line.ReturnedQuantity;

    /// <summary>R-51 in SQL (Filter des Index <see cref="RentAccountLineConfiguration.HistoryIndexName"/>).</summary>
    internal static readonly Expression<Func<RentAccountLine, bool>> HistoryCandidate = line =>
        !line.IsClosed
        && line.PositionId != null
        && line.ItemGroupTypeNumber == RentLineRules.RentGroupType
        && !line.IsWarehouseRent
        && line.Quantity > line.ReturnedQuantity;

    private DbSet<RentAccountLine> Lines => context.Set<RentAccountLine>();

    private DbSet<RentJournalEntry> Entries => context.Set<RentJournalEntry>();

    public async Task<RentAccountLine?> GetByIdAsync(RentAccountLineId id, CancellationToken cancellationToken = default) =>
        LocalLine(id) ?? await Lines.FirstOrDefaultAsync(line => line.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(RentAccountLine entity, CancellationToken cancellationToken = default) =>
        await Lines.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(RentAccountLine entity) => RentalModelBuilding.UpdateTracked(context, entity);

    /// <summary>Löschen ist ein Soft Delete.</summary>
    public void Remove(RentAccountLine entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.MarkDeleted(clock.UtcNow, RentalModelBuilding.Actor(currentUser));
    }

    public async Task<bool> ExistsAsync(RentAccountLineId id, CancellationToken cancellationToken = default) =>
        LocalLine(id) is not null || await Lines.AnyAsync(line => line.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<RentAccountLine?> GetWithEntriesAsync(RentAccountLineId id, CancellationToken cancellationToken = default)
    {
        // Zuerst die Abfrage: sie lädt das Journal auch in eine schon verfolgte Position.
        var line = await Lines.Include(l => l.Entries).FirstOrDefaultAsync(l => l.Id == id, cancellationToken).ConfigureAwait(false);
        return line is { IsDeleted: false } ? line : LocalLine(id);
    }

    public async Task<IReadOnlyList<RentAccountLine>> ListWithEntriesAsync(
        IReadOnlyCollection<RentAccountLineId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<RentAccountLine>();
        foreach (var chunk in RentalModelBuilding.InChunks(ids.Where(id => !id.IsEmpty)))
        {
            var loaded = await Lines
                .Include(line => line.Entries)
                .Where(line => chunk.Contains(line.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            result.AddRange(Merge(loaded, line => chunk.Contains(line.Id)));
        }

        return result.Where(line => !line.IsDeleted).DistinctBy(line => line.Id).ToList();
    }

    public async Task<IReadOnlyList<RentAccountLine>> ListByOrdersAsync(
        IReadOnlyCollection<Guid> orderIds,
        bool openOnly,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        var result = new List<RentAccountLine>();
        foreach (var chunk in RentalModelBuilding.InChunks(orderIds.Where(id => id != Guid.Empty)))
        {
            // Index (tenant_id, order_id).
            var query = Lines.Where(line => chunk.Contains(line.OrderId));
            if (openOnly)
            {
                query = query.Where(line => !line.IsClosed);
            }

            var loaded = await query.ToListAsync(cancellationToken).ConfigureAwait(false);
            result.AddRange(Merge(loaded, line => chunk.Contains(line.OrderId)));
        }

        return result
            .Where(line => !line.IsDeleted && (!openOnly || !line.IsClosed))
            .DistinctBy(line => line.Id)
            .OrderBy(line => line.EnteredAt)
            .ThenBy(line => line.Id.Value)
            .ToList();
    }

    public async Task<RentAccountLine?> FindAsync(RentAccountId accountId, Guid itemId, Guid taskId, CancellationToken cancellationToken = default)
    {
        // Index (tenant_id, task_id, item_id); in den Altdaten kann es mehrere geben (Entwurf 3.6).
        var loaded = await Lines
            .Where(line => line.TaskId == taskId && line.ItemId == itemId && line.AccountId == accountId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return Merge(loaded, line => line.TaskId == taskId && line.ItemId == itemId && line.AccountId == accountId)
            .Where(line => !line.IsDeleted)
            .OrderBy(line => line.IsClosed)
            .ThenByDescending(line => line.EnteredAt)
            .ThenByDescending(line => line.Id.Value)
            .FirstOrDefault();
    }

    public async Task<IReadOnlyList<RentAccountLine>> ListReturnableAsync(Guid orderId, Guid itemId, CancellationToken cancellationToken = default)
    {
        var loaded = await ReturnableQuery(orderId, itemId).ToListAsync(cancellationToken).ConfigureAwait(false);

        var candidates = Merge(loaded, line => line.OrderId == orderId && line.ItemId == itemId)
            .Where(line => !line.IsDeleted && !line.IsClosed && line.Balance > 0m)
            .ToList();
        var kinds = await AccountKindsAsync(candidates.Select(line => line.AccountId), cancellationToken).ConfigureAwait(false);

        return candidates
            .Where(line => kinds.TryGetValue(line.AccountId, out var kind) && kind == RentAccountKind.Rent)
            .OrderBy(line => line.EnteredAt)
            .ThenBy(line => line.Id.Value)
            .ToList();
    }

    public async Task<IReadOnlyList<RentAccountLine>> ListAutoCloseCandidatesAsync(int take, CancellationToken cancellationToken = default)
    {
        // Index ix_rent_account_lines_auto_close (tenant_id, id) mit dem Filter von R-46.
        var loaded = await Lines
            .Where(AutoCloseCandidate)
            .OrderBy(line => line.Id)
            .Take(RentalModelBuilding.Take(take))
            .Include(line => line.Entries)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return loaded.Where(RentLineRules.IsAutoCloseCandidate).ToList();
    }

    public async Task<IReadOnlyList<RentAccountLine>> ListForHistoryAsync(
        RentAccountLineId? after,
        int take,
        CancellationToken cancellationToken = default)
    {
        // Index ix_rent_account_lines_history (tenant_id, id) mit dem Filter von R-51.
        var loaded = await After(Lines.Where(HistoryCandidate), after)
            .OrderBy(line => line.Id)
            .Take(RentalModelBuilding.Take(take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return loaded.Where(RentLineRules.IsHistoryCandidate).ToList();
    }

    public async Task<IReadOnlyList<RentAccountLine>> ListWithUnrecordedSalesAsync(int take, CancellationToken cancellationToken = default)
    {
        var lineIds = await UnrecordedSaleLineIdsQuery(take).ToListAsync(cancellationToken).ConfigureAwait(false);
        return lineIds.Count == 0 ? [] : await ListWithEntriesAsync(lineIds, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// R-03: nicht geschlossene Positionen von Konten der Art «Miete» zu Auftrag und Artikel mit Saldo &gt; 0
    /// (Index (tenant_id, order_id); das Konto über den Schlüssel).
    /// </summary>
    internal IQueryable<RentAccountLine> ReturnableQuery(Guid orderId, Guid itemId)
    {
        var rentAccounts = context.Set<RentAccount>().Where(account => account.Kind == RentAccountKind.Rent).Select(account => account.Id);
        return Lines.Where(line => line.OrderId == orderId
            && line.ItemId == itemId
            && !line.IsClosed
            && line.Quantity > line.ReturnedQuantity
            && rentAccounts.Contains(line.AccountId));
    }

    /// <summary>
    /// R-52: Positionen mit noch nicht erfassten Verkäufen über den Index
    /// <see cref="RentJournalEntryConfiguration.UnrecordedSalesIndexName"/>; nur Positionen, die geschlossen und
    /// ausgeglichen sind (sonst bliebe der Lauf an ihnen hängen), nach Id, höchstens <paramref name="take"/>.
    /// </summary>
    internal IQueryable<RentAccountLineId> UnrecordedSaleLineIdsQuery(int take) =>
        (from entry in Entries
         where !entry.IsRecordedInHistory
             && (entry.Kind == RentEntryKind.Sale || entry.Kind == RentEntryKind.AutoReturn)
         join line in Lines on entry.LineId equals line.Id
         where line.IsClosed
             && line.Quantity == line.ReturnedQuantity
             && line.ItemGroupTypeNumber == RentLineRules.RentGroupType
             && !line.IsWarehouseRent
         select entry.LineId)
        .Distinct()
        .OrderBy(id => id)
        .Take(RentalModelBuilding.Take(take));

    public async Task<IReadOnlyList<RentAccountLine>> ListOpenForRefreshAsync(
        RentAccountLineId? after,
        int take,
        CancellationToken cancellationToken = default)
    {
        // Index ix_rent_account_lines_open_id (tenant_id, id) WHERE is_closed = false.
        var loaded = await After(Lines.Where(line => !line.IsClosed), after)
            .OrderBy(line => line.Id)
            .Take(RentalModelBuilding.Take(take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return loaded.Where(line => !line.IsClosed).ToList();
    }

    public async Task<bool> HasEntryAsync(RentJournalEntryId entryId, CancellationToken cancellationToken = default)
    {
        if (Lines.Local.Any(line => line.FindEntry(entryId) is not null))
        {
            return true;
        }

        // Der Primärschlüssel gilt über Mandanten und gelöschte Zeilen hinweg.
        return await Entries.IgnoreQueryFilters().AnyAsync(entry => entry.Id == entryId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Blättern nach Id ab <paramref name="after"/> (ausschliesslich) als Zeilenvergleich
    /// <c>(tenant_id, id) &gt; (@tenant, @after)</c>: passt zu den Indizes (tenant_id, id); die Id ist eine
    /// umgewandelte Spalte, deren Wert sich in LINQ nicht direkt vergleichen lässt.
    /// </summary>
    internal IQueryable<RentAccountLine> After(IQueryable<RentAccountLine> query, RentAccountLineId? after)
    {
        if (after is not { IsEmpty: false } last)
        {
            return query;
        }

        var tenantId = context.CurrentTenantId;
        return query.Where(line => EF.Functions.GreaterThan(ValueTuple.Create(line.TenantId, line.Id), ValueTuple.Create(tenantId, last)));
    }

    private RentAccountLine? LocalLine(RentAccountLineId id) =>
        Lines.Local.FirstOrDefault(line => line.Id == id && !line.IsDeleted);

    private List<RentAccountLine> Merge(IEnumerable<RentAccountLine> loaded, Func<RentAccountLine, bool> localMatch)
    {
        var result = new Dictionary<RentAccountLineId, RentAccountLine>();
        foreach (var line in loaded)
        {
            result[line.Id] = line;
        }

        foreach (var line in Lines.Local.Where(localMatch))
        {
            result.TryAdd(line.Id, line);
        }

        return [.. result.Values];
    }

    private async Task<Dictionary<RentAccountId, RentAccountKind>> AccountKindsAsync(
        IEnumerable<RentAccountId> accountIds,
        CancellationToken cancellationToken)
    {
        var kinds = new Dictionary<RentAccountId, RentAccountKind>();
        var wanted = accountIds.Distinct().ToList();
        foreach (var account in context.Set<RentAccount>().Local.Where(account => wanted.Contains(account.Id)))
        {
            kinds[account.Id] = account.Kind;
        }

        var missing = wanted.Where(id => !kinds.ContainsKey(id)).ToList();
        foreach (var chunk in RentalModelBuilding.InChunks(missing))
        {
            var rows = await context.Set<RentAccount>()
                .AsNoTracking()
                .Where(account => chunk.Contains(account.Id))
                .Select(account => new { account.Id, account.Kind })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var row in rows)
            {
                kinds[row.Id] = row.Kind;
            }
        }

        return kinds;
    }
}
