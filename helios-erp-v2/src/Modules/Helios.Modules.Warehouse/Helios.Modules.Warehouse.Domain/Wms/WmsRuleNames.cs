namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>
/// Regelnamen des WMS (<c>wms.&lt;teil&gt;.&lt;regel&gt;</c>; Entwurf «WMS-Kern» 4). Die Domäne wirft sie mit
/// <c>BusinessRuleViolationException</c>; die Anwendung meldet sie über <c>WmsErrors</c>. Die Namen der
/// Buchungen und Aufträge stehen hier, damit alle Pakete dieselben Zeichenketten benutzen.
/// </summary>
public static class WmsRuleNames
{
    // Allgemein
    public const string TextTooLong = "wms.value.text_too_long";
    public const string ValueInvalid = "wms.value.invalid";
    public const string QuantityInvalid = "wms.value.quantity_invalid";

    // Lagerkunde und Sparten (WR-01 bis WR-05)
    public const string ClientNumberRequired = "wms.client.number_required";
    public const string ClientNumberExists = "wms.client.number_exists";
    public const string ClientNumberDiffers = "wms.client.number_differs";
    public const string ClientAbbreviationRequired = "wms.client.abbreviation_required";
    public const string ClientNameRequired = "wms.client.name_required";
    public const string ClientCustomerRequired = "wms.client.customer_required";
    public const string ClientDepartmentRequired = "wms.client.department_required";
    public const string ClientBranchRequired = "wms.client.branch_required";
    public const string ClientLanguageUnknown = "wms.client.language_unknown";
    public const string ClientNotFound = "wms.client.not_found";
    public const string ClientNotDeletable = "wms.client.not_deletable";
    public const string BranchNumberRequired = "wms.branch.number_required";
    public const string BranchNumberExists = "wms.branch.number_exists";
    public const string BranchNameRequired = "wms.branch.name_required";
    public const string BranchNotFound = "wms.branch.not_found";
    public const string BranchNotDeletable = "wms.branch.not_deletable";

    // Kundenartikel und Stamm (WR-10 bis WR-16)
    public const string ItemClientRequired = "wms.item.client_required";
    public const string ItemNumberRequired = "wms.item.number_required";
    public const string ItemNumberExists = "wms.item.number_exists";
    public const string ItemNameRequired = "wms.item.name_required";
    public const string ItemWrongClient = "wms.item.wrong_client";
    public const string ItemMaxBelowMin = "wms.item.max_below_min";
    public const string ItemSerialFlagLocked = "wms.item.serial_flag_locked";
    public const string ItemNotFound = "wms.item.not_found";
    public const string ItemNotDeletable = "wms.item.not_deletable";
    public const string GroupNameRequired = "wms.group.name_required";
    public const string GroupNameExists = "wms.group.name_exists";
    public const string GroupNotDeletable = "wms.group.not_deletable";
    public const string CategoryNameRequired = "wms.category.name_required";
    public const string CategoryNameExists = "wms.category.name_exists";
    public const string CategoryNotDeletable = "wms.category.not_deletable";
    public const string ManufacturerNameRequired = "wms.manufacturer.name_required";
    public const string PictureTooLarge = "wms.picture.too_large";
    public const string PictureTypeNotAllowed = "wms.picture.type_not_allowed";
    public const string PictureEmpty = "wms.picture.empty";
    public const string FileEmpty = "wms.file.empty";

    // Seriennummern (WR-20 bis WR-27)
    public const string SerialNumberRequired = "wms.serial.number_required";
    public const string SerialNumberSpace = "wms.serial.number_space";
    public const string SerialNumberTooLong = "wms.serial.number_too_long";
    public const string SerialItemRequired = "wms.serial.item_required";
    public const string SerialClientRequired = "wms.serial.client_required";
    public const string SerialUnknown = "wms.serial.unknown";
    public const string SerialExists = "wms.serial.exists";
    public const string SerialWrongClient = "wms.serial.wrong_client";
    public const string SerialWrongItem = "wms.serial.wrong_item";
    public const string SerialState = "wms.serial.state";
    public const string SerialWasDisposed = "wms.serial.was_disposed";
    public const string SerialNotAtSource = "wms.serial.not_at_source";
    public const string SerialLocationRequired = "wms.serial.location_required";
    public const string SerialAssetMissing = "wms.serial.asset_missing";
    public const string SerialLabelCount = "wms.serial.label_count";
    public const string SerialLabelOverflow = "wms.serial.label_overflow";
    public const string SerialJournalTooLarge = "wms.serial.journal_too_large";

    // Lagerorte (WR-30 bis WR-35)
    public const string LocationUnknown = "wms.location.unknown";
    public const string LocationAmbiguous = "wms.location.ambiguous";
    public const string LocationCodeInvalid = "wms.location.code_invalid";
    public const string LocationAbbreviationNotAllowed = "wms.location.abbreviation_not_allowed";
    public const string LocationAbbreviationDash = "wms.location.abbreviation_dash";
    public const string LocationAbbreviationExists = "wms.location.abbreviation_exists";
    public const string LocationDimensionsNotAllowed = "wms.location.dimensions_not_allowed";
    public const string LocationPalletsNotAllowed = "wms.location.pallets_not_allowed";
    public const string LocationWmsFlagNotAllowed = "wms.location.wms_flag_not_allowed";
    public const string LocationNotBin = "wms.location.not_bin";
    public const string RackBinPlanInvalid = "wms.location.bin_plan_invalid";
    public const string RackBinPlanTooLarge = "wms.location.bin_plan_too_large";

    // Buchungsdienst (WR-40 bis WR-48)
    public const string SourceRequired = "wms.source.required";
    public const string TargetRequired = "wms.target.required";
    public const string StockInsufficient = "wms.stock.insufficient";
    public const string RelocationExceedsOpen = "wms.relocation.exceeds_open";
    public const string RelocationClosed = "wms.relocation.closed";
    public const string AlignMoreRemaining = "wms.align.more_remaining";

    // Lageraufträge (WR-50 bis WR-62)
    public const string OrderRequired = "wms.order.required";
    public const string OrderNotFound = "wms.order.not_found";
    public const string OrderNotChangeable = "warehouse.wms.order.not_changeable";
    public const string OrderNotDeletable = "warehouse.wms.order.not_deletable";
    public const string TaskNotFound = "wms.task.not_found";
    public const string TaskExists = "wms.task.exists";
    public const string TaskLocked = "wms.task.locked";
    public const string TaskCompleted = "wms.task.completed";
    public const string TaskNotLocked = "wms.task.not_locked";
    public const string TaskClosed = "wms.task.closed";
    public const string LineNotFound = "wms.line.not_found";
    public const string LineNotChangeable = "wms.line.not_changeable";
    public const string LineWrongClient = "wms.line.wrong_client";
    public const string LineOverbooked = "wms.line.overbooked";
    public const string LineNotOnTask = "wms.line.not_on_task";
    public const string LineTypeUnknown = "wms.line.type_unknown";

    // Preismodell (WR-70 bis WR-72)
    public const string PriceNegative = "wms.price.negative";
    public const string PriceExists = "wms.price.exists";
    public const string PriceStepUnknown = "wms.price.step_unknown";
    public const string DistanceRangeInvalid = "wms.distance.range_invalid";

    // Bestandshistorie (WR-80 bis WR-83)
    public const string HistoryLineInvalid = "wms.history.line_invalid";

    // Altschlüssel
    public const string LegacyEntityUnknown = "wms.legacy.entity_unknown";
}
