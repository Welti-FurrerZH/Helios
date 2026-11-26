namespace Helios.Modules.Tablet.Domain;

/// <summary>
/// Regelnamen der Schnittstelle (Entwurf 8.3) und der Warnungen beim Verbuchen (4.7). Warnungen
/// tragen nur den Regelnamen, nie Inhalte der Datei (Namen, Stunden, Texte).
/// </summary>
public static class TabletRules
{
    /// <summary>Die Schnittstelle ist ausgeschaltet (<c>Enabled</c> oder Richtung).</summary>
    public const string TransferDisabled = "tablet.transfer.disabled";

    /// <summary>Die Etappe ist nicht zur Übertragung markiert (<c>TransferStatus</c> ungleich 1, XR-01).</summary>
    public const string TransferNotMarked = "tablet.transfer.not_marked";

    /// <summary>Die Etappe erfüllt XR-01 nicht (Status, Tafel, Zuteilungen, Dossier).</summary>
    public const string TransferNotScheduled = "tablet.transfer.not_scheduled";

    /// <summary>Kein Teamleiter mit Personalnummer (XR-04).</summary>
    public const string TransferNoLeader = "tablet.transfer.no_leader";

    /// <summary>Die Etappe ist abgeschlossen (<c>TransferStatus</c> ab 54, XR-03).</summary>
    public const string TransferFinished = "tablet.transfer.finished";

    /// <summary>Für die Etappe ist bereits eine Datei unterwegs (5.2).</summary>
    public const string TransferPending = "tablet.transfer.pending";

    /// <summary>Im Ordner liegt eine Datei, die Helios nicht geschrieben hat (5.4, 7.2).</summary>
    public const string TransferForeignWriter = "tablet.transfer.foreign_writer";

    /// <summary>Die Etappe der Rückdatei ist nicht zu finden (XR-33).</summary>
    public const string ReturnUnknownTask = "tablet.return.unknown_task";

    /// <summary><c>comp_id</c> der Rückdatei ist nicht die eigene Firma (XR-32).</summary>
    public const string ReturnForeignCompany = "tablet.return.foreign_company";

    /// <summary>Die Rückdatei ist kein lesbares <c>EXPORT</c>-Dokument.</summary>
    public const string ReturnUnreadable = "tablet.return.unreadable";

    /// <summary>Ein Fahrzeugschlüssel läge auf oder über 100 000 (XR-16).</summary>
    public const string KeysVehicleRange = "tablet.keys.vehicle_range";

    /// <summary>Für eine Schlüsselart ist noch kein Zähler eingerichtet (XR-16).</summary>
    public const string KeysCounterMissing = "tablet.keys.counter_missing";

    /// <summary>Eingabe für eine Hindatei ist ungültig (z. B. leere Kennung).</summary>
    public const string FormatInvalid = "tablet.format.invalid";

    /// <summary>Warnung: Ressource der Position ist unbekannt; die Position wird übersprungen (XR-23).</summary>
    public const string ReturnUnknownResource = "tablet.return.unknown_resource";

    /// <summary>Warnung: Artikel der Materialzeile ist unbekannt; übersprungen (XR-28).</summary>
    public const string ReturnUnknownItem = "tablet.return.unknown_item";

    /// <summary>Warnung: Die Zuteilung aus <c>ITEM_ID</c> gibt es nicht mehr; die Ressource kam aus <c>DESCRIPTION2</c> (XF-14).</summary>
    public const string ReturnAssignmentMissing = "tablet.return.assignment_missing";

    /// <summary>Warnung: Eine Zahl war nicht lesbar (XF-10).</summary>
    public const string ReturnNumberUnreadable = "tablet.return.number_unreadable";

    /// <summary>Warnung: Eine Zeit war nicht lesbar und wurde weggelassen (XF-10).</summary>
    public const string ReturnTimeUnreadable = "tablet.return.time_unreadable";

    /// <summary>Warnung: Eine Zeit über Mitternacht (<c>1.00:00:00</c>) gilt als 23:59:59 (XF-10).</summary>
    public const string ReturnTimeCapped = "tablet.return.time_capped";

    /// <summary>Warnung: Die Ist-Zeile ist verrechnet oder an den Lohn übertragen und bleibt unverändert (XR-25, A-093).</summary>
    public const string ReturnRowLocked = "tablet.return.row_locked";

    /// <summary>Warnung: Dieselbe Ressource kommt in der Datei mehrfach; nur die erste Zeile gilt.</summary>
    public const string ReturnDuplicateResource = "tablet.return.duplicate_resource";

    /// <summary>Warnung: Eine Unterschrift ist kein gültiges Base64 und wird nicht gespeichert.</summary>
    public const string ReturnSignatureUnreadable = "tablet.return.signature_unreadable";

    /// <summary>Warnung: Der Dateityp eines Anhangs ist unbekannt; abgelegt als <c>.bin</c> (XF-18).</summary>
    public const string ReturnAttachmentUnknownType = "tablet.return.attachment_unknown_type";

    /// <summary>Warnung: Unbekannte Art einer Position (<c>POSTYPE_ID</c>); übersprungen.</summary>
    public const string ReturnPositionTypeUnknown = "tablet.return.position_type_unknown";

    /// <summary>Warnung: Ein Element nennt eine andere <c>ORDER_ID</c> als das <c>ORDER</c> der Datei; übersprungen.</summary>
    public const string ReturnOrderMismatch = "tablet.return.order_mismatch";
}

/// <summary>
/// Werte von <c>OrderTask.TransferStatus</c> (Modul Auftrag, Entwurf 3.5). Das Modul Tablet setzt nur
/// 5, 9 und 54 und nur über den Port <c>ITabletOrderWriter</c>.
/// </summary>
public static class TabletTransferStatuses
{
    /// <summary>Nicht markiert.</summary>
    public const int None = 0;

    /// <summary>T: zur Übertragung markiert.</summary>
    public const int Marked = 1;

    /// <summary>P: Hindatei geschrieben («in Portal», XR-12).</summary>
    public const int InPortal = 5;

    /// <summary>G: automatisch geschlossen (XR-14).</summary>
    public const int AutoClosed = 9;

    /// <summary>X: abgelehnt (tot, nur Legende).</summary>
    public const int Rejected = 10;

    /// <summary>A: wird ausgeführt (tot, nur Legende).</summary>
    public const int InProgress = 50;

    /// <summary>F: abgeschlossen, Rückdatei verbucht (XR-26).</summary>
    public const int Finished = 54;
}
