using System.Globalization;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Project.Infrastructure.Persistence.Dossiers;

/// <summary>
/// Datenzugriff auf Dossiers. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten für
/// jede Abfrage ausser denen, die gelöschte Dossiers ausdrücklich verlangen; dort wird der Mandant
/// von Hand eingeschränkt.
/// </summary>
internal sealed class DossierRepository(
    ProjectDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IDossierRepository
{
    /// <summary>Zeichen, das in Suchmustern die Platzhalter «%» und «_» wörtlich macht.</summary>
    private const string EscapeCharacter = "\\";

    /// <summary>Stellen einer Dossiernummer nach dem heutigen Aufbau (<c>2JJMMSSNNN</c>).</summary>
    private const int NumberDigits = 10;

    private DbSet<Dossier> Dossiers => context.Set<Dossier>();

    /// <summary>Das Dossier wird von EF Core verfolgt; geänderte Felder erkennt es beim Speichern selbst.</summary>
    public Task<Dossier?> GetByIdAsync(DossierId id, CancellationToken cancellationToken = default) =>
        Dossiers.FirstOrDefaultAsync(dossier => dossier.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(DossierId id, CancellationToken cancellationToken = default) =>
        Dossiers.AnyAsync(dossier => dossier.Id == id, cancellationToken);

    public async Task AddAsync(Dossier entity, CancellationToken cancellationToken = default) =>
        await Dossiers.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(Dossier entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Dossiers.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete (die Maske bietet es nicht an; nur Datenpflege).</summary>
    public void Remove(Dossier entity)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        entity.MarkDeleted(clock.UtcNow, actor);
    }

    public Task<Dossier?> FindIncludingDeletedAsync(DossierId id, CancellationToken cancellationToken = default)
    {
        var tenantId = context.CurrentTenantId;
        return Dossiers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(dossier => dossier.TenantId == tenantId && dossier.Id == id, cancellationToken);
    }

    public async Task<(IReadOnlyList<Dossier> Items, int TotalCount)> SearchAsync(
        DossierSearchCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = Apply(Dossiers.AsNoTracking(), criteria);

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0)
        {
            return ([], 0);
        }

        var items = await query
            .OrderByDescending(dossier => dossier.Number.HasValue)
            .ThenByDescending(dossier => dossier.Number)
            .ThenByDescending(dossier => dossier.CreatedOn)
            .ThenByDescending(dossier => dossier.Id)
            .Skip(Math.Max(0, skip))
            .Take(Math.Max(1, take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return (items, total);
    }

    public async Task<IReadOnlyList<Dossier>> ListByIdsAsync(
        IReadOnlyCollection<DossierId> ids,
        bool includeDeleted,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        var wanted = ids.Distinct().ToList();
        var source = includeDeleted ? Unfiltered() : Dossiers.AsNoTracking();
        return await source
            .Where(dossier => wanted.Contains(dossier.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Dossier>> ListByQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default) =>
        await Dossiers
            .AsNoTracking()
            .Where(dossier => dossier.QuotationId == quotationId)
            .OrderByDescending(dossier => dossier.Number.HasValue)
            .ThenByDescending(dossier => dossier.Number)
            .ThenByDescending(dossier => dossier.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Dossier>> ListChangedSinceAsync(
        DateTimeOffset since,
        int skip,
        int take,
        CancellationToken cancellationToken = default) =>
        await Unfiltered()
            .Where(dossier => (dossier.ModifiedAt ?? dossier.CreatedAt) >= since)
            .OrderBy(dossier => dossier.ModifiedAt ?? dossier.CreatedAt)
            .ThenBy(dossier => dossier.Id)
            .Skip(Math.Max(0, skip))
            .Take(Math.Max(1, take))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Alle Dossiers des Mandanten, auch gelöschte; nicht verfolgt.</summary>
    private IQueryable<Dossier> Unfiltered()
    {
        // Ohne die Filter des Modells muss der Mandant ausdrücklich eingeschränkt werden.
        var tenantId = context.CurrentTenantId;
        return Dossiers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(dossier => dossier.TenantId == tenantId);
    }

    private static IQueryable<Dossier> Apply(IQueryable<Dossier> query, DossierSearchCriteria criteria)
    {
        if (criteria.Ids is { } ids)
        {
            var wanted = ids.Distinct().ToList();
            query = query.Where(dossier => wanted.Contains(dossier.Id));
        }

        if (criteria.DepartmentId is { } departmentId)
        {
            query = query.Where(dossier => dossier.DepartmentId == departmentId);
        }

        if (criteria.BranchId is { } branchId)
        {
            query = criteria.IncludeWithoutBranch
                ? query.Where(dossier => dossier.BranchId == branchId || dossier.BranchId == null)
                : query.Where(dossier => dossier.BranchId == branchId);
        }

        if (criteria.NumberFrom is { } numberFrom)
        {
            query = query.Where(dossier => dossier.Number >= numberFrom);
        }

        if (criteria.NumberTo is { } numberTo)
        {
            query = query.Where(dossier => dossier.Number <= numberTo);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Name))
        {
            var pattern = "%" + Escape(criteria.Name.Trim()) + "%";
            query = query.Where(dossier => EF.Functions.ILike(dossier.Name1, pattern, EscapeCharacter));
        }

        if (criteria.CustomerIds is { Count: > 0 } customerIds)
        {
            var wanted = customerIds.Distinct().Select(id => (Guid?)id).ToList();
            query = query.Where(dossier => wanted.Contains(dossier.CustomerId));
        }

        if (criteria.ResponsibleUserId is { } responsibleUserId)
        {
            query = query.Where(dossier => dossier.ResponsibleUserId == responsibleUserId);
        }

        if (criteria.ConsultantUserId is { } consultantUserId)
        {
            query = query.Where(dossier => dossier.ConsultantUserId == consultantUserId);
        }

        if (criteria.IsActive is { } isActive)
        {
            query = query.Where(dossier => dossier.IsActive == isActive);
        }

        if (criteria.OpenOn is { } openOn)
        {
            // Wie das Original: Abschlussdatum leer oder nicht vor heute (usp_PROJ_GetProjectList.sql:283-288).
            query = query.Where(dossier => dossier.ClosingDate == null || dossier.ClosingDate >= openOn);
        }

        foreach (var word in Words(criteria.Text))
        {
            query = ApplyWord(query, word);
        }

        return query;
    }

    /// <summary>
    /// Ein Wort der freien Suche: Teiltext einer Bezeichnung oder des Kundennamens; aus Ziffern (mit
    /// oder ohne Punkte) zusätzlich der Anfang der Dossiernummer, die ganze Nummer oder die Kundennummer.
    /// </summary>
    private static IQueryable<Dossier> ApplyWord(IQueryable<Dossier> query, string word)
    {
        var pattern = "%" + Escape(word) + "%";
        var digits = word.Replace(".", string.Empty, StringComparison.Ordinal);
        if (digits.Length is < 1 or > NumberDigits || !digits.All(char.IsAsciiDigit))
        {
            return query.Where(dossier =>
                EF.Functions.ILike(dossier.Name1, pattern, EscapeCharacter)
                || EF.Functions.ILike(dossier.Name2, pattern, EscapeCharacter)
                || EF.Functions.ILike(dossier.Name3, pattern, EscapeCharacter)
                || EF.Functions.ILike(dossier.CustomerName, pattern, EscapeCharacter));
        }

        var value = long.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        var scale = 1L;
        for (var i = digits.Length; i < NumberDigits; i++)
        {
            scale *= 10;
        }

        // Anfang einer zehnstelligen Nummer: «2261104» trifft 2261104000 bis 2261104999.
        var from = value * scale;
        var to = from + scale - 1;

        if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var customerNumber))
        {
            return query.Where(dossier =>
                (dossier.Number >= from && dossier.Number <= to)
                || dossier.Number == value
                || dossier.CustomerNumber == customerNumber
                || EF.Functions.ILike(dossier.Name1, pattern, EscapeCharacter)
                || EF.Functions.ILike(dossier.Name2, pattern, EscapeCharacter)
                || EF.Functions.ILike(dossier.Name3, pattern, EscapeCharacter)
                || EF.Functions.ILike(dossier.CustomerName, pattern, EscapeCharacter));
        }

        return query.Where(dossier =>
            (dossier.Number >= from && dossier.Number <= to)
            || dossier.Number == value
            || EF.Functions.ILike(dossier.Name1, pattern, EscapeCharacter)
            || EF.Functions.ILike(dossier.Name2, pattern, EscapeCharacter)
            || EF.Functions.ILike(dossier.Name3, pattern, EscapeCharacter)
            || EF.Functions.ILike(dossier.CustomerName, pattern, EscapeCharacter));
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
