using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Offers;

/// <summary>
/// Datenzugriff auf Offerten. Mandanten- und Löschfilter liegen im Modell und gelten für jede
/// Abfrage, auch für die mitgeladenen Etappen und Adressen.
/// </summary>
internal sealed class OfferRepository(
    QuotationDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IOfferRepository
{
    /// <summary>Platzhalterzeichen der Suche, das eine Eingabe wörtlich macht.</summary>
    private const string EscapeCharacter = "\\";

    private DbSet<Offer> Offers => context.Set<Offer>();

    public Task<Offer?> GetByIdAsync(OfferId id, CancellationToken cancellationToken = default) =>
        GetWithStagesAsync(id, cancellationToken);

    /// <summary>
    /// Die Offerte mit Etappen und Adressen, von EF Core verfolgt. Eine in dieser Sitzung angelegte,
    /// noch nicht gespeicherte Offerte (z. B. eine Kopie) kommt aus dem Kontext selbst.
    /// </summary>
    public async Task<Offer?> GetWithStagesAsync(OfferId id, CancellationToken ct)
    {
        var local = Offers.Local.FirstOrDefault(offer => offer.Id == id);
        if (local is not null && context.Entry(local).State == EntityState.Added)
        {
            return local;
        }

        // Eine schon verfolgte Offerte liefert die Abfrage als dieselbe Instanz, mit geladenen Etappen.
        return await Offers
            .Include(offer => offer.Stages)
            .ThenInclude(stage => stage.Addresses)
            .AsSplitQuery()
            .FirstOrDefaultAsync(offer => offer.Id == id, ct)
            .ConfigureAwait(false);
    }

    public async Task AddAsync(Offer entity, CancellationToken cancellationToken = default) =>
        await Offers.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Nur eine nicht verfolgte Instanz muss angehängt werden. Neue Etappen und Adressen einer
    /// verfolgten Offerte erkennt EF Core beim Speichern selbst; geänderte Zeilen werden einzeln
    /// geschrieben, die Zeile der Offerte nur, wenn sich der Kopf geändert hat.
    /// </summary>
    public void Update(Offer entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Offers.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: die Offerte bleibt mit Etappen und Adressen als Historie erhalten.</summary>
    public void Remove(Offer entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(OfferId id, CancellationToken cancellationToken = default) =>
        Offers.AnyAsync(offer => offer.Id == id, cancellationToken);

    public async Task<OfferSearchResult> SearchAsync(OfferSearchCriteria criteria, int skip, int take, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Apply(Offers.AsNoTracking(), criteria);
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        if (total == 0)
        {
            return new OfferSearchResult([], 0);
        }

        var items = await query
            .OrderByDescending(offer => offer.OfferDate)
            .ThenByDescending(offer => offer.Number)
            .ThenBy(offer => offer.Id)
            .Skip(Math.Max(0, skip))
            .Take(Math.Max(1, take))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return new OfferSearchResult(items, total);
    }

    public async Task<int> GetHighestFollowUpSequenceAsync(OfferId sourceId, CancellationToken ct)
    {
        // Auch gelöschte Kopien zählen, damit keine Nummer zweimal entsteht. Ohne die Filter des
        // Modells muss der Mandant ausdrücklich eingeschränkt werden.
        var tenantId = context.CurrentTenantId;
        var highest = await Offers
            .IgnoreQueryFilters()
            .Where(offer => offer.TenantId == tenantId && offer.FollowUpOfOfferId == sourceId)
            .MaxAsync(offer => (int?)offer.FollowUpSequence, ct)
            .ConfigureAwait(false);
        return highest ?? 0;
    }

    public Task<bool> HasFollowUpCopiesAsync(OfferId sourceId, CancellationToken ct) =>
        Offers.AnyAsync(offer => offer.FollowUpOfOfferId == sourceId, ct);

    public Task<bool> IsCurrencyUsedAsync(Guid currencyId, CancellationToken ct) =>
        Offers.AnyAsync(offer => offer.CurrencyId == currencyId, ct);

    private IQueryable<Offer> Apply(IQueryable<Offer> query, OfferSearchCriteria criteria)
    {
        query = ApplyCarrierCriteria(query, criteria);

        // Freie Suche: jedes Wort in Nummer, Titel oder Firma, Name, Vorname einer Etappenadresse.
        foreach (var word in Words(criteria.Text))
        {
            var pattern = "%" + Escape(word) + "%";
            query = query.Where(offer =>
                EF.Functions.ILike(offer.Number, pattern, EscapeCharacter)
                || EF.Functions.ILike(offer.Title, pattern, EscapeCharacter)
                || offer.Stages.Any(stage => stage.Addresses.Any(address =>
                    EF.Functions.ILike(address.Name, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.FirstName, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.CompanyName, pattern, EscapeCharacter))));
        }

        if (criteria.DepartmentId is { } departmentId)
        {
            query = query.Where(offer => offer.DepartmentId == departmentId);
        }

        if (criteria.BranchId is { } branchId)
        {
            query = query.Where(offer => offer.BranchId == branchId);
        }

        // Offertennr.: mit «bis» ein Bereich, sonst genau diese Nummer (usp_QUOT_GetQuotationList.sql:218-226).
        var numberFrom = Trimmed(criteria.NumberFrom);
        var numberTo = Trimmed(criteria.NumberTo);
        if (numberFrom is not null && numberTo is not null)
        {
            query = query.Where(offer => string.Compare(offer.Number, numberFrom) >= 0 && string.Compare(offer.Number, numberTo) <= 0);
        }
        else if (numberFrom is not null)
        {
            query = query.Where(offer => offer.Number == numberFrom);
        }
        else if (numberTo is not null)
        {
            query = query.Where(offer => string.Compare(offer.Number, numberTo) <= 0);
        }

        if (criteria.DateFrom is { } dateFrom)
        {
            query = query.Where(offer => offer.OfferDate >= dateFrom);
        }

        if (criteria.DateTo is { } dateTo)
        {
            query = query.Where(offer => offer.OfferDate <= dateTo);
        }

        if (criteria.StatusNumbers is { Count: > 0 } statuses)
        {
            var wanted = statuses.Distinct().ToList();
            query = query.Where(offer => wanted.Contains(offer.StatusNumber));
        }

        if (criteria.StatusTo is { } statusTo)
        {
            query = query.Where(offer => offer.StatusNumber <= statusTo);
        }

        if (criteria.ClerkUserIds is { Count: > 0 } clerks)
        {
            var wanted = clerks.Distinct().Select(id => (Guid?)id).ToList();
            query = query.Where(offer => wanted.Contains(offer.ClerkUserId));
        }

        if (criteria.ConsultantUserId is { } consultantId)
        {
            query = query.Where(offer => offer.ConsultantUserId == consultantId);
        }

        if (criteria.AddressIds is { Count: > 0 } addresses)
        {
            var wanted = addresses.Distinct().Select(id => (Guid?)id).ToList();
            query = query.Where(offer => wanted.Contains(offer.AddressId));
        }

        if (criteria.CustomerId is { } customerId)
        {
            query = query.Where(offer => offer.CustomerId == customerId);
        }

        if (Trimmed(criteria.Reference) is { } reference)
        {
            var pattern = "%" + Escape(reference) + "%";
            query = query.Where(offer => EF.Functions.ILike(offer.Reference, pattern, EscapeCharacter));
        }

        if (Trimmed(criteria.LoadingCity) is { } loadingCity)
        {
            var pattern = "%" + Escape(loadingCity) + "%";
            query = query.Where(offer => offer.Stages.Any(stage => stage.Addresses.Any(address =>
                address.TypeNumber == OfferStageAddress.LoadingType && EF.Functions.ILike(address.City, pattern, EscapeCharacter))));
        }

        if (Trimmed(criteria.UnloadingCity) is { } unloadingCity)
        {
            var pattern = "%" + Escape(unloadingCity) + "%";
            query = query.Where(offer => offer.Stages.Any(stage => stage.Addresses.Any(address =>
                address.TypeNumber == OfferStageAddress.UnloadingType && EF.Functions.ILike(address.City, pattern, EscapeCharacter))));
        }

        return query;
    }

    /// <summary>
    /// Volumen, Verkehrsträger, ETS/ETA Ort (Tabelle <c>offer_carriers</c> von Paket 3): Ein und
    /// derselbe nicht gelöschte Verkehrsträger der Offerte muss alle genannten Angaben erfüllen,
    /// wie beim einen Join des Originals (<c>usp_QUOT_GetQuotationList.sql:155-163</c>, <c>:293-308</c>).
    /// Volumen und Art vergleicht das Original auf Gleichheit; die Orte werden wie Lade- und
    /// Abladeort als Teil des Textes gesucht (Original: Gleichheit).
    /// </summary>
    private IQueryable<Offer> ApplyCarrierCriteria(IQueryable<Offer> query, OfferSearchCriteria criteria)
    {
        var etsCity = Trimmed(criteria.EtsCity);
        var etaCity = Trimmed(criteria.EtaCity);
        if (criteria.VolumeM3 is null && criteria.CarrierTypeNumber is null && etsCity is null && etaCity is null)
        {
            return query;
        }

        // Mandanten- und Löschfilter des Modells gelten auch für diese Unterabfrage.
        IQueryable<OfferCarrier> carriers = context.Set<OfferCarrier>();
        if (criteria.VolumeM3 is { } volume)
        {
            carriers = carriers.Where(carrier => carrier.VolumeM3 == volume);
        }

        if (criteria.CarrierTypeNumber is { } carrierType)
        {
            carriers = carriers.Where(carrier => carrier.CarrierTypeNumber == carrierType);
        }

        if (etsCity is not null)
        {
            var pattern = "%" + Escape(etsCity) + "%";
            carriers = carriers.Where(carrier => EF.Functions.ILike(carrier.EtsCity, pattern, EscapeCharacter));
        }

        if (etaCity is not null)
        {
            var pattern = "%" + Escape(etaCity) + "%";
            carriers = carriers.Where(carrier => EF.Functions.ILike(carrier.EtaCity, pattern, EscapeCharacter));
        }

        return query.Where(offer => carriers.Any(carrier => carrier.OfferId == offer.Id));
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Die Wörter der freien Suche; höchstens acht, damit die Abfrage überschaubar bleibt.</summary>
    private static IEnumerable<string> Words(string? text) =>
        (text ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(8);

    /// <summary>Macht die Platzhalter der Suche in einer Eingabe wörtlich.</summary>
    private static string Escape(string value) =>
        value
            .Replace(EscapeCharacter, EscapeCharacter + EscapeCharacter, StringComparison.Ordinal)
            .Replace("%", EscapeCharacter + "%", StringComparison.Ordinal)
            .Replace("_", EscapeCharacter + "_", StringComparison.Ordinal);
}

/// <summary>Datenzugriff auf das Journal der Offerten.</summary>
internal sealed class OfferEventRepository(QuotationDbContext context) : IOfferEventRepository
{
    public async Task AddAsync(OfferEvent entry, CancellationToken ct) =>
        await context.Set<OfferEvent>().AddAsync(entry, ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<OfferEvent>> ListByOfferAsync(OfferId offerId, CancellationToken ct) =>
        await context.Set<OfferEvent>()
            .AsNoTracking()
            .Where(entry => entry.OfferId == offerId)
            .OrderByDescending(entry => entry.OccurredAt)
            .ThenByDescending(entry => entry.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
}
