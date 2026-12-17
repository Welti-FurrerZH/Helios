namespace Helios.Modules.Warehouse.Domain.Wms.Devices;

/// <summary>
/// Regelnamen der Scanner-App (<c>wms.scanner.&lt;regel&gt;</c>; Entwurf «Scanner-App» 4.2, 4.3). Die Zustandsregeln der
/// Codes je Funktion liefert Teil 1 mit eigenen Namen (<c>wms.serial.*</c>, <c>wms.location.*</c>, WR-S24).
/// </summary>
public static class ScanRuleNames
{
    // ---- Scanliste (WR-S20 bis WR-S28) -------------------------------------------------------

    /// <summary>Die Funktion gibt es nicht oder sie passt nicht zur Art der Liste.</summary>
    public const string FunctionInvalid = "wms.scanner.function_invalid";

    /// <summary>Für die Funktion ist auf diesem Server keine Regel angemeldet.</summary>
    public const string FunctionUnavailable = "wms.scanner.function_unavailable";

    /// <summary>Die Scanliste fehlt oder gehört einem anderen Benutzer.</summary>
    public const string DraftNotFound = "wms.scanner.draft_not_found";

    /// <summary>Die Liste ist eine Auftragsliste; verworfen wird sie über «Abbrechen» des Auftrags (WR-S38).</summary>
    public const string DraftOfTask = "wms.scanner.draft_of_task";

    /// <summary>Derselbe Scan (<c>ScanId</c>) steht schon in der Liste (WR-S23).</summary>
    public const string ScanRepeated = "wms.scanner.scan_repeated";

    /// <summary>Die Seriennummer steht schon in der Liste (WR-S21).</summary>
    public const string SerialDuplicate = "wms.scanner.serial_duplicate";

    /// <summary>Menge ausserhalb 1 bis 9'999 oder nicht ganzzahlig (WR-S22).</summary>
    public const string QuantityInvalid = "wms.scanner.quantity_invalid";

    /// <summary>Seriennummern haben immer die Menge 1.</summary>
    public const string SerialQuantityFixed = "wms.scanner.serial_quantity_fixed";

    /// <summary>Die Liste hat die Höchstzahl der Zeilen erreicht (WR-S28).</summary>
    public const string DraftFull = "wms.scanner.draft_full";

    /// <summary>Die Zeile fehlt in der Liste.</summary>
    public const string LineNotFound = "wms.scanner.line_not_found";

    /// <summary>Leerer Code, zu langer Code oder fehlender Artikel einer Zeile.</summary>
    public const string CodeInvalid = "wms.scanner.code_invalid";

    /// <summary>«Hinzufügen»: zuerst Lagerkunde und Artikel wählen; Zeilen nur zum gewählten Artikel (WR-S40).</summary>
    public const string ItemRequired = "wms.scanner.item_required";

    /// <summary>Lagerplatz nötig (WR-S25, WR-S37).</summary>
    public const string TargetRequired = "wms.scanner.target_required";

    /// <summary>Zwischenspeichern ohne offene Zeile (WR-S37).</summary>
    public const string NoOpenLines = "wms.scanner.no_open_lines";

    /// <summary>Leerer Scan nach der Bereinigung (WR-S10).</summary>
    public const string ScanEmpty = "wms.scanner.scan_empty";

    /// <summary>Code 39 gilt nur in der Lagerinformation (WR-S11).</summary>
    public const string SymbologyNotAccepted = "wms.scanner.symbology_not_accepted";

    // ---- Erkennung (WR-S12 bis WR-S15), gemeinsam für die Regeln der Funktionen (S3, S4) -------

    /// <summary>«Code unbekannt» (WR-S24).</summary>
    public const string CodeUnknown = "wms.scanner.code_unknown";

    /// <summary>«Artikelnummer, bitte Seriennummer scannen» (WR-S13).</summary>
    public const string ItemNumberScanned = "wms.scanner.item_number_scanned";

    /// <summary>«Artikelnummer ist nicht dem ausgewählten Lagerkunden zugeordnet.» (WR-S12).</summary>
    public const string ItemNumberNotAtClient = "wms.scanner.item_number_not_at_client";

    /// <summary>«Lagerplatz, keine Seriennummer» (WR-S15).</summary>
    public const string LocationNotSerial = "wms.scanner.location_not_serial";

    // ---- Artikelnummer-Regeln (3.3) -------------------------------------------------------------

    /// <summary>Muster leer oder länger als 50 Zeichen.</summary>
    public const string RulePatternInvalid = "wms.scanner.rule_pattern_invalid";

    /// <summary>Prüfart oder Umformung unbekannt.</summary>
    public const string RuleKindInvalid = "wms.scanner.rule_kind_invalid";

    /// <summary>Beschreibung länger als 200 Zeichen.</summary>
    public const string RuleNoteTooLong = "wms.scanner.rule_note_too_long";

    /// <summary>Reihenfolge ausserhalb 0 bis 9'999.</summary>
    public const string RuleSortOrderInvalid = "wms.scanner.rule_sort_order_invalid";
}
