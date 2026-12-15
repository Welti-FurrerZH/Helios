namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Regelnamen der Handbuchung der Kundenartikel (Entwurf «WMS-Kern» 4.12, Paket WH) und der zwei vorgeschalteten
/// Schritte vor <c>BookStock</c> (WR-98) und vor <c>BookInventoryCorrections</c> (VW-5). Die Regelnamen des
/// Buchungsdienstes und des Kerns (<c>WmsRuleNames</c>: <c>wms.serial.*</c>, <c>wms.source.required</c>, <c>wms.stock.*</c>,
/// <c>wms.task.*</c>, <c>wms.line.*</c>) gelten unverändert.
/// </summary>
public static class WmsDeskRuleNames
{
    /// <summary>Kein Lagerkunde gewählt.</summary>
    public const string ClientRequired = "wms.desk.client_required";

    /// <summary>Der Artikel ist kein aktiver, nicht gelöschter Kundenartikel des Lagerkunden (WR-92).</summary>
    public const string ItemUnavailable = "wms.desk.item_unavailable";

    /// <summary>Ein Kundenartikel mit Seriennummern ohne Seriennummern (WR-91).</summary>
    public const string SerialsRequired = "wms.desk.serials_required";

    /// <summary>Ein Mengenartikel mit Seriennummern (WR-91).</summary>
    public const string SerialsNotAllowed = "wms.desk.serials_not_allowed";

    /// <summary>Die Menge weicht von der Anzahl der Seriennummern ab (WR-91).</summary>
    public const string QuantityMismatch = "wms.desk.quantity_mismatch";

    /// <summary>Die Menge ist nicht grösser als 0 oder hat mehr als zwei Nachkommastellen (WR-91).</summary>
    public const string QuantityInvalid = "wms.desk.quantity_invalid";

    /// <summary>Eine Seriennummer steht mehrfach in der Buchung (WR-91).</summary>
    public const string SerialDuplicate = "wms.desk.serial_duplicate";

    /// <summary>Kundenartikel und Fach (umlagern: Fachpaar) stehen schon in einer anderen Zeile (WR-92).</summary>
    public const string LineDuplicate = "wms.desk.line_duplicate";

    /// <summary>Mehr als <see cref="WmsDeskLimits.MaxSerials"/> Seriennummern in einer Buchung (WR-90).</summary>
    public const string TooManySerials = "wms.desk.too_many_serials";

    /// <summary>Das Ziel fehlt (Einlagern, Umlagern; WR-92).</summary>
    public const string TargetRequired = "wms.desk.target_required";

    /// <summary>Die Beschreibung fehlt oder ist länger als 1'000 Zeichen (WR-92).</summary>
    public const string DescriptionRequired = "wms.desk.description_required";

    /// <summary>Der Ort ist kein eingelagertes, nicht gelöschtes Fach eines WMS-Lagerhauses (WR-94).</summary>
    public const string LocationNotWms = "wms.desk.location_not_wms";

    /// <summary>Der Ort liegt ausserhalb des Sichtbereichs des Benutzers (WR-94).</summary>
    public const string LocationOutOfScope = "wms.desk.location_out_of_scope";

    /// <summary>Quelle und Ziel sind dasselbe Fach (WR-94).</summary>
    public const string SameLocation = "wms.desk.same_location";

    /// <summary>Umlagern lässt sich nicht auf einen Lagerauftrag buchen (WR-93).</summary>
    public const string TaskNotAllowed = "wms.desk.task_not_allowed";

    /// <summary>Die Etappe gehört nicht zum Lagerkunden der Buchung (WR-93).</summary>
    public const string TaskWrongClient = "wms.desk.task_wrong_client";

    /// <summary>Die Etappe hat mehr als <see cref="WmsDeskLimits.MaxTaskLines"/> offene Zeilen der Richtung (WR-93).</summary>
    public const string TaskTooLarge = "wms.desk.task_too_large";

    /// <summary>Warnung: Die Richtung der Etappe ist abgeschlossen (WR-93).</summary>
    public const string TaskClosedDirection = "wms.desk.task_closed_direction";

    /// <summary>
    /// Der Buchende hat die Etappe schon in der anderen Richtung angenommen (Nachprüfung W5): Die Handbuchung verlegt die
    /// Sperre nicht stillschweigend, sonst gingen deren Zeilen von 21 auf 15 und ihre Scanliste bliebe stehen.
    /// </summary>
    public const string TaskLockedOtherDirection = "wms.desk.task_locked_other_direction";

    /// <summary>Warnung: Die Seriennummer wird neu erfasst (Vorprüfung mit «neue Seriennummern erfassen», WR-47).</summary>
    public const string SerialRegistered = "wms.serial.registered";

    /// <summary>Der Befehl <c>BookStock</c> von LB bucht keinen Kundenartikel (WR-98).</summary>
    public const string BookingWmsItem = "warehouse.booking.wms_item";

    /// <summary>Die Inventur verbucht keinen Kundenartikel mit Seriennummern (VW-5).</summary>
    public const string InventoryWmsSerialItem = "warehouse.inventory.wms_serial_item";
}
