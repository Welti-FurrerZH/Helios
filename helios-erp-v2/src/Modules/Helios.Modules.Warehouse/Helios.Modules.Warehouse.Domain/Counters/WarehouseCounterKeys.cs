namespace Helios.Modules.Warehouse.Domain.Counters;

/// <summary>
/// Schlüssel der Tabelle <c>warehouse.warehouse_counters</c> (Gesamtplan 3.3, G-W08): je Schlüssel
/// vergibt genau ein Bereich Nummern.
/// </summary>
public static class WarehouseCounterKeys
{
    /// <summary>Längster zulässiger Schlüssel (Spalte <c>key varchar(100)</c>).</summary>
    public const int MaxLength = 100;

    /// <summary>«Inventar ID» der Inventurläufe (Lager-Inventur, Übernahme).</summary>
    public const string InventoryNumber = "inventory-number";

    /// <summary>Exportschlüssel der Mietkonto-Läufe.</summary>
    public const string RentExportKey = "rent-export-key";

    /// <summary>Eindeutige Nummer der Kundengüter.</summary>
    public const string GoodsUnique = "goods-unique";

    /// <summary>Etikettennummer der Kundengüter je Kunde: «goods-label:‹Kunden-Id›:object» bzw. «:crate» (höchstens 55 Zeichen).</summary>
    /// <param name="customerId">Der Kunde.</param>
    /// <param name="isCrate">Kiste statt Objekt.</param>
    public static string GoodsLabel(Guid customerId, bool isCrate)
    {
        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("Der Zähler der Etiketten braucht einen Kunden.", nameof(customerId));
        }

        return $"goods-label:{customerId:D}:{(isCrate ? "crate" : "object")}";
    }
}
