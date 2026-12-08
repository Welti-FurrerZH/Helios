using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Domain.Stock;

/// <summary>
/// Bestände und Bewegungen (Entwurf «Lager» 8.3). Bestände werden verfolgt geladen (Buchen),
/// Bewegungen nur angehängt; gespeichert wird einmal je Befehl über <c>IUnitOfWork</c>.
/// </summary>
public interface IStockRepository
{
    /// <summary>Bestände an den Orten (höchstens 500 Orte je Aufruf).</summary>
    Task<IReadOnlyList<StockBalance>> ListAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default);

    /// <summary>Welche der Orte Bestand ungleich 0 haben (höchstens 500 Orte je Aufruf), ohne Verfolgung.</summary>
    async Task<IReadOnlySet<StorageLocationId>> LocationsWithStockAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default) =>
        (await ListAtAsync(locationIds, ct).ConfigureAwait(false))
            .Where(balance => balance.Quantity != 0m)
            .Select(balance => balance.LocationId)
            .ToHashSet();

    /// <summary>Alle Bestände eines Artikels.</summary>
    Task<IReadOnlyList<StockBalance>> ListOfItemAsync(Guid itemId, CancellationToken ct = default);

    /// <summary>Bestände der Artikel (höchstens 500 Artikel je Aufruf; <c>GetItemStock</c>, 6.5).</summary>
    Task<IReadOnlyList<StockBalance>> ListOfItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct = default);

    /// <summary>Der Bestand des Artikels am Ort; <c>null</c> ohne Bestand.</summary>
    Task<StockBalance?> FindAsync(StorageLocationId locationId, Guid itemId, CancellationToken ct = default);

    /// <summary>Eine Buchung mit diesem Vorgang besteht schon (R-L35).</summary>
    Task<bool> BookingExistsAsync(Guid bookingId, CancellationToken ct = default);

    /// <summary>Die Bewegungen eines Vorgangs in Zeilenfolge (R-L35).</summary>
    Task<IReadOnlyList<StockMovement>> ListBookingAsync(Guid bookingId, CancellationToken ct = default);

    /// <summary>Verfolgt: die ältesten offenen Nachmeldungen an den Auftrag (höchstens <paramref name="take"/>, 1 bis 500).</summary>
    Task<IReadOnlyList<StockMovement>> ListPendingSyncAsync(int take, CancellationToken ct = default);

    /// <summary>Neue Bestandszeile.</summary>
    void Add(StockBalance balance);

    /// <summary>Entfernt eine leere Bestandszeile hart (R-L23).</summary>
    void Remove(StockBalance balance);

    /// <summary>Hängt eine Bewegung an.</summary>
    void Add(StockMovement movement);
}
