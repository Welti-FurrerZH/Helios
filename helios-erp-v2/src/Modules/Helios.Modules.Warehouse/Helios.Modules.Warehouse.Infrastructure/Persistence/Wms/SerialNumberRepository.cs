using System.Globalization;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Seriennummern und Journal (Entwurf «WMS-Kern» 3.6). Das Journal wird nie mit der Seriennummer geladen; neue Zeilen
// aus SerialNumber.Apply speichert die verfolgte Seriennummer mit.
internal sealed class SerialNumberRepository(WarehouseDbContext context) : ISerialNumberRepository
{
    /// <summary>Höchstens so viele Journalzeilen je Abfrage (Journal einer Seriennummer, Abschnitt des Mietkontos).</summary>
    public const int MaxJournalRows = 5_000;

    /// <summary>
    /// Höchstens so viele Journalzeilen liefert <see cref="ListByRentLinesAsync"/> in einem Aufruf, auch für eine einzige
    /// Zeile des Mietkontos; mehr: Regel <see cref="WmsRuleNames.SerialJournalTooLarge"/> (nie still abgeschnitten).
    /// </summary>
    public const int MaxRentJournalRows = 50_000;

    public Task<SerialNumber?> GetAsync(SerialNumberId id, CancellationToken cancellationToken) =>
        context.Set<SerialNumber>().FirstOrDefaultAsync(serial => serial.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SerialNumber>> GetManyAsync(IReadOnlyCollection<SerialNumberId> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var result = new List<SerialNumber>();
        foreach (var chunk in WmsModelBuilding.InChunks(ids))
        {
            result.AddRange(await context.Set<SerialNumber>()
                .Where(serial => chunk.Contains(serial.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyList<SerialNumber>> FindByNumbersAsync(DataOrigin origin, IReadOnlyCollection<string> numbers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        var cleaned = numbers.Select(WmsValues.Clean).Where(number => number.Length > 0);
        var result = new List<SerialNumber>();
        foreach (var chunk in WmsModelBuilding.InChunks(cleaned))
        {
            // Index ix_serial_numbers_lookup (tenant_id, origin, number) unter nicht gelöschten.
            result.AddRange(await context.Set<SerialNumber>()
                .Where(serial => serial.Origin == origin && chunk.Contains(serial.Number))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return result;
    }

    public Task<SerialNumber?> FindItemCodeAsync(Guid itemId, CancellationToken cancellationToken) =>
        context.Set<SerialNumber>()
            .Where(serial => serial.ItemId == itemId && serial.Kind == SerialKind.ItemCode)
            .OrderBy(serial => serial.CreatedAt)
            .ThenBy(serial => serial.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<SerialNumber>> ListAtLocationsAsync(IReadOnlyCollection<StorageLocationId> locationIds, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        var limit = WmsModelBuilding.Take(take);
        var result = new List<SerialNumber>();
        foreach (var chunk in WmsModelBuilding.InChunks(locationIds))
        {
            var ids = chunk.Select(id => (StorageLocationId?)id).ToArray();
            result.AddRange(await context.Set<SerialNumber>()
                .Where(serial => ids.Contains(serial.LocationId)
                    && (serial.State == SerialState.InStock || serial.State == SerialState.InStockReturned))
                .OrderBy(serial => serial.Number)
                .Take(limit - result.Count)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
            if (result.Count >= limit)
            {
                break;
            }
        }

        return result;
    }

    public Task<IReadOnlyList<SerialJournalEntry>> ListByRentLinesAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken) =>
        ReadRentJournalAsync(rentAccountLineIds, QueryRentJournalAsync, MaxJournalRows, MaxRentJournalRows, cancellationToken);

    /// <summary>
    /// Ein Abschnitt des Journals der Mietkonto-Zeilen in fester Reihenfolge (Seriennummer, Zeit, Id) vor der Grenze;
    /// Index <c>serial_number_journal (rent_account_line_id) WHERE rent_account_line_id IS NOT NULL</c>.
    /// </summary>
    internal Task<List<SerialJournalEntry>> QueryRentJournalAsync(Guid?[] rentAccountLineIds, int take, CancellationToken cancellationToken) =>
        context.Set<SerialJournalEntry>()
            .AsNoTracking()
            .Where(entry => rentAccountLineIds.Contains(entry.RentAccountLineId))
            .OrderBy(entry => entry.SerialNumberId)
            .ThenBy(entry => entry.CreatedAt)
            .ThenBy(entry => entry.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Liest das Journal der Mietkonto-Zeilen vollständig: Abschnitte zu 500 Ids mit höchstens
    /// <paramref name="maxPerQuery"/> Zeilen; liefert ein Abschnitt mehr, wird er geteilt, bis eine einzelne Zeile bis
    /// zur Gesamtgrenze <paramref name="maxTotal"/> liest. Mehr als die Gesamtgrenze: Regel
    /// <see cref="WmsRuleNames.SerialJournalTooLarge"/>. Ergebnis nach Seriennummer, Zeit und Id.
    /// </summary>
    /// <param name="rentAccountLineIds">Zeilen des Mietkontos (leere Ids und Doppel fallen weg).</param>
    /// <param name="query">Abfrage eines Abschnitts: Ids, höchstens so viele Zeilen (in fester Reihenfolge).</param>
    /// <param name="maxPerQuery">Grenze je Abschnitt mit mehreren Ids (<see cref="MaxJournalRows"/>).</param>
    /// <param name="maxTotal">Grenze des ganzen Aufrufs (<see cref="MaxRentJournalRows"/>).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    internal static async Task<IReadOnlyList<SerialJournalEntry>> ReadRentJournalAsync(
        IReadOnlyCollection<Guid> rentAccountLineIds,
        Func<Guid?[], int, CancellationToken, Task<List<SerialJournalEntry>>> query,
        int maxPerQuery,
        int maxTotal,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rentAccountLineIds);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPerQuery, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTotal, maxPerQuery);
        var pending = new Stack<Guid?[]>(WmsModelBuilding
            .InChunks(rentAccountLineIds.Where(id => id != Guid.Empty))
            .Select(chunk => chunk.Select(id => (Guid?)id).ToArray())
            .Reverse());
        var result = new List<SerialJournalEntry>();
        while (pending.TryPop(out var ids))
        {
            var limit = ids.Length == 1 ? maxTotal - result.Count : maxPerQuery;
            var rows = await query(ids, limit + 1, cancellationToken).ConfigureAwait(false);
            if (rows.Count > limit)
            {
                if (ids.Length == 1)
                {
                    throw RentJournalTooLarge(maxTotal);
                }

                var half = ids.Length / 2;
                pending.Push(ids[half..]);
                pending.Push(ids[..half]);
                continue;
            }

            result.AddRange(rows);
            if (result.Count > maxTotal)
            {
                throw RentJournalTooLarge(maxTotal);
            }
        }

        return result
            .OrderBy(entry => entry.SerialNumberId.Value)
            .ThenBy(entry => entry.CreatedAt)
            .ThenBy(entry => entry.Id)
            .ToList();
    }

    private static BusinessRuleViolationException RentJournalTooLarge(int maxTotal) =>
        new(
            WmsRuleNames.SerialJournalTooLarge,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Die Zeilen des Mietkontos haben mehr als {maxTotal} Journalzeilen von Seriennummern; sie werden nicht unvollständig gelesen."));

    public async Task<IReadOnlyList<SerialJournalEntry>> ListJournalAsync(SerialNumberId id, int take, CancellationToken cancellationToken) =>
        await context.Set<SerialJournalEntry>()
            .AsNoTracking()
            .Where(entry => entry.SerialNumberId == id)
            .OrderByDescending(entry => entry.CreatedAt)
            .ThenByDescending(entry => entry.Id)
            .Take(Math.Clamp(take, 1, MaxJournalRows))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<bool> AnyForItemAsync(Guid itemId, CancellationToken cancellationToken) =>
        context.Set<SerialNumber>().AnyAsync(serial => serial.ItemId == itemId && serial.Kind == SerialKind.Serial, cancellationToken);

    public void Add(SerialNumber serialNumber) => context.Set<SerialNumber>().Add(serialNumber);

    public void Update(SerialNumber serialNumber) => WmsModelBuilding.EnsureTracked(context, serialNumber);

    public void AddJournal(SerialJournalEntry entry) => context.Set<SerialJournalEntry>().Add(entry);
}

// Buchungsvorgänge und Umlagerungen (3.8).
internal sealed class WmsBookingRepository(WarehouseDbContext context) : IWmsBookingRepository
{
    public Task<WmsBooking?> FindAsync(Guid bookingId, CancellationToken cancellationToken) =>
        context.Set<WmsBooking>().FirstOrDefaultAsync(booking => booking.BookingId == bookingId, cancellationToken);

    public void Add(WmsBooking booking) => context.Set<WmsBooking>().Add(booking);
}

internal sealed class WmsRelocationRepository(WarehouseDbContext context) : IWmsRelocationRepository
{
    /// <summary>Höchstens so viele offene Umlagerungen je Artikel.</summary>
    public const int MaxOpen = 5_000;

    public async Task<IReadOnlyList<WmsRelocation>> ListOpenAsync(Guid itemId, CancellationToken cancellationToken) =>
        await context.Set<WmsRelocation>()
            .Where(relocation => relocation.State == WmsRelocationState.Open && relocation.ItemId == itemId)
            .OrderBy(relocation => relocation.StartedAt)
            .ThenBy(relocation => relocation.Id)
            .Take(MaxOpen)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<WmsRelocation?> FindOpenBySerialAsync(SerialNumberId serialNumberId, CancellationToken cancellationToken)
    {
        SerialNumberId? id = serialNumberId;
        return context.Set<WmsRelocation>()
            .Where(relocation => relocation.SerialNumberId == id && relocation.State == WmsRelocationState.Open)
            .OrderBy(relocation => relocation.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public void Add(WmsRelocation relocation) => context.Set<WmsRelocation>().Add(relocation);
}
