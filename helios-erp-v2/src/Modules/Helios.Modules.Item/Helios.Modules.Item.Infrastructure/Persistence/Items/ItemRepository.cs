using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Item.Infrastructure.Persistence.Items;

/// <summary>
/// Datenzugriff auf Artikel. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten
/// für jede Abfrage.
/// </summary>
internal sealed class ItemRepository(
    ItemDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IItemRepository
{
    /// <summary>Zeichen, das im Suchmuster die Sonderzeichen von LIKE entwertet.</summary>
    private const string LikeEscape = "\\";

    private DbSet<ItemDefinition> Items => context.Set<ItemDefinition>();

    public Task<ItemDefinition?> GetByIdAsync(ItemId id, CancellationToken cancellationToken = default) =>
        Items.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    public async Task AddAsync(ItemDefinition entity, CancellationToken cancellationToken = default) =>
        await Items.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Artikel werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(ItemDefinition entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Items.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(ItemDefinition entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(ItemId id, CancellationToken cancellationToken = default) =>
        Items.AnyAsync(item => item.Id == id, cancellationToken);

    /// <summary>
    /// Der Abfragefilter beschränkt Preise und Perioden bereits auf die Firma und auf nicht
    /// gelöschte Zeilen. Wird eine Periode oder eine Preisliste gelöscht, bleiben ihre Preise in
    /// der Tabelle; sie zählen hier nicht, weil nur Preise einer vorhandenen Periode zählen.
    /// </summary>
    public Task<int> CountPricesAsync(ItemId id, CancellationToken cancellationToken = default)
    {
        var periods = context.Set<PriceListPeriod>();
        return context.Set<ItemPrice>()
            .CountAsync(price => price.ItemId == id && periods.Any(period => period.Id == price.PeriodId), cancellationToken);
    }

    public async Task<ItemSearchResult> SearchAsync(ItemSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Items.AsNoTracking();

        if (criteria.IsActive is { } isActive)
        {
            query = query.Where(item => item.IsActive == isActive);
        }

        if (criteria.GroupId is { } groupId)
        {
            query = query.Where(item => item.GroupId == groupId);
        }

        if (criteria.CategoryId is { } categoryId)
        {
            query = query.Where(item => item.CategoryId == categoryId);
        }

        if (criteria.GroupTypeNumber is { } typeNumber)
        {
            // Der Löschfilter der Gruppen gilt auch hier: eine gelöschte Gruppe zählt nicht.
            var groups = context.Set<ItemGroup>();
            query = query.Where(item => groups.Any(group => group.TypeNumber == typeNumber && item.GroupId == group.Id));
        }

        if (criteria.ExcludeHelperItems)
        {
            query = query.Where(item => item.Number4 == "");
        }

        var text = (criteria.Text ?? string.Empty).Trim();
        if (text.Length > 0)
        {
            var pattern = "%" + EscapeLike(text) + "%";
            // Die Bezeichnung wird in allen Sprachen durchsucht (Entscheid C-025).
            query = query.Where(item =>
                EF.Functions.ILike(item.Name, pattern, LikeEscape)
                || EF.Functions.ILike(item.NameFr, pattern, LikeEscape)
                || EF.Functions.ILike(item.NameIt, pattern, LikeEscape)
                || EF.Functions.ILike(item.NameEn, pattern, LikeEscape)
                || EF.Functions.ILike(item.Number, pattern, LikeEscape)
                || EF.Functions.ILike(item.Number1, pattern, LikeEscape)
                || EF.Functions.ILike(item.Number2, pattern, LikeEscape)
                || EF.Functions.ILike(item.Number3, pattern, LikeEscape)
                || EF.Functions.ILike(item.Number4, pattern, LikeEscape));
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);

        var items = await query
            .OrderBy(item => item.Number)
            .ThenBy(item => item.Name)
            .ThenBy(item => item.Id)
            .Skip(Math.Max(0, criteria.Skip))
            .Take(Math.Max(1, criteria.Take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new ItemSearchResult(items, total);
    }

    /// <summary>Entwertet die Sonderzeichen von LIKE, damit der Suchtext wörtlich gilt.</summary>
    private static string EscapeLike(string text) =>
        text.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
}
