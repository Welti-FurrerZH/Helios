using FluentResults;
using Helios.Modules.Quotation.Application.OfferMailing;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.OfferMailing;

/// <summary>
/// Datenzugriff auf Ausgang und Protokoll des Nachfassens und die Kandidaten eines Laufs.
/// Mandanten- und Löschfilter liegen im Modell und gelten für jede Abfrage.
/// </summary>
internal sealed class OfferFollowUpRepository(QuotationDbContext context) : IOfferFollowUpRepository
{
    private DbSet<OfferFollowUp> FollowUps => context.Set<OfferFollowUp>();

    public async Task AddAsync(OfferFollowUp entry, CancellationToken ct) =>
        await FollowUps.AddAsync(entry, ct).ConfigureAwait(false);

    public async Task<OfferFollowUp?> GetByIdAsync(OfferFollowUpId id, CancellationToken ct) =>
        FollowUps.Local.FirstOrDefault(entry => entry.Id == id)
        ?? await FollowUps.FirstOrDefaultAsync(entry => entry.Id == id, ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<OfferFollowUp>> ListAsync(OfferId? offerId, int take, CancellationToken ct)
    {
        var query = FollowUps.AsNoTracking();
        if (offerId is { } id)
        {
            query = query.Where(entry => entry.SourceOfferId == id || entry.CopyOfferId == id);
        }

        return await query
            .OrderByDescending(entry => entry.CreatedAt)
            .ThenByDescending(entry => entry.Id)
            .Take(Math.Max(1, take))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OfferFollowUp>> ListPendingAsync(int maxAttempts, int take, CancellationToken ct) =>
        await FollowUps
            .Where(entry => entry.Status == OfferFollowUpStatus.Pending && entry.Attempts < maxAttempts)
            .OrderBy(entry => entry.CreatedAt)
            .ThenBy(entry => entry.Id)
            .Take(Math.Max(1, take))
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<OfferId>> ListCandidateIdsAsync(DateOnly offerDateUpTo, DateTimeOffset createdAfter, int take, CancellationToken ct) =>
        await context.Set<Offer>()
            .AsNoTracking()
            .Where(offer => offer.StatusNumber == OfferStatus.Captured
                && offer.OrderedAt == null
                && offer.CreatedAt > createdAfter
                && offer.OfferDate <= offerDateUpTo)
            .OrderBy(offer => offer.OfferDate)
            .ThenBy(offer => offer.Number)
            .Select(offer => offer.Id)
            .Take(Math.Max(1, take))
            .ToListAsync(ct)
            .ConfigureAwait(false);
}

/// <summary>
/// Speichern und Verwerfen im Kontext des Moduls für den Lauf des Nachfassens. Ein Konflikt mit
/// einer gleichzeitigen Änderung (der Kontext meldet ihn als <see cref="ConcurrencyConflictException"/>)
/// und jeder andere Fehler beim Schreiben werden zu einem fehlgeschlagenen Ergebnis.
/// </summary>
internal sealed class OfferMailingTransaction(QuotationDbContext context) : IOfferMailingTransaction
{
    public async Task<Result> SaveAsync(CancellationToken ct)
    {
        try
        {
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Fail(new ConflictError("Die Offerte wurde gleichzeitig geändert; sie wird im nächsten Lauf erneut geprüft."));
        }
        catch (DbUpdateException)
        {
            return Result.Fail(new Helios.Shared.Application.Errors.Error(ErrorCodes.Technical.Unexpected, "Die Änderungen konnten nicht gespeichert werden."));
        }
    }

    public void Discard() => context.ChangeTracker.Clear();
}
