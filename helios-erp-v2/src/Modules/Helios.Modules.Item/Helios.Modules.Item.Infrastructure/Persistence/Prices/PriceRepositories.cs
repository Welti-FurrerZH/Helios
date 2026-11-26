using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Item.Infrastructure.Persistence.Prices;

/// <summary>
/// Datenzugriff auf Preislisten. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten
/// für jede Abfrage.
/// </summary>
internal sealed class PriceListRepository(
    ItemDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IPriceListRepository
{
    private DbSet<PriceList> Lists => context.Set<PriceList>();

    public Task<PriceList?> GetByIdAsync(PriceListId id, CancellationToken cancellationToken = default) =>
        Lists.FirstOrDefaultAsync(list => list.Id == id, cancellationToken);

    public async Task AddAsync(PriceList entity, CancellationToken cancellationToken = default) =>
        await Lists.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Zeilen werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(PriceList entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Lists.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(PriceList entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(PriceListId id, CancellationToken cancellationToken = default) =>
        Lists.AnyAsync(list => list.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PriceList>> ListAsync(CancellationToken cancellationToken = default) =>
        await Lists.AsNoTracking().OrderBy(list => list.Name).ThenBy(list => list.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<PriceList?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken = default) =>
        Lists.AsNoTracking().FirstOrDefaultAsync(list => list.LegacyId == legacyId, cancellationToken);
}

/// <summary>
/// Datenzugriff auf die Gültigkeitsperioden der Preislisten. Mandanten- und Löschfilter sind im
/// Modell hinterlegt und gelten für jede Abfrage.
/// </summary>
internal sealed class PriceListPeriodRepository(
    ItemDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IPriceListPeriodRepository
{
    private DbSet<PriceListPeriod> Periods => context.Set<PriceListPeriod>();

    public Task<PriceListPeriod?> GetByIdAsync(PriceListPeriodId id, CancellationToken cancellationToken = default) =>
        Periods.FirstOrDefaultAsync(period => period.Id == id, cancellationToken);

    public async Task AddAsync(PriceListPeriod entity, CancellationToken cancellationToken = default) =>
        await Periods.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(PriceListPeriod entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Periods.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(PriceListPeriod entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(PriceListPeriodId id, CancellationToken cancellationToken = default) =>
        Periods.AnyAsync(period => period.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PriceListPeriod>> ListAsync(CancellationToken cancellationToken = default) =>
        await Periods.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Die Perioden werden verfolgt geladen: Der Handler, der eine Preisliste löscht, markiert sie als gelöscht.</summary>
    public async Task<IReadOnlyList<PriceListPeriod>> ListByPriceListAsync(PriceListId priceListId, CancellationToken cancellationToken = default) =>
        await Periods.Where(period => period.PriceListId == priceListId).ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// Datenzugriff auf Artikelpreise. Mandanten- und Löschfilter sind im Modell hinterlegt und
/// gelten für jede Abfrage.
/// </summary>
internal sealed class ItemPriceRepository(
    ItemDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IItemPriceRepository
{
    /// <summary>Zeichen, das im Suchmuster die Sonderzeichen von LIKE entwertet.</summary>
    private const string LikeEscape = "\\";

    private DbSet<ItemPrice> Prices => context.Set<ItemPrice>();

    public Task<ItemPrice?> GetByIdAsync(ItemPriceId id, CancellationToken cancellationToken = default) =>
        Prices.FirstOrDefaultAsync(price => price.Id == id, cancellationToken);

    public async Task AddAsync(ItemPrice entity, CancellationToken cancellationToken = default) =>
        await Prices.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public async Task AddRangeAsync(IReadOnlyCollection<ItemPrice> entities, CancellationToken cancellationToken = default) =>
        await Prices.AddRangeAsync(entities, cancellationToken).ConfigureAwait(false);

    public void Update(ItemPrice entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Prices.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(ItemPrice entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(ItemPriceId id, CancellationToken cancellationToken = default) =>
        Prices.AnyAsync(price => price.Id == id, cancellationToken);

    public async Task<ItemPriceSearchResult> SearchAsync(ItemPriceSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var periodId = criteria.PeriodId;

        // Der Löschfilter der Artikel gilt auch hier: Preise gelöschter Artikel erscheinen nicht.
        var query =
            from price in Prices.AsNoTracking()
            join item in context.Set<ItemDefinition>().AsNoTracking() on price.ItemId equals item.Id
            where price.PeriodId == periodId
            select new { Price = price, Item = item };

        var text = (criteria.Text ?? string.Empty).Trim();
        if (text.Length > 0)
        {
            var pattern = "%" + EscapeLike(text) + "%";
            query = query.Where(row =>
                EF.Functions.ILike(row.Item.Name, pattern, LikeEscape)
                || EF.Functions.ILike(row.Item.Number, pattern, LikeEscape));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);

        var rows = await query
            .OrderBy(row => row.Item.Name)
            .ThenBy(row => row.Item.Number)
            .ThenBy(row => row.Price.Id)
            .Skip(Math.Max(0, criteria.Skip))
            .Take(Math.Max(1, criteria.Take))
            .Select(row => new
            {
                row.Price,
                row.Item.Number,
                row.Item.Name,
                row.Item.GroupId,
                row.Item.IsActive,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<ItemPriceListing> listings = rows
            .Select(row => new ItemPriceListing(row.Price, row.Number, row.Name, row.GroupId, row.IsActive))
            .ToList();

        return new ItemPriceSearchResult(listings, total);
    }

    public async Task<IReadOnlyList<ItemPrice>> ListByPeriodAsync(
        PriceListPeriodId periodId,
        bool onlyActiveItems,
        CancellationToken cancellationToken = default)
    {
        var query = Prices.AsNoTracking().Where(price => price.PeriodId == periodId);

        if (onlyActiveItems)
        {
            // Der Löschfilter der Artikel gilt auch hier: ein gelöschter Artikel zählt nicht.
            var items = context.Set<ItemDefinition>();
            query = query.Where(price => items.Any(item => item.Id == price.ItemId && item.IsActive));
        }

        return await query.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ItemPrice>> ListByItemAsync(ItemId itemId, CancellationToken cancellationToken = default) =>
        await Prices.AsNoTracking().Where(price => price.ItemId == itemId).ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Entwertet die Sonderzeichen von LIKE, damit der Suchtext wörtlich gilt.</summary>
    private static string EscapeLike(string text) =>
        text.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
}
