namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>Herkunft einer Seriennummer bzw. Journalzeile (Entwurf «WMS-Kern» E-4, E-5): Datenbank der Übernahme.</summary>
public enum DataOrigin
{
    /// <summary>ERP (Artikel des Moduls Artikel, Mietmaterial).</summary>
    Erp = 1,

    /// <summary>WMS (Kundenartikel).</summary>
    Wms = 2,
}

/// <summary>Art einer Zeile in <c>serial_numbers</c> (E-5).</summary>
public enum SerialKind
{
    /// <summary>Seriennummer eines Stücks.</summary>
    Serial = 1,

    /// <summary>Artikelcode eines Mengenartikels: bestimmt nur den Artikel, nie den Ort (WR-24).</summary>
    ItemCode = 2,
}

/// <summary>Zustand einer Seriennummer (3.14; Altsystem <c>intStatus</c>).</summary>
public enum SerialState
{
    /// <summary>Erfasst, nicht an Lager.</summary>
    Captured = 0,

    /// <summary>An Lager (freie Einlagerung, Umlagerungs-Eingang).</summary>
    InStock = 1,

    /// <summary>An Lager über Auftrag (WMS) bzw. nach Rücknahme vom Kunden (ERP).</summary>
    InStockReturned = 2,

    /// <summary>Ausgelagert auf Auftrag bzw. beim Kunden.</summary>
    Issued = 3,

    /// <summary>Entsorgt.</summary>
    Disposed = 4,

    /// <summary>Nur im Journal: wieder eingelagert nach Entsorgung oder Verkauf (ERP).</summary>
    Reactivated = 5,

    /// <summary>Verkauft (ERP, <c>IRentSerialNumbers.MarkSoldAsync</c>).</summary>
    Sold = 6,

    /// <summary>Unterwegs zwischen Umlagerungs-Ausgang und -Eingang.</summary>
    InTransit = 7,
}

/// <summary>Bewegung einer Journalzeile der Seriennummern (3.6).</summary>
public enum SerialMove
{
    /// <summary>Erfasst.</summary>
    Captured = 0,

    /// <summary>Eingang.</summary>
    Inbound = 1,

    /// <summary>Ausgang.</summary>
    Outbound = 2,

    /// <summary>Umlagerung.</summary>
    Relocation = 3,
}

/// <summary>Art eines Buchungsvorgangs des WMS (3.8; WR-21).</summary>
public enum WmsBookingKind
{
    /// <summary>Erfassen (Zustand 0).</summary>
    Register = 1,

    /// <summary>Einlagern frei.</summary>
    Store = 2,

    /// <summary>Entsorgen.</summary>
    Dispose = 3,

    /// <summary>Umlagern, Ausgang.</summary>
    RelocateOut = 4,

    /// <summary>Umlagern, Eingang.</summary>
    RelocateIn = 5,

    /// <summary>Auslagern auf Auftrag.</summary>
    IssueForOrder = 6,

    /// <summary>Einlagern auf Auftrag.</summary>
    ReceiveForOrder = 7,

    /// <summary>Umlagern in einem Schritt (nur Handbuchung, WR-93).</summary>
    Relocate = 8,

    /// <summary>
    /// Angleichung der Seriennummern an den Bestand (nur <c>AlignSerialStock</c>, WR-97, C-097): fehlende Seriennummern
    /// neu an Lager (0 → 1), überzählige ausgebucht (1, 2 → 4); bucht keinen Bestand.
    /// </summary>
    AlignStock = 9,
}

/// <summary>Bearbeitungsstand einer Kundenartikel-Zeile (E-3).</summary>
public enum WmsProcessingState
{
    /// <summary>Offen.</summary>
    Open = 15,

    /// <summary>In Bearbeitung (gesperrt am Gerät).</summary>
    InProgress = 21,

    /// <summary>Abgeschlossen.</summary>
    Completed = 25,
}

/// <summary>Richtung einer Bearbeitung am Gerät bzw. einer Kundenartikel-Zeile.</summary>
public enum WmsDirection
{
    /// <summary>Auslagern (Lieferung).</summary>
    Issue = 1,

    /// <summary>Einlagern (Rücknahme).</summary>
    Receipt = 2,
}

/// <summary>Herkunft eines Lagerauftrags (3.9).</summary>
public enum WmsOrderSource
{
    /// <summary>Schnellerfassung.</summary>
    QuickEntry = 1,

    /// <summary>Kundenportal.</summary>
    Portal = 2,

    /// <summary>Maske «Auftrag».</summary>
    Mask = 3,

    /// <summary>Übernahme aus dem Altsystem.</summary>
    Migration = 9,
}

/// <summary>Stand einer Umlagerung (3.8, 3.14).</summary>
public enum WmsRelocationState
{
    /// <summary>Offen (Ausgang gebucht, Eingang fehlt ganz oder teilweise).</summary>
    Open = 1,

    /// <summary>Abgeschlossen.</summary>
    Closed = 2,
}

/// <summary>Art eines abgelegten Dokuments einer Etappe (3.9).</summary>
public enum WmsTaskDocumentKind
{
    /// <summary>Lieferschein WMS.</summary>
    DeliveryNote = 1,

    /// <summary>Anhang aus dem Portal.</summary>
    PortalAttachment = 2,
}
