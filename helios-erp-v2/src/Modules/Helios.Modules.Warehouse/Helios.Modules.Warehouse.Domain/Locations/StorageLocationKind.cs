namespace Helios.Modules.Warehouse.Domain.Locations;

/// <summary>
/// Art eines Lagerorts (Altsystem <c>tblWarehouseMapping.intType</c> 1 bis 6, <c>XW:1029-1034</c>;
/// Entwurf «Lager» 3.1). Der Bestand (Typ 7 im Original) ist kein Ort, sondern <c>StockBalance</c>.
/// </summary>
public enum StorageLocationKind
{
    /// <summary>Lagerhaus: Wurzel des Baums, gehört einem Bereich.</summary>
    Warehouse = 1,

    /// <summary>Stockwerk unter einem Lagerhaus.</summary>
    Floor = 2,

    /// <summary>Gestell unter einem Stockwerk.</summary>
    Rack = 3,

    /// <summary>Fach unter einem Gestell; trägt Bestand, Freigaben und die Kennzeichen OZL/ZFL.</summary>
    Bin = 4,

    /// <summary>Container: in einem Fach eingelagert oder «nicht im Lager».</summary>
    Container = 5,

    /// <summary>Palettenplatz/Liftvan: in einem Fach oder Container eingelagert oder «nicht im Lager».</summary>
    Liftvan = 6,
}
