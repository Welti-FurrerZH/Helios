using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;

/// <summary>Eine Journalzeile eines Guts für den Bestand am Stichtag.</summary>
/// <param name="Movement">Typ (1 Einlagerung, 2 Auslagerung, 3 Umlagerung, 5 bis 7 aus den Altdaten).</param>
/// <param name="Quantity">Menge.</param>
/// <param name="ValueDate">Valuta.</param>
/// <param name="MovedAt">Zeitpunkt der Bewegung.</param>
/// <param name="From">«von».</param>
/// <param name="To">«nach».</param>
public sealed record GoodsMovementEntry(
    int Movement,
    decimal Quantity,
    DateOnly ValueDate,
    DateTimeOffset MovedAt,
    StorageLocationId? From,
    StorageLocationId? To);

/// <summary>Bestand eines Guts am Stichtag.</summary>
/// <param name="Quantity">Menge am Stichtag.</param>
/// <param name="IsStored">Menge grösser als 0.</param>
/// <param name="LocationId">Ort der zeitlich letzten Zeile bis zum Stichtag.</param>
public sealed record StoragePosition(decimal Quantity, bool IsStored, StorageLocationId? LocationId);

/// <summary>
/// Bestand eines Guts am Stichtag (Entwurf Kundenlager 4.6; Druck 1 und 2;
/// <c>usp_CUST_LL_InitRentAccountCustWarehouseByDate.sql:446-500</c>).
/// </summary>
public static class GoodsStockAtDate
{
    /// <summary>
    /// Zeilen mit Valuta ≤ Stichtag: Typ 1 +Menge, Typ 2 −Menge, Typ 3 und 5 bis 7 zählen 0 (berichtigt F-KL-13).
    /// Eine Einlagerung mit gesetztem «von» ist die doppelte Einlagerung der Altdaten nach «Speichern» ohne
    /// Ortswechsel (F-KL-08) und zählt 0. Ort = «nach» bzw. bei Typ 2 «von» der zeitlich letzten Zeile.
    /// </summary>
    public static StoragePosition Compute(IEnumerable<GoodsMovementEntry> entries, DateOnly cutoff)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var relevant = entries.Where(e => e.ValueDate <= cutoff).ToList();
        var quantity = 0m;
        foreach (var entry in relevant)
        {
            quantity += entry.Movement switch
            {
                (int)GoodsMovement.StoreIn when entry.From is null => entry.Quantity,
                (int)GoodsMovement.Remove => -entry.Quantity,
                _ => 0m,
            };
        }

        var last = relevant.OrderBy(e => e.MovedAt).LastOrDefault();
        var location = last is null
            ? null
            : last.Movement == (int)GoodsMovement.Remove ? last.From : last.To ?? last.From;
        return new StoragePosition(quantity, quantity > 0m, location);
    }
}
