using Helios.Modules.Warehouse.Domain.Counters;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;

/// <summary>Datenzugriff auf die Läufe des Mietverlaufs (Entwurf Mietkonto 3.4, 8.3).</summary>
internal sealed class RentHistoryRepository(
    WarehouseDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IRentHistoryRepository
{
    private DbSet<RentHistoryRun> Runs => context.Set<RentHistoryRun>();

    public async Task<RentHistoryRun?> GetByIdAsync(RentHistoryRunId id, CancellationToken cancellationToken = default) =>
        Runs.Local.FirstOrDefault(run => run.Id == id && !run.IsDeleted)
        ?? await Runs.FirstOrDefaultAsync(run => run.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(RentHistoryRun entity, CancellationToken cancellationToken = default) =>
        await Runs.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(RentHistoryRun entity) => RentalModelBuilding.UpdateTracked(context, entity);

    /// <summary>Löschen ist ein Soft Delete.</summary>
    public void Remove(RentHistoryRun entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.MarkDeleted(clock.UtcNow, RentalModelBuilding.Actor(currentUser));
    }

    public async Task<bool> ExistsAsync(RentHistoryRunId id, CancellationToken cancellationToken = default) =>
        Runs.Local.Any(run => run.Id == id && !run.IsDeleted)
        || await Runs.AnyAsync(run => run.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<RentHistoryRun?> FindByDateAsync(DateOnly runDate, CancellationToken cancellationToken = default) =>
        Runs.Local.FirstOrDefault(run => run.RunDate == runDate && !run.IsDeleted)
        ?? await Runs.FirstOrDefaultAsync(run => run.RunDate == runDate, cancellationToken).ConfigureAwait(false);

    public async Task<RentHistoryRun?> GetWithEntriesAsync(RentHistoryRunId id, CancellationToken cancellationToken = default)
    {
        var run = await Runs.Include(r => r.Entries).FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false);
        return run ?? Runs.Local.FirstOrDefault(r => r.Id == id && !r.IsDeleted);
    }

    public async Task<IReadOnlyList<RentHistoryRun>> ListForExportAsync(
        IReadOnlyCollection<long> exportKeys,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(exportKeys);
        var result = new Dictionary<RentHistoryRunId, RentHistoryRun>();
        foreach (var chunk in RentalModelBuilding.InChunks(exportKeys.Where(key => key > 0)))
        {
            // Index ux_rent_history_entries_export_key (tenant_id, export_key); nur die genannten Einträge.
            var runs = await Runs
                .Include(run => run.Entries.Where(entry => chunk.Contains(entry.ExportKey)))
                .Where(run => run.Entries.Any(entry => chunk.Contains(entry.ExportKey)))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var run in runs)
            {
                result[run.Id] = run;
            }
        }

        return [.. result.Values];
    }
}

/// <summary>Datenzugriff auf die Transfers von Mietartikeln (Entwurf 3.5, 8.3).</summary>
internal sealed class RentTransferRepository(
    WarehouseDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IRentTransferRepository
{
    private DbSet<RentTransfer> Transfers => context.Set<RentTransfer>();

    public async Task<RentTransfer?> GetByIdAsync(RentTransferId id, CancellationToken cancellationToken = default) =>
        Transfers.Local.FirstOrDefault(transfer => transfer.Id == id && !transfer.IsDeleted)
        ?? await Transfers.FirstOrDefaultAsync(transfer => transfer.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(RentTransfer entity, CancellationToken cancellationToken = default) =>
        await Transfers.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(RentTransfer entity) => RentalModelBuilding.UpdateTracked(context, entity);

    /// <summary>Löschen ist ein Soft Delete.</summary>
    public void Remove(RentTransfer entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.MarkDeleted(clock.UtcNow, RentalModelBuilding.Actor(currentUser));
    }

    public async Task<bool> ExistsAsync(RentTransferId id, CancellationToken cancellationToken = default) =>
        Transfers.Local.Any(transfer => transfer.Id == id && !transfer.IsDeleted)
        || await Transfers.AnyAsync(transfer => transfer.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<RentTransfer?> GetWithStepsAsync(RentTransferId id, CancellationToken cancellationToken = default)
    {
        var transfer = await Transfers.Include(t => t.Steps).FirstOrDefaultAsync(t => t.Id == id, cancellationToken).ConfigureAwait(false);
        return transfer ?? Transfers.Local.FirstOrDefault(t => t.Id == id && !t.IsDeleted);
    }
}

/// <summary>
/// Schlüssel der Projektbuchungen (R-54; Gesamtplan 3.3): Zähler <c>rent-export-key</c> in
/// <c>warehouse_counters</c>; die Untergrenze ist der grösste vergebene Schlüssel des Mandanten, auch gelöschter
/// Einträge (Index <c>ux_rent_history_entries_export_key</c>). Den alten Stand <c>xst_AutoId</c> setzt die
/// Übernahme (Paket MU).
/// </summary>
/// <remarks>
/// Der Zähler des Lagerkerns vergibt je Anweisung höchstens <see cref="WarehouseCounterStore.MaxCount"/>
/// Nummern; ein Lauf des Mietverlaufs braucht bis zu 200'000. Mehr Schlüssel werden in Blöcken in einer
/// Transaktion reserviert: Die erste Anweisung sperrt die Zeile des Zählers bis zum Ende der Transaktion, die
/// Blöcke schliessen so lückenlos aneinander an (<see cref="ReserveInBlocksAsync"/> prüft es). Eine schon
/// offene Transaktion des Kontexts wird mitbenutzt.
/// </remarks>
internal sealed class RentExportKeyCounter(WarehouseDbContext context, WarehouseCounterStore store) : IRentExportKeyCounter
{
    /// <summary>Höchstens so viele Schlüssel je Anweisung (Grenze des Zählers des Lagerkerns).</summary>
    internal const int BlockSize = WarehouseCounterStore.MaxCount;

    public async Task<long> ReserveAsync(int count, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant kann kein Schlüssel der Projektbuchung vergeben werden.");
        }

        var highest = await context.Set<RentHistoryEntry>()
            .IgnoreQueryFilters()
            .Where(entry => entry.TenantId == tenantId)
            .MaxAsync(entry => (long?)entry.ExportKey, cancellationToken)
            .ConfigureAwait(false) ?? 0L;

        Task<long> Block(int size, CancellationToken token) =>
            store.ReserveAsync(WarehouseCounterKeys.RentExportKey, highest, size, token);

        if (count <= BlockSize || context.Database.CurrentTransaction is not null)
        {
            return await ReserveInBlocksAsync(count, BlockSize, Block, cancellationToken).ConfigureAwait(false);
        }

        var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var first = await ReserveInBlocksAsync(count, BlockSize, Block, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return first;
        }
        finally
        {
            // Ohne Abschluss nimmt das Freigeben die Transaktion zurück.
            await transaction.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Reserviert <paramref name="count"/> fortlaufende Nummern in Blöcken zu höchstens
    /// <paramref name="blockSize"/> und gibt die erste zurück.
    /// </summary>
    /// <param name="count">Anzahl, ab 1.</param>
    /// <param name="blockSize">Höchstens so viele je Aufruf von <paramref name="reserve"/>, ab 1.</param>
    /// <param name="reserve">Reserviert einen Block und gibt seine erste Nummer zurück.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <exception cref="InvalidOperationException">Ein Block schliesst nicht an den vorigen an.</exception>
    internal static async Task<long> ReserveInBlocksAsync(
        int count,
        int blockSize,
        Func<int, CancellationToken, Task<long>> reserve,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(blockSize, 1);
        ArgumentNullException.ThrowIfNull(reserve);

        var size = Math.Min(count, blockSize);
        var first = await reserve(size, cancellationToken).ConfigureAwait(false);
        var next = first + size;
        for (var remaining = count - size; remaining > 0; remaining -= size)
        {
            size = Math.Min(remaining, blockSize);
            var start = await reserve(size, cancellationToken).ConfigureAwait(false);
            if (start != next)
            {
                throw new InvalidOperationException(
                    $"Die Schlüssel der Projektbuchungen sind nicht fortlaufend: erwartet {next}, erhalten {start}.");
            }

            next = start + size;
        }

        return first;
    }
}
