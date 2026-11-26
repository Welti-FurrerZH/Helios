using System.Globalization;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Customer.Infrastructure.Persistence.Customers;

/// <summary>
/// Datenzugriff auf Kunden. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten für
/// jede Abfrage ausser <see cref="FindIncludingDeletedAsync"/> und <see cref="NextNumberAsync"/>.
/// </summary>
internal sealed class CustomerEntryRepository(
    CustomerDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ICustomerEntryRepository
{
    /// <summary>Zeichen, das in Suchmustern die Platzhalter «%» und «_» wörtlich macht.</summary>
    private const string EscapeCharacter = "\\";

    private DbSet<CustomerEntry> Items => context.Set<CustomerEntry>();

    public Task<CustomerEntry?> GetByIdAsync(CustomerEntryId id, CancellationToken cancellationToken = default) =>
        Items.FirstOrDefaultAsync(customer => customer.Id == id, cancellationToken);

    public async Task AddAsync(CustomerEntry entity, CancellationToken cancellationToken = default) =>
        await Items.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Geladene Kunden werden von EF Core verfolgt; geänderte Felder erkennt es selbst.
    /// Nur eine nicht verfolgte Instanz muss angehängt werden.
    /// </summary>
    public void Update(CustomerEntry entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Items.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete: Die Zeile bleibt als Historie erhalten.</summary>
    public void Remove(CustomerEntry entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<bool> ExistsAsync(CustomerEntryId id, CancellationToken cancellationToken = default) =>
        Items.AnyAsync(customer => customer.Id == id, cancellationToken);

    public async Task<CustomerSearchResult> SearchAsync(
        CustomerSearchCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Apply(Items.AsNoTracking(), criteria);

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0)
        {
            return new CustomerSearchResult([], 0);
        }

        var items = await query
            .OrderBy(customer => customer.Name)
            .ThenBy(customer => customer.Number)
            .ThenBy(customer => customer.Id)
            .Skip(Math.Max(0, skip))
            .Take(Math.Max(1, take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new CustomerSearchResult(items, total);
    }

    public Task<CustomerEntry?> FindIncludingDeletedAsync(CustomerEntryId id, CancellationToken cancellationToken = default)
    {
        // Ohne die Filter des Modells muss der Mandant hier ausdrücklich eingeschränkt werden.
        // Nur lesen: Diese Instanz (auch eine gelöschte) soll nie versehentlich gespeichert werden.
        var tenantId = context.CurrentTenantId;
        return Items
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(customer => customer.TenantId == tenantId && customer.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerEntry>> ListByIdsIncludingDeletedAsync(
        IReadOnlyCollection<CustomerEntryId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        // Eine Abfrage für alle Ids. Ohne die Filter des Modells muss der Mandant ausdrücklich
        // eingeschränkt werden; nur lesen wie bei FindIncludingDeletedAsync.
        var tenantId = context.CurrentTenantId;
        var wanted = ids.Distinct().ToList();
        return await Items
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(customer => customer.TenantId == tenantId && wanted.Contains(customer.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> NextNumberAsync(CancellationToken cancellationToken = default)
    {
        // Auch gelöschte Kunden zählen: Ihre Nummer wird nicht neu vergeben, die Buchhaltung kennt sie.
        var tenantId = context.CurrentTenantId;
        var highest = await Items
            .IgnoreQueryFilters()
            .Where(customer => customer.TenantId == tenantId)
            .MaxAsync(customer => (int?)customer.Number, cancellationToken)
            .ConfigureAwait(false);

        return checked((highest ?? 0) + 1);
    }

    public Task<bool> AnyInGroupAsync(CustomerGroupId groupId, CancellationToken cancellationToken = default) =>
        Items.AnyAsync(customer => customer.GroupId == groupId, cancellationToken);

    private static IQueryable<CustomerEntry> Apply(IQueryable<CustomerEntry> query, CustomerSearchCriteria criteria)
    {
        // Freie Suche: jedes Wort muss im Namen vorkommen oder Kunden- oder Adressnummer sein.
        foreach (var word in Words(criteria.Text))
        {
            var pattern = "%" + Escape(word) + "%";
            if (int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                query = query.Where(customer =>
                    customer.Number == number
                    || customer.AddressNumber == number
                    || EF.Functions.ILike(customer.Name, pattern, EscapeCharacter));
            }
            else
            {
                query = query.Where(customer => EF.Functions.ILike(customer.Name, pattern, EscapeCharacter));
            }
        }

        if (criteria.GroupId is { } groupId)
        {
            query = query.Where(customer => customer.GroupId == groupId);
        }

        if (criteria.TypeNumber is { } typeNumber)
        {
            query = query.Where(customer => customer.TypeNumber == typeNumber);
        }

        if (criteria.DepartmentId is { } departmentId)
        {
            query = query.Where(customer => customer.DepartmentId == departmentId);
        }

        if (criteria.AddressId is { } addressId)
        {
            query = query.Where(customer => customer.AddressId == addressId);
        }

        if (criteria.IsActive is { } isActive)
        {
            query = query.Where(customer => customer.IsActive == isActive);
        }

        if (criteria.IsBlocked is { } isBlocked)
        {
            query = query.Where(customer => customer.IsBlocked == isBlocked);
        }

        return query;
    }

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
