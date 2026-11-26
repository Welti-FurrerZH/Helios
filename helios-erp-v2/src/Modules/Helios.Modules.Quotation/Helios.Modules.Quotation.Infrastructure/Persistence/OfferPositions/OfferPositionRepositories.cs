using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.OfferPositions;

/// <summary>
/// Datenzugriff auf die Positionen der Offerten. Mandanten- und Löschfilter gelten über das Modell.
/// </summary>
internal sealed class OfferPositionRepository(
    QuotationDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOfferPositionRepository
{
    private DbSet<OfferPosition> Positions => context.Set<OfferPosition>();

    public async Task<OfferPosition?> GetByIdAsync(OfferPositionId id, CancellationToken cancellationToken = default)
    {
        var local = Positions.Local.FirstOrDefault(position => position.Id == id);
        if (local is not null)
        {
            return local.IsDeleted ? null : local;
        }

        return await Positions.FirstOrDefaultAsync(position => position.Id == id, cancellationToken).ConfigureAwait(false);
    }

    public async Task AddAsync(OfferPosition entity, CancellationToken cancellationToken = default) =>
        await Positions.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(OfferPosition entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Positions.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(OfferPosition entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(OfferPositionId id, CancellationToken cancellationToken = default) =>
        Positions.AnyAsync(position => position.Id == id, cancellationToken);

    /// <summary>
    /// Verfolgt (änderbar). Zu den gespeicherten Positionen kommen die in dieser Anfrage
    /// hinzugefügten; die in dieser Anfrage gelöschten fallen weg (siehe Schnittstelle).
    /// </summary>
    public async Task<IReadOnlyList<OfferPosition>> ListByOfferAsync(OfferId id, CancellationToken ct)
    {
        var offerId = id.Value;
        var stored = await Positions
            .Where(position => position.OfferId == offerId)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var added = Positions.Local
            .Where(position => position.OfferId == offerId && context.Entry(position).State == EntityState.Added)
            .Where(position => !stored.Contains(position));

        return stored
            .Concat(added)
            .Where(position => !position.IsDeleted)
            .OrderBy(position => position.StageId)
            .ThenBy(position => position.SortOrder)
            .ThenBy(position => position.Id.Value)
            .ToList();
    }
}

/// <summary>Datenzugriff auf die Summen der Offerten. Die MwSt.-Zeilen werden immer mitgeladen.</summary>
internal sealed class OfferTotalsRepository(
    QuotationDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOfferTotalsRepository
{
    private DbSet<OfferTotals> Totals => context.Set<OfferTotals>();

    /// <summary>Verfolgt (änderbar); in dieser Anfrage angelegte Summen werden auch gefunden.</summary>
    public async Task<OfferTotals?> GetByIdAsync(OfferTotalsId id, CancellationToken cancellationToken = default) =>
        Totals.Local.FirstOrDefault(totals => totals.Id == id)
        ?? await Totals.FirstOrDefaultAsync(totals => totals.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(OfferTotals entity, CancellationToken cancellationToken = default) =>
        await Totals.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(OfferTotals entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Totals.Update(entity);
        }
    }

    /// <summary>Weiches Löschen, z. B. mit der Offerte; die Zeile bleibt erhalten.</summary>
    public void Remove(OfferTotals entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(OfferTotalsId id, CancellationToken cancellationToken = default) =>
        Totals.AnyAsync(totals => totals.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OfferTotals>> ListAsync(IReadOnlyCollection<Guid> offerIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(offerIds);
        if (offerIds.Count == 0)
        {
            return [];
        }

        var ids = offerIds.Distinct().Select(OfferTotalsId.From).ToList();
        return await Totals
            .AsNoTracking()
            .Where(totals => ids.Contains(totals.Id))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }
}
