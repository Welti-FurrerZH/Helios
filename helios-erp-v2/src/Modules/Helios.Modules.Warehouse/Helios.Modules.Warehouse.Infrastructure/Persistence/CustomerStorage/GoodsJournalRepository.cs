using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;

/// <summary>
/// Datenzugriff auf das Güterjournal (Entwurf Kundenlager 8.2): nur anhängen und korrigieren (Valuta, Text);
/// gelöscht wird nie.
/// </summary>
internal sealed class GoodsJournalRepository(WarehouseDbContext context) : IGoodsJournalRepository
{
    private DbSet<GoodsJournalEntry> Entries => context.Set<GoodsJournalEntry>();

    public async Task<GoodsJournalEntry?> GetByIdAsync(GoodsJournalEntryId id, CancellationToken cancellationToken = default) =>
        LocalEntry(id) ?? await Entries.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(GoodsJournalEntry entity, CancellationToken cancellationToken = default) =>
        await Entries.AddAsync(entity, cancellationToken).ConfigureAwait(false);

    public void Update(GoodsJournalEntry entity) => CustomerStorageModelBuilding.UpdateTracked(context, entity);

    /// <summary>Das Güterjournal wird nur angehängt (Gesamtplan 2.1); Löschen ist ein Programmfehler.</summary>
    public void Remove(GoodsJournalEntry entity) =>
        throw new InvalidOperationException("Zeilen des Güterjournals werden nie gelöscht.");

    public async Task<bool> ExistsAsync(GoodsJournalEntryId id, CancellationToken cancellationToken = default) =>
        LocalEntry(id) is not null || await Entries.AnyAsync(entry => entry.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<GoodsJournalEntry>> FindManyAsync(IReadOnlyCollection<GoodsJournalEntryId> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new Dictionary<GoodsJournalEntryId, GoodsJournalEntry>();
        foreach (var chunk in CustomerStorageModelBuilding.InChunks(ids.Where(id => !id.IsEmpty)))
        {
            var loaded = await Entries.Where(entry => chunk.Contains(entry.Id)).ToListAsync(ct).ConfigureAwait(false);
            foreach (var entry in loaded.Concat(Entries.Local.Where(entry => chunk.Contains(entry.Id))))
            {
                result.TryAdd(entry.Id, entry);
            }
        }

        return result.Values
            .Where(entry => !entry.IsDeleted)
            .OrderBy(entry => entry.MovedAt)
            .ThenBy(entry => entry.Id.Value)
            .ToList();
    }

    private GoodsJournalEntry? LocalEntry(GoodsJournalEntryId id) =>
        Entries.Local.FirstOrDefault(entry => entry.Id == id && !entry.IsDeleted);
}
