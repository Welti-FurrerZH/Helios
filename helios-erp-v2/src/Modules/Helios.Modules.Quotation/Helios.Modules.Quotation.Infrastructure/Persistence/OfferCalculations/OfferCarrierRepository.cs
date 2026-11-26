using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.OfferCalculations;

/// <summary>
/// Datenzugriff auf die Verkehrsträger der Offerten. Mandanten- und Löschfilter, das Mitladen der
/// nicht gelöschten Zeilen samt Etappen und der Summen sind im Modell hinterlegt.
/// </summary>
internal sealed class OfferCarrierRepository(
    QuotationDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOfferCarrierRepository
{
    private DbSet<OfferCarrier> Carriers => context.Set<OfferCarrier>();

    /// <summary>Der Verkehrsträger wird von EF Core verfolgt; Änderungen und neue Zeilen erkennt es beim Speichern selbst.</summary>
    public Task<OfferCarrier?> GetByIdAsync(OfferCarrierId id, CancellationToken cancellationToken = default) =>
        Carriers.FirstOrDefaultAsync(carrier => carrier.Id == id, cancellationToken);

    public async Task AddAsync(OfferCarrier entity, CancellationToken cancellationToken = default) =>
        await Carriers.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(OfferCarrier entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Carriers.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: Der Verkehrsträger bleibt mit seinen Zeilen als Historie erhalten.</summary>
    public void Remove(OfferCarrier entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(OfferCarrierId id, CancellationToken cancellationToken = default) =>
        Carriers.AnyAsync(carrier => carrier.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OfferCarrier>> ListByOfferAsync(OfferId offerId, CancellationToken cancellationToken = default) =>
        await Carriers
            .Where(carrier => carrier.OfferId == offerId)
            .OrderBy(carrier => carrier.SortOrder)
            .ThenBy(carrier => carrier.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OfferCarrier>> ListByOfferForReadingAsync(OfferId offerId, CancellationToken cancellationToken = default) =>
        await Carriers
            .AsNoTracking()
            .Where(carrier => carrier.OfferId == offerId)
            .OrderBy(carrier => carrier.SortOrder)
            .ThenBy(carrier => carrier.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
