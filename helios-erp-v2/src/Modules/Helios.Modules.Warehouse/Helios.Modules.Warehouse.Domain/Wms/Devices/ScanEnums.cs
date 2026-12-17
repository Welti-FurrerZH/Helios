namespace Helios.Modules.Warehouse.Domain.Wms.Devices;

// Aufzählungen der Scanner-App (Entwurf «Scanner-App» 3.2, 3.3, 3.7, 8.1). Die Zahlen sind fest: Sie stehen in den
// Tabellen wms_scan_drafts.function und wms_barcode_rules.match_kind/transform und in der Oberfläche.

/// <summary>Funktion einer Scanliste (Spalte <c>function</c>; 11 bis 16 frei für F-11).</summary>
public enum ScanFunction
{
    /// <summary>«Hinzufügen»: Seriennummern zu einem Kundenartikel erfassen (WR-S40).</summary>
    AddSerials = 1,

    /// <summary>«Einlagern» (WR-S41).</summary>
    StoreIn = 2,

    /// <summary>«Entsorgen» (WR-S42).</summary>
    Dispose = 3,

    /// <summary>«Umlagern» Ausgang (WR-S43).</summary>
    TransferOut = 4,

    /// <summary>«Umlagern» Eingang (WR-S43).</summary>
    TransferIn = 5,

    /// <summary>«Auftrag Auslagern» (WR-S32 bis WR-S36).</summary>
    OrderIssue = 6,

    /// <summary>«Auftrag Einlagern» (WR-S34 bis WR-S37).</summary>
    OrderReceipt = 7,
}

/// <summary>Symbologie eines Scans (AIM-Kennung oder Angabe des Geräts, WR-S11).</summary>
public enum ScanSymbology
{
    Code128 = 1,
    Code39 = 2,
    QrCode = 3,
    DataMatrix = 4,
    Other = 9,
}

/// <summary>Antwort auf einen Scan (3.7).</summary>
public enum ScanVerdict
{
    /// <summary>In die Liste aufgenommen.</summary>
    Added = 1,

    /// <summary>Menge nötig (Mengenartikel, WR-S21, WR-S22).</summary>
    QuantityRequired = 2,

    /// <summary>Rückfrage nötig (Überbuchen WR-S33, Fremdartikel WR-S34).</summary>
    ConfirmationRequired = 3,

    /// <summary>Lagerplatz gesetzt (WR-S25).</summary>
    TargetSet = 4,

    /// <summary>Artikel gewählt («Hinzufügen», WR-S12).</summary>
    ItemSelected = 5,

    /// <summary>Schon in der Liste (WR-S21, ohne Fehlerton).</summary>
    Duplicate = 6,

    /// <summary>Abgewiesen (mit Regelname, WR-S24).</summary>
    Rejected = 7,
}

/// <summary>Rückfrage zu einem Scan; die App schickt den Scan mit der bestätigten Rückfrage noch einmal.</summary>
public enum ScanConfirmation
{
    None = 0,

    /// <summary>«Möchten Sie den aktuellen Artikel wirklich überbuchen?» (WR-S33).</summary>
    Overbooking = 1,

    /// <summary>«Dieser Artikel ist nicht auf der Bestellung enthalten, möchten Sie ihn dennoch hinzufügen?» (WR-S34).</summary>
    ForeignItem = 2,
}

/// <summary>Stand eines Artikels der Liste beim Auftrag (Farbe wie heute, WR-S32, WR-S37).</summary>
public enum OrderLineState
{
    /// <summary>Offen (weiss).</summary>
    Open = 1,

    /// <summary>Ist = Soll (grün).</summary>
    Complete = 2,

    /// <summary>Überbucht (orange).</summary>
    Over = 3,

    /// <summary>Fremdartikel (orange).</summary>
    Foreign = 4,

    /// <summary>Auftrag Einlagern: zwischengespeichert (grün mit Fach).</summary>
    Committed = 5,
}

/// <summary>Art der Prüfung einer Artikelnummer-Regel (Spalte <c>match_kind</c>, 3.3).</summary>
public enum BarcodeMatchKind
{
    /// <summary>«enthält» (ohne Gross- und Kleinschreibung), geprüft am umgeformten Code.</summary>
    Contains = 1,

    /// <summary>«letzter Teil beginnt mit», geprüft am ursprünglichen Code (drei und mehr Teile).</summary>
    LastSegmentStartsWith = 2,
}

/// <summary>Umformung einer Artikelnummer-Regel (Spalte <c>transform</c>, 3.3).</summary>
public enum BarcodeTransform
{
    None = 0,

    /// <summary>Zweiter Teil + «-» + die ersten zwei Zeichen des letzten Teils (bei drei und mehr Teilen).</summary>
    SecondSegmentAndTwo = 1,
}
