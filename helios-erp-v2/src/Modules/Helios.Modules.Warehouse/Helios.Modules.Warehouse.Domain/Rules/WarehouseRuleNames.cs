namespace Helios.Modules.Warehouse.Domain.Rules;

/// <summary>
/// Regelnamen des Lagerkerns (<c>warehouse.&lt;bereich&gt;.&lt;regel&gt;</c>; Entwurf «Lager» 4, 8.3).
/// Die Domäne meldet sie mit <see cref="Helios.Shared.Domain.Exceptions.BusinessRuleViolationException"/>
/// bzw. in <see cref="BookingIssue"/>; die Anwendung gibt sie als Metadatum <c>rule</c> weiter.
/// </summary>
public static class WarehouseRuleNames
{
    // Lagerorte (R-L01 bis R-L07)

    /// <summary>R-L01: Die Art darf unter dem gewählten Ort nicht stehen.</summary>
    public const string LocationKindNotAllowed = "warehouse.location.kind_not_allowed";

    /// <summary>R-L02: Stockwerk, Gestell und Fach brauchen einen übergeordneten Ort.</summary>
    public const string LocationParentRequired = "warehouse.location.parent_required";

    /// <summary>R-L02: Ein Lagerhaus hat keinen übergeordneten Ort.</summary>
    public const string LocationParentNotAllowed = "warehouse.location.parent_not_allowed";

    /// <summary>Der übergeordnete Ort ist gelöscht.</summary>
    public const string LocationParentDeleted = "warehouse.location.parent_deleted";

    /// <summary>R-L03: Ein Ort kann nicht unter sich selbst oder einem seiner Nachkommen stehen.</summary>
    public const string LocationCycle = "warehouse.location.cycle";

    /// <summary>R-L04: Der Ort hat untergeordnete Orte.</summary>
    public const string LocationHasChildren = "warehouse.location.has_children";

    /// <summary>R-L04: Am Ort liegt Bestand.</summary>
    public const string LocationHasStock = "warehouse.location.has_stock";

    /// <summary>R-L04: Am Ort liegen Kundengüter (Belegung).</summary>
    public const string LocationHasOccupancy = "warehouse.location.has_occupancy";

    /// <summary>Lagerhaus, Stockwerk, Gestell und Fach brauchen einen Namen.</summary>
    public const string LocationNameRequired = "warehouse.location.name_required";

    /// <summary>Container und Liftvan brauchen eine Nummer.</summary>
    public const string LocationNumberRequired = "warehouse.location.number_required";

    /// <summary>Ein neues Lagerhaus braucht einen Bereich (R-L05, F-L28).</summary>
    public const string LocationDepartmentRequired = "warehouse.location.department_required";

    /// <summary>Ein Text ist zu lang.</summary>
    public const string LocationTextTooLong = "warehouse.location.text_too_long";

    /// <summary>Volumen und Masse sind nicht negativ und haben höchstens zwei Nachkommastellen.</summary>
    public const string LocationValueInvalid = "warehouse.location.value_invalid";

    /// <summary>R-L06: Freigaben nur an Fach, Container und Liftvan.</summary>
    public const string LocationSharesNotAllowed = "warehouse.location.shares_not_allowed";

    /// <summary>R-L07: Auschecken nur bei Container und Liftvan.</summary>
    public const string LocationCannotCheckOut = "warehouse.location.cannot_check_out";

    /// <summary>R-L05: Der Ort liegt nicht im Sichtbereich des Benutzers.</summary>
    public const string LocationNotVisible = "warehouse.location.not_visible";

    // Bestand (R-L22, R-L23)

    /// <summary>Menge ungültig (nicht grösser als 0 oder mehr als zwei Nachkommastellen).</summary>
    public const string StockQuantityInvalid = "warehouse.stock.quantity_invalid";

    /// <summary>R-L22: Mehr als der Bestand an der Quelle.</summary>
    public const string StockInsufficient = "warehouse.stock.insufficient";

    /// <summary>R-L36: Der Bestand wurde gleichzeitig geändert.</summary>
    public const string StockConcurrentChange = "warehouse.stock.concurrent_change";

    // Buchung (R-L20 bis R-L22)

    /// <summary>R-L20: Artikel fehlt.</summary>
    public const string BookingItemRequired = "warehouse.booking.item_required";

    /// <summary>R-L20: Menge muss grösser als 0 sein.</summary>
    public const string BookingQuantityInvalid = "warehouse.booking.quantity_invalid";

    /// <summary>R-L20: Beschreibung fehlt.</summary>
    public const string BookingDescriptionRequired = "warehouse.booking.description_required";

    /// <summary>R-L20: Quelle fehlt (Auslagern, Umlagern).</summary>
    public const string BookingSourceRequired = "warehouse.booking.source_required";

    /// <summary>R-L20: Ziel fehlt (Einlagern, Umlagern).</summary>
    public const string BookingTargetRequired = "warehouse.booking.target_required";

    /// <summary>R-L20: Quelle und Ziel sind derselbe Ort.</summary>
    public const string BookingSameLocation = "warehouse.booking.same_location";

    /// <summary>R-L21: Die Quelle ist kein Fach, Container oder Liftvan im Lager und im Sichtbereich.</summary>
    public const string BookingSourceInvalid = "warehouse.booking.source_invalid";

    /// <summary>R-L21: Das Ziel ist kein Fach, Container oder Liftvan im Lager und im Sichtbereich.</summary>
    public const string BookingTargetInvalid = "warehouse.booking.target_invalid";

    /// <summary>R-L21, F-L01: An der Quelle liegt kein Bestand des Artikels.</summary>
    public const string BookingSourceWithoutStock = "warehouse.booking.source_without_stock";

    /// <summary>R-L22, F-L02: Mehr als der Bestand an der Quelle.</summary>
    public const string BookingInsufficientStock = "warehouse.booking.insufficient_stock";

    /// <summary>Der Artikel steht nicht zur Verfügung (Artikelstamm nicht angeschlossen oder unbekannt).</summary>
    public const string BookingItemUnavailable = "warehouse.booking.item_unavailable";

    // Bewegung (3.3, 3.6)

    /// <summary>Menge der Bewegung ungültig (ausserhalb der Übernahme 0 oder negativ, G-W11; mehr als zwei Nachkommastellen).</summary>
    public const string MovementQuantityInvalid = "warehouse.movement.quantity_invalid";

    /// <summary>Die Orte passen nicht zur Art der Bewegung.</summary>
    public const string MovementLocationInvalid = "warehouse.movement.location_invalid";

    /// <summary>Beschreibung der Bewegung fehlt oder ist zu lang.</summary>
    public const string MovementTextInvalid = "warehouse.movement.text_invalid";

    /// <summary>Der Abgleich mit dem Auftrag ist nicht offen (3.6: nur 1 → 2 oder 3).</summary>
    public const string MovementSyncNotPending = "warehouse.movement.sync_not_pending";

    // Inventur (R-L40 bis R-L46)

    /// <summary>R-L40: Bezeichnung fehlt oder ist zu lang.</summary>
    public const string InventoryNameRequired = "warehouse.inventory.name_required";

    /// <summary>3.6: Ab Status 3 ist der Lauf unveränderlich (ausser der Bezeichnung).</summary>
    public const string InventoryClosed = "warehouse.inventory.closed";

    /// <summary>R-L41: Zählung braucht Ort und Artikel und eine Menge ab 0.</summary>
    public const string InventoryCountInvalid = "warehouse.inventory.count_invalid";

    /// <summary>R-L41: Eine Seriennummer zählt je Lauf einmal.</summary>
    public const string InventorySerialDuplicate = "warehouse.inventory.serial_duplicate";

    /// <summary>Die Zählung gehört nicht zu diesem Lauf.</summary>
    public const string InventoryCountNotFound = "warehouse.inventory.count_not_found";

    /// <summary>R-L41: Nur Zählungen mit Status 1 lassen sich löschen.</summary>
    public const string InventoryCountNotRemovable = "warehouse.inventory.count_not_removable";

    /// <summary>R-L42: Keine Zählung mit Status 1 (mit Ort und Artikel) zum Komprimieren.</summary>
    public const string InventoryNothingToCompress = "warehouse.inventory.nothing_to_compress";

    /// <summary>R-L44: Verbuchen nur im Status 2 (komprimiert).</summary>
    public const string InventoryNotCompressed = "warehouse.inventory.not_compressed";

    /// <summary>R-L44: Es bestehen noch nicht komprimierte Zählungen.</summary>
    public const string InventoryUncompressedCounts = "warehouse.inventory.uncompressed_counts";

    /// <summary>R-L44: Ohne gesetzte Korrektur gibt es nichts zu verbuchen.</summary>
    public const string InventoryNothingToBook = "warehouse.inventory.nothing_to_book";

    /// <summary>Die Inventurzeile gehört nicht zu diesem Lauf.</summary>
    public const string InventoryLineNotFound = "warehouse.inventory.line_not_found";

    /// <summary>R-L43: Für Ort und Artikel besteht schon eine Inventurzeile.</summary>
    public const string InventoryLineExists = "warehouse.inventory.line_exists";

    /// <summary>R-L44: Die effektive Lagermenge (Korrektur) ist negativ.</summary>
    public const string InventoryCorrectionNegative = "warehouse.inventory.correction_negative";

    // Belegung (3.5)

    /// <summary>Die Belegung ist ungültig (Quelle, Menge).</summary>
    public const string OccupancyInvalid = "warehouse.occupancy.invalid";

    // Listen

    /// <summary>Die Abfrage ergäbe mehr Zeilen als erlaubt; Zeitraum oder Filter einschränken.</summary>
    public const string ListTooManyRows = "warehouse.list.too_many_rows";

    /// <summary>
    /// Der Zeitraum fehlt, das Ende liegt vor dem Beginn oder er ist länger als
    /// <c>MaxListRangeDays</c> (Journal ohne Artikel und ohne Auftrag).
    /// </summary>
    public const string ListRangeInvalid = "warehouse.list.range_invalid";
}
