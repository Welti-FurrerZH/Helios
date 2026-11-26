using Helios.Modules.Address.Domain.Countries;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Address.Infrastructure.Persistence.Countries;

/// <summary>
/// Lesezugriff auf Länder. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten für
/// <see cref="ListAsync"/>; die beiden anderen Abfragen heben sie auf und schränken den
/// Mandanten selbst ein. Alle Abfragen lesen ohne Verfolgung: Länder werden hier nie gespeichert.
/// </summary>
internal sealed class CountryRepository(AddressDbContext context) : ICountryRepository
{
    private DbSet<Country> Items => context.Set<Country>();

    public async Task<IReadOnlyList<Country>> ListAsync(CancellationToken cancellationToken = default) =>
        await Items.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Country>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default)
    {
        var tenantId = context.CurrentTenantId;
        return await Items
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(country => country.TenantId == tenantId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<Country?> FindIncludingDeletedAsync(CountryId id, CancellationToken cancellationToken = default)
    {
        var tenantId = context.CurrentTenantId;
        return Items
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(country => country.TenantId == tenantId && country.Id == id, cancellationToken);
    }
}
