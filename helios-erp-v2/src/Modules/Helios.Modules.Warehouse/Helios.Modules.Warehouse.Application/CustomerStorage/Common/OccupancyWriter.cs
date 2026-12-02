using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Common;

/// <summary>
/// R-KL-19: ersetzt die Belegung (<c>location_occupancies</c>) der betroffenen Orte nach dem aktuellen Stand der
/// Güter derselben Arbeitseinheit – je Gut an Lager eine Zeile mit Kunde, Auftrag, Auftrags-Nr. und Artikel der
/// Lagermiete-Zeile, Menge = Bestand, Quelle 2. Speichert nicht; der Befehl speichert einmal. Der Aufrufer
/// übergibt «von» und «nach» jeder Bewegung (alter und neuer Ort).
/// </summary>
public interface IOccupancyWriter
{
    /// <summary>Ersetzt die Belegung dieser Orte (leere Ids werden übergangen, Doppel einmal).</summary>
    Task ReplaceAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default);
}
