using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.Modules.Warehouse.Tests.Wms.Serials;

/// <summary>
/// Leser der Angleichung im Speicher: Kundenartikel, Bestand und Seriennummern kommen von aussen (wie
/// <c>WmsSerialAlignReader</c>: genau die Zellen, erst dann begrenzt; Herkunft WMS, Art Seriennummer, Zustand 1 oder 2,
/// mit Fach; letzte Bewegung = jüngste Journalzeile).
/// </summary>
internal sealed class FakeSerialAlignReader(
    Func<IEnumerable<SerialItemFact>> items,
    Func<IEnumerable<StockFact>> stock,
    Func<IEnumerable<SerialNumber>> serials) : IWmsSerialAlignReader
{
    /// <summary>Grösster Block eines Aufrufs.</summary>
    public int MaxPerCall { get; private set; }

    public int Calls { get; private set; }

    /// <summary>So viele Seriennummern hat <see cref="ListInStockAsync"/> insgesamt geliefert.</summary>
    public int CandidateRows { get; private set; }

    /// <summary>Wird bei jedem Lesen aufgerufen (z. B. um zu prüfen, ob es in der Klammer geschieht).</summary>
    public Action? OnRead { get; set; }

    /// <summary>Wird vor dem Lesen der Seriennummern aufgerufen (Änderung zwischen Liste und Kandidaten).</summary>
    public Action? BeforeCandidates { get; set; }

    public Task<IReadOnlyList<SerialItemFact>> GetItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        Track(itemIds.Count);
        return Task.FromResult<IReadOnlyList<SerialItemFact>>(items().Where(item => itemIds.Contains(item.ItemId)).ToList());
    }

    public Task<IReadOnlyList<StockFact>> ListStockAsync(IReadOnlyCollection<SerialAlignCell> cells, CancellationToken cancellationToken)
    {
        Track(cells.Count);
        var wanted = cells.ToHashSet();
        return Task.FromResult<IReadOnlyList<StockFact>>(stock()
            .Select(fact => (Cell: new SerialAlignCell(fact.ItemId, fact.LocationId), fact.Quantity))
            .Where(pair => wanted.Contains(pair.Cell))
            .GroupBy(pair => pair.Cell)
            .Select(group => new StockFact(group.Key.ItemId, group.Key.LocationId, group.Sum(pair => pair.Quantity)))
            .ToList());
    }

    public Task<IReadOnlyList<SerialCountFact>> CountInStockAsync(IReadOnlyCollection<SerialAlignCell> cells, CancellationToken cancellationToken)
    {
        Track(cells.Count);
        return Task.FromResult<IReadOnlyList<SerialCountFact>>(InCells(cells)
            .GroupBy(serial => new SerialAlignCell(serial.ItemId, serial.LocationId!.Value.Value))
            .Select(group => new SerialCountFact(group.Key.ItemId, group.Key.LocationId, group.Count()))
            .ToList());
    }

    public Task<IReadOnlyList<SerialAlignCandidate>> ListInStockAsync(IReadOnlyCollection<SerialAlignCell> cells, int maxRows, CancellationToken cancellationToken)
    {
        BeforeCandidates?.Invoke();
        Track(cells.Count);
        var found = InCells(cells)
            .OrderBy(serial => serial.Id.Value)
            .Take(maxRows + 1)
            .Select(serial => new SerialAlignCandidate(
                serial.Id.Value,
                serial.Number,
                serial.ItemId,
                serial.LocationId!.Value.Value,
                serial.JournalEntries.Count == 0 ? null : serial.JournalEntries.Max(entry => entry.CreatedAt)))
            .ToList();
        CandidateRows += found.Count;
        return Task.FromResult<IReadOnlyList<SerialAlignCandidate>>(found);
    }

    // Wie die Abfrage des echten Lesers: genau die Zellen, nicht das Kreuzprodukt aus Artikeln und Fächern.
    private IEnumerable<SerialNumber> InCells(IReadOnlyCollection<SerialAlignCell> cells)
    {
        var wanted = cells.ToHashSet();
        return serials().Where(serial => serial.Origin == DataOrigin.Wms
            && serial.Kind == SerialKind.Serial
            && serial.IsInStock
            && serial.LocationId is { } at
            && wanted.Contains(new SerialAlignCell(serial.ItemId, at.Value)));
    }

    private void Track(int count)
    {
        OnRead?.Invoke();
        Calls++;
        MaxPerCall = Math.Max(MaxPerCall, count);
        if (count > WmsSerialLimits.ChunkSize)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "Höchstens 500 je Aufruf.");
        }
    }
}

/// <summary>Klammer der Ausführung im Speicher: führt die Arbeit aus und merkt sich, ob gerade in ihr gearbeitet wird.</summary>
internal sealed class FakeAlignGuard : IWmsSerialAlignGuard
{
    public int Entered { get; private set; }

    public int Failed { get; private set; }

    public bool Inside { get; private set; }

    public async Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        Entered++;
        Inside = true;
        try
        {
            var result = await work(cancellationToken);
            if (result.IsFailed)
            {
                Failed++;
            }

            return result;
        }
        finally
        {
            Inside = false;
        }
    }
}

/// <summary>Nummernkreis der Etiketten im Speicher (WR-25): je Lagerkunde fortlaufend, höchstens 1000 je Aufruf.</summary>
internal sealed class FakeWmsCounter : IWmsCounter
{
    private readonly Dictionary<int, long> _last = [];

    public List<(int ClientNumber, int Count)> Calls { get; } = [];

    public Task<IReadOnlyList<string>> ReserveSerialLabelsAsync(int clientNumber, int count, CancellationToken cancellationToken)
    {
        if (count < 1 || count > WmsCounterKeys.MaxSerialLabels)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "1 bis 1000 Nummern je Aufruf.");
        }

        Calls.Add((clientNumber, count));
        var start = _last.GetValueOrDefault(clientNumber);
        _last[clientNumber] = start + count;
        return Task.FromResult<IReadOnlyList<string>>(
            Enumerable.Range(1, count).Select(index => SerialLabelNumber.Format(clientNumber, start + index)).ToList());
    }
}
