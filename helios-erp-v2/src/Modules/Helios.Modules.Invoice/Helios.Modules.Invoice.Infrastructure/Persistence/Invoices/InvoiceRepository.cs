using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>
/// Datenzugriff auf Rechnungen. Mandanten- und Löschfilter sind im Modell hinterlegt und gelten für
/// jede Abfrage ausser <see cref="FindByLegacyIdAsync"/>.
/// </summary>
internal sealed class InvoiceRepository(
    InvoiceDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IInvoiceRepository
{
    /// <summary>Höchstzahl Ids je Aufruf einer gebündelten Abfrage (V K-2).</summary>
    public const int MaxIdsPerCall = 200;

    private DbSet<InvoiceDocument> Invoices => context.Set<InvoiceDocument>();

    /// <summary>Nur der Kopf (mit dem Übergabesatz); verfolgt.</summary>
    public Task<InvoiceDocument?> GetByIdAsync(InvoiceDocumentId id, CancellationToken cancellationToken = default) =>
        Invoices.FirstOrDefaultAsync(invoice => invoice.Id == id, cancellationToken);

    public async Task AddAsync(InvoiceDocument entity, CancellationToken cancellationToken = default) =>
        await Invoices.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Geladene Rechnungen werden von EF Core verfolgt; nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(InvoiceDocument entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Invoices.Update(entity);
        }
    }

    /// <summary>
    /// Löscht logisch und nur einen Entwurf: Das Aggregat lehnt Status 40 und 45 ab (R-70, F-10) und
    /// entfernt die Akonto-Abzüge (R-78). Die Positionen bleiben als Historie an der gelöschten Rechnung.
    /// </summary>
    public void Remove(InvoiceDocument entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.MarkDeleted();
        entity.MarkDeleted(clock.UtcNow, Actor(currentUser));
    }

    public Task<bool> ExistsAsync(InvoiceDocumentId id, CancellationToken cancellationToken = default) =>
        Invoices.AnyAsync(invoice => invoice.Id == id, cancellationToken);

    public Task<InvoiceDocument?> GetWithLinesAsync(InvoiceDocumentId id, CancellationToken ct = default) =>
        WithLines(Invoices).FirstOrDefaultAsync(invoice => invoice.Id == id, ct);

    public async Task<IReadOnlyList<InvoiceDocument>> ListDraftsAsync(CancellationToken ct = default) =>
        await WithLines(Invoices.AsNoTracking())
            .Where(invoice => invoice.Status == InvoiceStatus.Draft)
            .OrderBy(invoice => invoice.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<InvoiceDocument>> ListFinalizedSinceAsync(DateTimeOffset since, CancellationToken ct = default)
    {
        var from = since.ToUniversalTime();
        return await WithLines(Invoices.AsNoTracking())
            .Where(invoice => invoice.Status == InvoiceStatus.Final && !invoice.IsLegacy && invoice.FinalizedAt >= from)
            .OrderBy(invoice => invoice.FinalizedAt)
            .ThenBy(invoice => invoice.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InvoiceDocument>> ListWithLinesAsync(IReadOnlyCollection<InvoiceDocumentId> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        var result = new List<InvoiceDocument>(ids.Count);
        foreach (var chunk in ids.Distinct().Chunk(MaxIdsPerCall))
        {
            var wanted = chunk.ToList();
            result.AddRange(await WithLines(Invoices.AsNoTracking())
                .Where(invoice => wanted.Contains(invoice.Id))
                .ToListAsync(ct)
                .ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyList<InvoiceJournalEntry>> ListJournalAsync(InvoiceDocumentId id, CancellationToken ct = default) =>
        await context.Set<InvoiceJournalEntry>()
            .AsNoTracking()
            .Where(entry => entry.InvoiceId == id)
            .OrderByDescending(entry => entry.At)
            .ThenByDescending(entry => entry.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public Task<InvoiceDocument?> FindByLegacyIdAsync(int legacyId, CancellationToken ct = default) =>
        LegacyQuery(context.CurrentTenantId, legacyId).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<InvoiceDocumentId>> ListDeletedDraftIdsAsync(DateTimeOffset deletedFrom, DateTimeOffset deletedBefore, int skip, int limit, CancellationToken ct = default) =>
        limit <= 0
            ? []
            : await DeletedDraftIdsQuery(context.CurrentTenantId, deletedFrom.ToUniversalTime(), deletedBefore.ToUniversalTime(), Math.Max(0, skip), limit)
                .ToListAsync(ct)
                .ConfigureAwait(false);

    /// <summary>
    /// Gelöschte Entwürfe in einem Zeitraum (Nachzug N1, Abgleich 5.10 b), seitenweise in fester Ordnung
    /// (Nachbesserung N1). Ohne den Löschfilter des Modells; der Mandant wird ausdrücklich eingeschränkt.
    /// Neuer Index empfohlen: <c>(tenant_id, deleted_at) WHERE is_deleted</c>; bis dahin über
    /// <c>(tenant_id, status)</c>.
    /// </summary>
    internal IQueryable<InvoiceDocumentId> DeletedDraftIdsQuery(Guid tenantId, DateTimeOffset deletedFrom, DateTimeOffset deletedBefore, int skip, int limit) =>
        Invoices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(invoice => invoice.TenantId == tenantId
                && invoice.IsDeleted
                && invoice.Status == InvoiceStatus.Draft
                && invoice.DeletedAt >= deletedFrom
                && invoice.DeletedAt < deletedBefore)
            .OrderBy(invoice => invoice.DeletedAt)
            .ThenBy(invoice => invoice.Id)
            .Skip(skip)
            .Take(limit)
            .Select(invoice => invoice.Id);

    /// <summary>
    /// Die Rechnung mit dem Schlüssel des Altsystems, auch eine gelöschte. Ohne die Filter des Modells
    /// werden der Mandant und das Löschkennzeichen der Unterzeilen ausdrücklich eingeschränkt: Eine im
    /// Nachbau entfernte (weich gelöschte) Zeile, Periode, MwSt.-Summe oder ein entfernter Abzug darf
    /// nicht wieder ins Aggregat geraten.
    /// </summary>
    internal IQueryable<InvoiceDocument> LegacyQuery(Guid tenantId, int legacyId) =>
        Invoices
            .IgnoreQueryFilters()
            .IgnoreAutoIncludes()
            .Where(invoice => invoice.TenantId == tenantId && invoice.LegacyId == legacyId)
            .Include(invoice => invoice.Lines.Where(line => !line.IsDeleted))
            .ThenInclude(line => line.Periods.Where(period => !period.IsDeleted))
            .Include(invoice => invoice.VatTotals.Where(total => !total.IsDeleted))
            .Include(invoice => invoice.AdvanceDeductions.Where(deduction => !deduction.IsDeleted))
            .Include(invoice => invoice.LedgerExport)
            .AsSplitQuery();

    /// <summary>Der Name für die Audit-Spalten: der angemeldete Benutzer, sonst der Systembenutzer.</summary>
    internal static string Actor(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;

    /// <summary>
    /// Zeilen (mit ihren Mietperioden), MwSt.-Summen und Akonto-Abzüge; je Sammlung eine eigene Abfrage,
    /// damit sich die Zeilen nicht vervielfachen.
    /// </summary>
    internal static IQueryable<InvoiceDocument> WithLines(IQueryable<InvoiceDocument> query) =>
        query
            .Include(invoice => invoice.Lines)
            .Include(invoice => invoice.VatTotals)
            .Include(invoice => invoice.AdvanceDeductions)
            .AsSplitQuery();
}
