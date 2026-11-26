using Helios.Modules.Invoice.Domain.Series;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Series;

/// <summary>
/// Datenzugriff auf die Läufe der Serienfakturierung. Mandanten- und Löschfilter sind im Modell
/// hinterlegt; die Zeilen eines Laufs werden immer mitgeladen.
/// </summary>
internal sealed class InvoiceSeriesRunRepository(
    InvoiceDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IInvoiceSeriesRunRepository
{
    private DbSet<InvoiceSeriesRun> Runs => context.Set<InvoiceSeriesRun>();

    public Task<InvoiceSeriesRun?> GetByIdAsync(InvoiceSeriesRunId id, CancellationToken cancellationToken = default) =>
        Runs.FirstOrDefaultAsync(run => run.Id == id, cancellationToken);

    public async Task AddAsync(InvoiceSeriesRun entity, CancellationToken cancellationToken = default) =>
        await Runs.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    /// <summary>Geladene Läufe werden von EF Core verfolgt; nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(InvoiceSeriesRun entity)
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            Runs.Update(entity);
        }
    }

    /// <summary>Löschen ist ein Soft Delete.</summary>
    public void Remove(InvoiceSeriesRun entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.MarkDeleted(clock.UtcNow, InvoiceRepository.Actor(currentUser));
    }

    public Task<bool> ExistsAsync(InvoiceSeriesRunId id, CancellationToken cancellationToken = default) =>
        Runs.AnyAsync(run => run.Id == id, cancellationToken);

    public Task<InvoiceSeriesRun?> FindOpenAsync(Guid dossierId, DateOnly periodEndDate, CancellationToken ct = default) =>
        Runs.FirstOrDefaultAsync(
            run => run.DossierId == dossierId && run.PeriodEndDate == periodEndDate && run.State == InvoiceSeriesRunState.Open,
            ct);

    public async Task<(IReadOnlyList<InvoiceSeriesRun> Items, int TotalCount)> SearchAsync(
        InvoiceSeriesRunFilter filter,
        int skip,
        int take,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var query = Runs.AsNoTracking();
        if (filter.DossierIds is { } dossierIds)
        {
            if (dossierIds.Count == 0)
            {
                return ([], 0);
            }

            var wanted = dossierIds.Distinct().ToList();
            query = query.Where(run => wanted.Contains(run.DossierId));
        }

        if (filter.PeriodEndFrom is { } from)
        {
            query = query.Where(run => run.PeriodEndDate >= from);
        }

        if (filter.PeriodEndTo is { } to)
        {
            query = query.Where(run => run.PeriodEndDate <= to);
        }

        if (filter.State is { } state)
        {
            query = query.Where(run => run.State == state);
        }

        if (filter.ResponsibleUserId is { } responsibleUserId)
        {
            query = query.Where(run => run.ResponsibleUserId == responsibleUserId);
        }

        var total = await query.CountAsync(ct).ConfigureAwait(false);
        if (total == 0)
        {
            return ([], 0);
        }

        var items = await query
            .OrderByDescending(run => run.PeriodEndDate)
            .ThenByDescending(run => run.Id)
            .Skip(Math.Max(0, skip))
            .Take(Math.Clamp(take, 1, InvoiceReadStore.MaxPageSize))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return (items, total);
    }
}
