using System.Globalization;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Address.Infrastructure.Persistence.Addresses;

/// <summary>
/// Datenzugriff auf Adressen. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten
/// für jede Abfrage ausser <see cref="FindIncludingDeletedAsync"/> und
/// <see cref="NextNumberAsync"/>. Die Kontaktpersonen tragen keinen Löschfilter: Eine Adresse
/// wird mit allen ihren Kontaktpersonen geladen, auch den gelöschten.
/// </summary>
internal sealed class AddressEntryRepository(
    AddressDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IAddressEntryRepository
{
    /// <summary>Zeichen, das in Suchmustern die Platzhalter «%» und «_» wörtlich macht.</summary>
    private const string EscapeCharacter = "\\";

    private DbSet<AddressEntry> Items => context.Set<AddressEntry>();

    public Task<AddressEntry?> GetByIdAsync(AddressEntryId id, CancellationToken cancellationToken = default) =>
        Items
            .Include(address => address.Contacts)
            .FirstOrDefaultAsync(address => address.Id == id, cancellationToken);

    public async Task AddAsync(AddressEntry entity, CancellationToken cancellationToken = default) =>
        await Items.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Adressen werden von EF Core verfolgt; geänderte Felder und neue Kontaktpersonen
    /// erkennt es selbst. Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(AddressEntry entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Items.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: Die Zeile bleibt mit ihren Kontaktpersonen als Historie erhalten.</summary>
    public void Remove(AddressEntry entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(AddressEntryId id, CancellationToken cancellationToken = default) =>
        Items.AnyAsync(address => address.Id == id, cancellationToken);

    public async Task<AddressSearchResult> SearchAsync(
        AddressSearchCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        // Nur lesen und ohne Kontaktpersonen: Die Liste braucht sie nicht.
        var query = Apply(Items.AsNoTracking(), criteria);

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0)
        {
            return new AddressSearchResult([], 0);
        }

        var items = await query
            .OrderBy(address => address.Name)
            .ThenBy(address => address.FirstName)
            .ThenBy(address => address.Number)
            .ThenBy(address => address.Id)
            .Skip(Math.Max(0, skip))
            .Take(Math.Max(1, take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new AddressSearchResult(items, total);
    }

    public Task<AddressEntry?> FindIncludingDeletedAsync(AddressEntryId id, CancellationToken cancellationToken = default)
    {
        // Ohne die Filter des Modells muss der Mandant hier ausdrücklich eingeschränkt werden.
        // Nur lesen: Diese Instanz (auch eine gelöschte) soll nie versehentlich gespeichert werden.
        var tenantId = context.CurrentTenantId;
        return Items
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(address => address.Contacts)
            .FirstOrDefaultAsync(address => address.TenantId == tenantId && address.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<AddressEntry>> ListByIdsIncludingDeletedAsync(
        IReadOnlyCollection<AddressEntryId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        // Eine Abfrage für alle Ids, ohne Kontaktpersonen. Ohne die Filter des Modells muss der
        // Mandant ausdrücklich eingeschränkt werden; nur lesen wie bei FindIncludingDeletedAsync.
        var tenantId = context.CurrentTenantId;
        var wanted = ids.Distinct().ToList();
        return await Items
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(address => address.TenantId == tenantId && wanted.Contains(address.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> NextNumberAsync(CancellationToken cancellationToken = default)
    {
        // Auch gelöschte Adressen zählen: Ihre Nummer wird nicht neu vergeben.
        var tenantId = context.CurrentTenantId;
        var highest = await Items
            .IgnoreQueryFilters()
            .Where(address => address.TenantId == tenantId)
            .MaxAsync(address => (int?)address.Number, cancellationToken)
            .ConfigureAwait(false);

        return (highest ?? 0) + 1;
    }

    private static IQueryable<AddressEntry> Apply(IQueryable<AddressEntry> query, AddressSearchCriteria criteria)
    {
        // Freie Suche: jedes Wort muss in einem der Felder vorkommen oder die Adressnummer sein.
        foreach (var word in Words(criteria.Text))
        {
            var pattern = Contains(word);
            if (int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                query = query.Where(address =>
                    address.Number == number
                    || EF.Functions.ILike(address.Name, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.FirstName, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.ShortName, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.City, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.Zip, pattern, EscapeCharacter));
            }
            else
            {
                query = query.Where(address =>
                    EF.Functions.ILike(address.Name, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.FirstName, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.ShortName, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.City, pattern, EscapeCharacter)
                    || EF.Functions.ILike(address.Zip, pattern, EscapeCharacter));
            }
        }

        if (criteria.Number is { } wantedNumber)
        {
            query = query.Where(address => address.Number == wantedNumber);
        }

        if (Text(criteria.Name) is { } name)
        {
            var pattern = Contains(name);
            query = query.Where(address => EF.Functions.ILike(address.Name, pattern, EscapeCharacter));
        }

        if (Text(criteria.FirstName) is { } firstName)
        {
            var pattern = Contains(firstName);
            query = query.Where(address => EF.Functions.ILike(address.FirstName, pattern, EscapeCharacter));
        }

        if (Text(criteria.Street) is { } street)
        {
            var pattern = Contains(street);
            query = query.Where(address =>
                EF.Functions.ILike(address.Street, pattern, EscapeCharacter)
                || EF.Functions.ILike(address.LegacyStreetLine, pattern, EscapeCharacter));
        }

        if (Text(criteria.Zip) is { } zip)
        {
            // Die Postleitzahl wird vom Anfang her gesucht: «80» findet 8000 bis 8099.
            var pattern = Escape(zip) + "%";
            query = query.Where(address => EF.Functions.ILike(address.Zip, pattern, EscapeCharacter));
        }

        if (Text(criteria.City) is { } city)
        {
            var pattern = Contains(city);
            query = query.Where(address => EF.Functions.ILike(address.City, pattern, EscapeCharacter));
        }

        if (Text(criteria.Phone) is { } phone)
        {
            var pattern = Contains(phone);
            query = query.Where(address =>
                EF.Functions.ILike(address.Phone1, pattern, EscapeCharacter)
                || EF.Functions.ILike(address.Phone2, pattern, EscapeCharacter)
                || EF.Functions.ILike(address.Mobile, pattern, EscapeCharacter));
        }

        if (Text(criteria.Email) is { } email)
        {
            var pattern = Contains(email);
            query = query.Where(address => EF.Functions.ILike(address.Email, pattern, EscapeCharacter));
        }

        if (criteria.DepartmentId is { } departmentId)
        {
            query = query.Where(address => address.DepartmentId == departmentId);
        }

        if (criteria.ResponsibleUserId is { } responsibleUserId)
        {
            query = query.Where(address => address.ResponsibleUserId == responsibleUserId);
        }

        if (criteria.CountryId is { } countryId)
        {
            query = query.Where(address => address.CountryId == countryId);
        }

        // Begriffslisten: Überschneidung zweier uuid[] (PostgreSQL: &&).
        if (criteria.AnyCategoryTermIds.Count > 0)
        {
            var wanted = criteria.AnyCategoryTermIds.ToArray();
            query = query.Where(address => address.CategoryTermIds.Any(id => wanted.Contains(id)));
        }

        if (criteria.NoCategoryTermIds.Count > 0)
        {
            var excluded = criteria.NoCategoryTermIds.ToArray();
            query = query.Where(address => !address.CategoryTermIds.Any(id => excluded.Contains(id)));
        }

        if (criteria.AnyLineOfBusinessTermIds.Count > 0)
        {
            var wanted = criteria.AnyLineOfBusinessTermIds.ToArray();
            query = query.Where(address => address.LineOfBusinessTermIds.Any(id => wanted.Contains(id)));
        }

        if (criteria.NoLineOfBusinessTermIds.Count > 0)
        {
            var excluded = criteria.NoLineOfBusinessTermIds.ToArray();
            query = query.Where(address => !address.LineOfBusinessTermIds.Any(id => excluded.Contains(id)));
        }

        if (criteria.IsActive is { } isActive)
        {
            query = query.Where(address => address.IsActive == isActive);
        }

        if (criteria.IsBusiness is { } isBusiness)
        {
            query = query.Where(address => address.IsBusiness == isBusiness);
        }

        if (criteria.IsCreditor is { } isCreditor)
        {
            query = query.Where(address => address.IsCreditor == isCreditor);
        }

        if (criteria.IsAgent is { } isAgent)
        {
            query = query.Where(address => address.IsAgent == isAgent);
        }

        if (criteria.IsCleaningCompany is { } isCleaningCompany)
        {
            query = query.Where(address => address.IsCleaningCompany == isCleaningCompany);
        }

        if (criteria.IsShippingCompany is { } isShippingCompany)
        {
            query = query.Where(address => address.IsShippingCompany == isShippingCompany);
        }

        if (criteria.IsAirline is { } isAirline)
        {
            query = query.Where(address => address.IsAirline == isAirline);
        }

        return query;
    }

    /// <summary>Die Wörter der freien Suche; höchstens acht, damit die Abfrage überschaubar bleibt.</summary>
    private static IEnumerable<string> Words(string? text) =>
        (text ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(8);

    private static string? Text(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Contains(string value) => "%" + Escape(value) + "%";

    /// <summary>Macht die Platzhalter der Suche in einer Eingabe wörtlich.</summary>
    private static string Escape(string value) =>
        value
            .Replace(EscapeCharacter, EscapeCharacter + EscapeCharacter, StringComparison.Ordinal)
            .Replace("%", EscapeCharacter + "%", StringComparison.Ordinal)
            .Replace("_", EscapeCharacter + "_", StringComparison.Ordinal);
}
