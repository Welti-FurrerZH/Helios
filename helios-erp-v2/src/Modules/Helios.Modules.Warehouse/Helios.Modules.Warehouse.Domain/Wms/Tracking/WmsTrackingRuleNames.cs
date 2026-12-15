namespace Helios.Modules.Warehouse.Domain.Wms.Tracking;

/// <summary>
/// Regelnamen des Trackings (<c>wms.tracking.&lt;regel&gt;</c>; Entwurf «WMS-Tracking» 8.2). Die Domäne meldet sie in
/// <see cref="WmsTrackingResult"/> bzw. <see cref="Rules.TrackingCaptureVerdict"/>; die Anwendung gibt sie als
/// Metadatum <c>rule</c> weiter (<c>WmsTrackingErrors</c>).
/// </summary>
public static class WmsTrackingRuleNames
{
    /// <summary>WR-T58: Etappe nicht gefunden, gelöscht oder nicht eindeutig.</summary>
    public const string TaskNotFound = "wms.tracking.task_not_found";

    /// <summary>WR-T58: Der Auftrag der Etappe ist kein Lagerauftrag (ohne Lagerkunde).</summary>
    public const string NotAStorageOrder = "wms.tracking.not_a_storage_order";

    /// <summary>WR-T59: Seriennummer unbekannt oder gelöscht.</summary>
    public const string SerialUnknown = "wms.tracking.serial_unknown";

    /// <summary>WR-T64: Mengenartikel unbekannt oder gelöscht.</summary>
    public const string ItemUnknown = "wms.tracking.item_unknown";

    /// <summary>WR-T59: Der Artikel der Seriennummer gehört einem anderen Lagerkunden.</summary>
    public const string SerialWrongClient = "wms.tracking.serial_wrong_client";

    /// <summary>WR-T59: Der Artikel hat keinen Lagerkunden (Berichtigung TF-05).</summary>
    public const string ItemWithoutClient = "wms.tracking.item_without_client";

    /// <summary>WR-T60: Einlagerung einer Seriennummer, die schon an Lager ist.</summary>
    public const string SerialInStock = "wms.tracking.serial_in_stock";

    /// <summary>WR-T60: Auslagerung einer Seriennummer, die nicht auf dieser Etappe ausgelagert ist (Rückfrage).</summary>
    public const string SerialNotOnTask = "wms.tracking.serial_not_on_task";

    /// <summary>WR-T60, WR-T63: Stück ohne Position der Richtung (Rückfrage «Fremdartikel»).</summary>
    public const string ForeignItem = "wms.tracking.foreign_item";

    /// <summary>WR-T51: Stufe ausserhalb des Bereichs der Richtung (Berichtigung TF-07).</summary>
    public const string StageOutOfRange = "wms.tracking.stage_out_of_range";

    /// <summary>WR-T55 bis WR-T57: Stufe nicht wählbar.</summary>
    public const string StageNotSelectable = "wms.tracking.stage_not_selectable";

    /// <summary>WR-T52: Grundstufe 20 bzw. 30 schreibt nur die Buchung (Berichtigung TF-03).</summary>
    public const string BaseStageReserved = "wms.tracking.base_stage_reserved";

    /// <summary>WR-T64: Menge nicht grösser als 0, mit mehr als zwei Nachkommastellen oder bei Seriennummern nicht 1.</summary>
    public const string QuantityInvalid = "wms.tracking.quantity_invalid";

    /// <summary>WR-T64: Artikel mit Seriennummernpflicht nur über Seriennummern (Berichtigung TF-04).</summary>
    public const string SerialRequired = "wms.tracking.serial_required";

    /// <summary>WR-T64: Artikel ohne Seriennummern nur über Menge.</summary>
    public const string QuantityRequired = "wms.tracking.quantity_required";

    /// <summary>WR-T62: Das Stück ist auf dieser Stufe schon erfasst (kein Fehler).</summary>
    public const string AlreadyRecorded = "wms.tracking.already_recorded";

    /// <summary>WR-T69: Nur Einträge der aktuellen Stufe lassen sich zurücknehmen.</summary>
    public const string NotCurrentStage = "wms.tracking.not_current_stage";

    /// <summary>WR-T69: Grundstufen folgen der Buchung und lassen sich nicht zurücknehmen.</summary>
    public const string BaseStageNotCancellable = "wms.tracking.base_stage_not_cancellable";

    /// <summary>WR-T69: Der Eintrag ist schon zurückgenommen.</summary>
    public const string AlreadyCancelled = "wms.tracking.already_cancelled";

    /// <summary>Ein Eintrag ohne Auftrag, Etappe, Lagerkunde, Artikel oder mit unbekannter Richtung (Berichtigung TF-04: nie Artikel «0»).</summary>
    public const string EntryIncomplete = "wms.tracking.entry_incomplete";
}
