using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Währung des neuen Systems zu einem <c>intCurrencyID</c> des Altsystems, mit ihren Kursperioden.</summary>
internal sealed record OfferCurrencyTarget(Guid Id, bool IsBaseCurrency, CurrencyDefinition Definition);

/// <summary>Adresse des neuen Systems zu einem <c>intAddrID</c> des Altsystems, mit ihrer Sprache.</summary>
internal sealed record OfferAddressTarget(Guid Id, string Language);

/// <summary>
/// Stammdaten des neuen Systems, auf die Offerten verweisen, nach ihrem Schlüssel des Altsystems;
/// auch gelöschte, damit ein Verweis darauf nicht verloren geht (wie bei den Kunden). Klein genug,
/// um sie einmal je Lauf zu laden.
/// </summary>
internal sealed class OfferMasterData
{
    public required IReadOnlyDictionary<int, Guid> Departments { get; init; }

    /// <summary>Abkürzungen der Bereiche (Beginn der Zählernamen), ohne Leerraum am Rand.</summary>
    public required IReadOnlySet<string> DepartmentAbbreviations { get; init; }

    /// <summary>Sparten (<c>intCompDepBraID</c>).</summary>
    public required IReadOnlyDictionary<int, Guid> Branches { get; init; }

    /// <summary>Benutzer (<c>intUserID</c>); ihre alte Id ist in der ganzen Datenbank eindeutig.</summary>
    public required IReadOnlyDictionary<int, Guid> Users { get; init; }

    public required IReadOnlyDictionary<int, Guid> Countries { get; init; }

    /// <summary>Preislisten ohne die gelöschten (<see cref="LegacyPriceLists.LoadAsync"/>).</summary>
    public required IReadOnlyDictionary<int, Guid> PriceLists { get; init; }

    public required IReadOnlyDictionary<int, OfferCurrencyTarget> Currencies { get; init; }

    /// <summary>MwSt.-Codes (<c>intVATID</c>).</summary>
    public required IReadOnlyDictionary<int, Guid> VatCodes { get; init; }

    public static async Task<OfferMasterData> LoadAsync(IServiceProvider services, Guid tenantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var address = services.GetRequiredService<AddressDbContext>();
        var finance = services.GetRequiredService<FinanceDbContext>();
        var item = services.GetRequiredService<ItemDbContext>();

        var departments = await systemAdmin.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId)
            .Select(department => new { department.Id, department.LegacyId, department.Abbreviation })
            .ToListAsync(cancellationToken);

        var branches = await systemAdmin.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId)
            .SelectMany(department => department.Branches)
            .Where(branch => branch.LegacyId != null)
            .Select(branch => new { branch.Id, LegacyId = branch.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var users = await systemAdmin.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => user.LegacyId != null)
            .Select(user => new { user.Id, LegacyId = user.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var countries = await address.Set<Country>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(country => country.TenantId == tenantId && country.LegacyId != null)
            .Select(country => new { country.Id, LegacyId = country.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        // Die Kursperioden lädt das Modell immer mit (AutoInclude).
        var currencies = await finance.Currencies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(currency => currency.TenantId == tenantId && currency.LegacyId != null)
            .ToListAsync(cancellationToken);

        var vatCodes = await finance.Set<VatCode>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(code => code.TenantId == tenantId && code.LegacyId != null)
            .Select(code => new { code.Id, LegacyId = code.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var userIds = new Dictionary<int, Guid>();
        foreach (var user in users)
        {
            userIds.TryAdd(user.LegacyId, user.Id.Value);
        }

        var currencyTargets = new Dictionary<int, OfferCurrencyTarget>();
        foreach (var currency in currencies)
        {
            currencyTargets.TryAdd(currency.LegacyId!.Value, new OfferCurrencyTarget(currency.Id.Value, currency.IsBaseCurrency, currency));
        }

        return new OfferMasterData
        {
            Departments = departments
                .Where(department => department.LegacyId != null)
                .GroupBy(department => department.LegacyId!.Value)
                .ToDictionary(group => group.Key, group => group.First().Id.Value),
            DepartmentAbbreviations = departments
                .Select(department => department.Abbreviation.Trim())
                .Where(abbreviation => abbreviation.Length > 0)
                .ToHashSet(StringComparer.Ordinal),
            Branches = branches.GroupBy(branch => branch.LegacyId).ToDictionary(group => group.Key, group => group.First().Id.Value),
            Users = userIds,
            Countries = countries.GroupBy(country => country.LegacyId).ToDictionary(group => group.Key, group => group.First().Id.Value),
            PriceLists = await LegacyPriceLists.LoadAsync(item, tenantId, cancellationToken),
            Currencies = currencyTargets,
            VatCodes = vatCodes.GroupBy(code => code.LegacyId).ToDictionary(group => group.Key, group => group.First().Id.Value),
        };
    }
}

/// <summary>
/// Adressen, Kontaktpersonen und Kunden eines Blocks von Offerten. Diese Tabellen sind gross; sie
/// werden je Block nur für die Schlüssel gelesen, die der Block braucht.
/// </summary>
internal sealed class OfferPartyLookups
{
    public required IReadOnlyDictionary<int, OfferAddressTarget> Addresses { get; init; }

    /// <summary>Kontaktpersonen (<c>intAddrDID</c>).</summary>
    public required IReadOnlyDictionary<int, Guid> Contacts { get; init; }

    public required IReadOnlyDictionary<int, Guid> Customers { get; init; }

    public static async Task<OfferPartyLookups> LoadAsync(
        IServiceProvider services,
        Guid tenantId,
        IEnumerable<int> addressIds,
        IEnumerable<int> contactIds,
        IEnumerable<int> customerIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var addressContext = services.GetRequiredService<AddressDbContext>();
        var customerContext = services.GetRequiredService<CustomerDbContext>();

        var wantedAddresses = addressIds.Where(id => id > 0).Distinct().ToList();
        var wantedContacts = contactIds.Where(id => id > 0).Distinct().ToList();
        var wantedCustomers = customerIds.Where(id => id > 0).Distinct().ToList();

        var addresses = new Dictionary<int, OfferAddressTarget>();
        if (wantedAddresses.Count > 0)
        {
            var rows = await addressContext.Set<AddressEntry>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(address => address.TenantId == tenantId && address.LegacyId != null && wantedAddresses.Contains(address.LegacyId!.Value))
                .Select(address => new { address.Id, LegacyId = address.LegacyId!.Value, address.Language })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                addresses.TryAdd(row.LegacyId, new OfferAddressTarget(row.Id.Value, row.Language));
            }
        }

        var contacts = new Dictionary<int, Guid>();
        if (wantedContacts.Count > 0)
        {
            var rows = await addressContext.Set<AddressContact>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(contact => contact.TenantId == tenantId && contact.LegacyId != null && wantedContacts.Contains(contact.LegacyId!.Value))
                .Select(contact => new { contact.Id, LegacyId = contact.LegacyId!.Value })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                contacts.TryAdd(row.LegacyId, row.Id.Value);
            }
        }

        var customers = new Dictionary<int, Guid>();
        if (wantedCustomers.Count > 0)
        {
            var rows = await customerContext.Set<CustomerEntry>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(customer => customer.TenantId == tenantId && customer.LegacyId != null && wantedCustomers.Contains(customer.LegacyId!.Value))
                .Select(customer => new { customer.Id, LegacyId = customer.LegacyId!.Value })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                customers.TryAdd(row.LegacyId, row.Id.Value);
            }
        }

        return new OfferPartyLookups { Addresses = addresses, Contacts = contacts, Customers = customers };
    }
}
