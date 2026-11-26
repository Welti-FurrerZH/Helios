using Helios.Modules.Quotation.Domain.OfferHandover;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.OfferHandover;

/// <summary>
/// Datenzugriff auf die Verknüpfungen Offerte → Auftrag. Mandanten- und Löschfilter liegen im
/// Modell (HeliosDbContext).
/// </summary>
internal sealed class OfferOrderLinkRepository(
    QuotationDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOfferOrderLinkRepository
{
    private DbSet<OfferOrderLink> Links => context.Set<OfferOrderLink>();

    /// <summary>
    /// Auch eine in dieser Sitzung angelegte, noch nicht gespeicherte Zeile gilt: Zwei Meldungen
    /// im selben Befehl legen keine zweite an.
    /// </summary>
    public async Task<OfferOrderLink?> FindAsync(OfferId offerId, Guid orderId, CancellationToken ct)
    {
        var local = Links.Local.FirstOrDefault(link => link.OfferId == offerId && link.OrderId == orderId && !link.IsDeleted);
        if (local is not null)
        {
            return local;
        }

        // Eine in dieser Sitzung aufgehobene Zeile liefert die Abfrage als dieselbe, schon gelöschte Instanz.
        var stored = await Links
            .FirstOrDefaultAsync(link => link.OfferId == offerId && link.OrderId == orderId, ct)
            .ConfigureAwait(false);
        return stored is { IsDeleted: false } ? stored : null;
    }

    public async Task<IReadOnlyList<OfferOrderLink>> ListByOfferAsync(OfferId offerId, CancellationToken ct)
    {
        var stored = await Links
            .Where(link => link.OfferId == offerId)
            .OrderBy(link => link.LinkedAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var added = Links.Local.Where(link => link.OfferId == offerId && context.Entry(link).State == EntityState.Added);
        return [.. stored.Where(link => !link.IsDeleted), .. added];
    }

    public Task<bool> AnyAsync(OfferId offerId, CancellationToken ct) =>
        Links.AnyAsync(link => link.OfferId == offerId, ct);

    public async Task AddAsync(OfferOrderLink link, CancellationToken ct) =>
        await Links.AddAsync(link, ct).ConfigureAwait(false);

    /// <summary>Weiches Löschen: Die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(OfferOrderLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        link.MarkDeleted(clock.UtcNow, actor);
    }
}

/// <summary>Kurzangaben für andere Module: Offerten nach Ids, auch gelöschte, nur des eigenen Mandanten.</summary>
internal sealed class OfferSummaryRepository(QuotationDbContext context) : IOfferSummaryRepository
{
    public async Task<IReadOnlyList<Offer>> ListByIdsIncludingDeletedAsync(IReadOnlyCollection<OfferId> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        // Ohne die Filter des Modells muss der Mandant ausdrücklich eingeschränkt werden.
        var tenantId = context.CurrentTenantId;
        var wanted = ids.Distinct().ToList();
        return await context.Set<Offer>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(offer => offer.TenantId == tenantId && wanted.Contains(offer.Id))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }
}
