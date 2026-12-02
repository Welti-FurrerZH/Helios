namespace Helios.Modules.Warehouse.Domain.Stock;

/// <summary>Art einer Lagerbewegung (Altsystem <c>intMoveType</c>, A08 2.3; Entwurf «Lager» 3.3).</summary>
public enum StockMovementKind
{
    /// <summary>Einlagerung: Ziel + Menge.</summary>
    Inbound = 1,

    /// <summary>Auslagerung: Quelle − Menge.</summary>
    Outbound = 2,

    /// <summary>Umlagerung: Quelle − Menge, Ziel + Menge (R-L24).</summary>
    Transfer = 3,
}

/// <summary>Herkunft einer Lagerbewegung (neu; Entwurf «Lager» 3.3).</summary>
public enum StockMovementOrigin
{
    /// <summary>Maske «Lager».</summary>
    Mask = 1,

    /// <summary>Handscanner (später mit dem WMS).</summary>
    Scanner = 2,

    /// <summary>Korrektur aus der Inventur (R-L44).</summary>
    Inventory = 3,

    /// <summary>Übernahme aus dem Altsystem.</summary>
    Migration = 9,
}

/// <summary>Stand der Nachmeldung an den Auftrag (Entwurf «Lager» 3.3, 3.6; V S-2).</summary>
public enum SyncState
{
    /// <summary>Nichts nachzumelden (ohne Auftrag, Übernahme).</summary>
    None = 0,

    /// <summary>Offen: der Abgleich meldet sie (erneut).</summary>
    Pending = 1,

    /// <summary>Vom Auftrag übernommen.</summary>
    Done = 2,

    /// <summary>Vom Auftrag abgelehnt (Regelname in <c>SyncNote</c>).</summary>
    Rejected = 3,
}
