using System.Text.Json;

namespace Helios.LegacyImport;

// Die Zeilen der Alttabellen des Lagers, wie die Exporte unter exports/warehouse-*.sql sie liefern
// (Paket LU; Entwurf Lager, Abschnitt 7). Nur Lesen und Umformen der Spalten; jede Regel steht in
// WarehouseImportSupport.cs.

/// <summary>Eine Zeile aus <c>tblWarehouseMapping</c> (Typen 1 bis 6), wie sie <c>exports/warehouse-locations.tblWarehouseMapping.sql</c> liefert.</summary>
public sealed class LegacyWarehouseMappingRow : IOrderLegacyRow
{
    public const string IdColumn = "intMappingID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intParentID</c> wie gespeichert: −1 = zuoberst, −9 = «nicht im Lager», sonst die Zuordnung des übergeordneten Orts.</summary>
    public int ParentId { get; init; }

    /// <summary><c>intElementID</c>: Schlüssel der Stammtabelle der Art.</summary>
    public int ElementId { get; init; }

    /// <summary><c>intType</c>: 1 Lagerhaus, 2 Stockwerk, 3 Gestell, 4 Fach, 5 Container, 6 Liftvan.</summary>
    public int Type { get; init; }

    public static LegacyWarehouseMappingRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        ParentId = OrderJson.Int(row, "intParentID"),
        ElementId = OrderJson.Key(row, "intElementID"),
        Type = OrderJson.Int(row, "intType"),
    };
}

/// <summary>
/// Eine Zeile einer Stammtabelle des Baums (<c>tblWarehouse</c>, <c>tblWarehouseFloor</c>,
/// <c>tblWarehouseRack</c>, <c>tblWarehouseBin</c>, <c>tblContainerLiftvan</c>). Eine Klasse für alle fünf,
/// weil der Nachbau die sechs Arten in einem Modell führt; nicht gelieferte Spalten bleiben leer.
/// </summary>
public sealed class LegacyLocationMasterRow : IOrderLegacyRow
{
    public const string WarehouseTable = "tblWarehouse";
    public const string FloorTable = "tblWarehouseFloor";
    public const string RackTable = "tblWarehouseRack";
    public const string BinTable = "tblWarehouseBin";
    public const string ContainerTable = "tblContainerLiftvan";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary>Alttabelle der Zeile.</summary>
    public string Table { get; init; } = string.Empty;

    /// <summary>Spalte des Schlüssels (für den Bericht).</summary>
    public string IdColumn { get; init; } = string.Empty;

    /// <summary>Name; beim Container und Liftvan <c>strText</c>.</summary>
    public string? Name { get; init; }

    /// <summary>Nummer (nur Container und Liftvan).</summary>
    public string? Number { get; init; }

    public string? Street1 { get; init; }
    public string? Street2 { get; init; }
    public string? City { get; init; }

    /// <summary><c>strState</c>: ohne Feld im Nachbau, nur gezählt.</summary>
    public string? State { get; init; }

    public string? PostalCode { get; init; }
    public int CountryId { get; init; }
    public string? Phone { get; init; }
    public string? Fax { get; init; }

    /// <summary>Gespeicherte Summen des Lagerhauses; nur gezählt.</summary>
    public int TotalRacks { get; init; }

    public int TotalBins { get; init; }
    public decimal TotalVolume { get; init; }

    public bool IsRepair { get; init; }
    public int CustomerId { get; init; }

    /// <summary><c>intCompDepID</c>: Bereich des Lagerhauses; beim Container nur gezählt.</summary>
    public int DepartmentId { get; init; }

    public decimal Volume { get; init; }

    /// <summary><c>decVolumeOccupied</c> des Fachs; nur gezählt.</summary>
    public decimal VolumeOccupied { get; init; }

    public bool IsBonded { get; init; }
    public bool IsFreeZone { get; init; }
    public bool IsReserved { get; init; }

    /// <summary><c>tblContainerLiftvan.intType</c>: 1 = Container, 2 = Liftvan.</summary>
    public int ContainerType { get; init; }

    public decimal Length { get; init; }
    public decimal Breadth { get; init; }
    public decimal Height { get; init; }
    public bool IsRented { get; init; }

    /// <summary><c>IsCraneTransfer</c>; nur gezählt.</summary>
    public bool IsCraneTransfer { get; init; }

    public static LegacyLocationMasterRow ParseWarehouse(JsonElement row) => new()
    {
        Table = WarehouseTable,
        IdColumn = "intWarehouseID",
        Id = LegacyJson.ReadRequiredInt(row, "intWarehouseID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        Name = OrderJson.Text(row, "strName"),
        Street1 = OrderJson.Text(row, "strAddress1"),
        Street2 = OrderJson.Text(row, "strAddress2"),
        City = OrderJson.Text(row, "strCity"),
        State = OrderJson.Text(row, "strState"),
        PostalCode = OrderJson.Text(row, "strZip"),
        CountryId = OrderJson.Key(row, "intCountryID"),
        Phone = OrderJson.Text(row, "strPhone"),
        Fax = OrderJson.Text(row, "strFax"),
        TotalRacks = OrderJson.Int(row, "intTotalRacks"),
        TotalBins = OrderJson.Int(row, "intTotalBins"),
        TotalVolume = OrderJson.Decimal(row, "decTotalVolume"),
        IsRepair = OrderJson.Flag(row, "IsRepair"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
    };

    public static LegacyLocationMasterRow ParseFloor(JsonElement row) => new()
    {
        Table = FloorTable,
        IdColumn = "intWFloorID",
        Id = LegacyJson.ReadRequiredInt(row, "intWFloorID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        Name = OrderJson.Text(row, "strFloorName"),
        Volume = OrderJson.Decimal(row, "decVolume"),
    };

    public static LegacyLocationMasterRow ParseRack(JsonElement row) => new()
    {
        Table = RackTable,
        IdColumn = "intWRackID",
        Id = LegacyJson.ReadRequiredInt(row, "intWRackID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        Name = OrderJson.Text(row, "strRackName"),
        Volume = OrderJson.Decimal(row, "decVolume"),
    };

    public static LegacyLocationMasterRow ParseBin(JsonElement row) => new()
    {
        Table = BinTable,
        IdColumn = "intWBinID",
        Id = LegacyJson.ReadRequiredInt(row, "intWBinID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        Name = OrderJson.Text(row, "strBinName"),
        Volume = OrderJson.Decimal(row, "decVolume"),
        VolumeOccupied = OrderJson.Decimal(row, "decVolumeOccupied"),
        IsBonded = OrderJson.Flag(row, "IsOZL"),
        IsFreeZone = OrderJson.Flag(row, "IsZFL"),
        IsReserved = OrderJson.Flag(row, "IsReserve"),
    };

    public static LegacyLocationMasterRow ParseContainer(JsonElement row) => new()
    {
        Table = ContainerTable,
        IdColumn = "intContainerID",
        Id = LegacyJson.ReadRequiredInt(row, "intContainerID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        ContainerType = OrderJson.Int(row, "intType"),
        Number = OrderJson.Text(row, "strNumber"),
        Name = OrderJson.Text(row, "strText"),
        Length = OrderJson.Decimal(row, "decLength"),
        Breadth = OrderJson.Decimal(row, "decBreadth"),
        Height = OrderJson.Decimal(row, "decHeight"),
        Volume = OrderJson.Decimal(row, "decVolume"),
        IsRented = OrderJson.Flag(row, "IsRented"),
        IsCraneTransfer = OrderJson.Flag(row, "IsCraneTransfer"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
    };
}

/// <summary>Eine Zeile aus <c>tblWarehouseShare</c>, wie sie <c>exports/warehouse-locations.tblWarehouseShare.sql</c> liefert.</summary>
public sealed class LegacyWarehouseShareRow : IOrderLegacyRow
{
    public const string IdColumn = "intWShareID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary>Zuordnung des freigegebenen Orts.</summary>
    public int MappingId { get; init; }

    /// <summary><c>intCompDepID</c>: der Bereich.</summary>
    public int DepartmentId { get; init; }

    public static LegacyWarehouseShareRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        MappingId = OrderJson.Key(row, "intMappingID"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
    };
}

/// <summary>Eine Zeile aus <c>tblWarehouseDetail</c> mit ihrer Zuordnung (Typ 7), wie sie <c>exports/warehouse-stock.tblWarehouseDetail.sql</c> liefert.</summary>
public sealed class LegacyWarehouseDetailRow : IOrderLegacyRow
{
    public const string IdColumn = "intDetailID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    public int ItemId { get; init; }

    /// <summary><c>decQty</c>; NULL ergibt 0.</summary>
    public decimal Quantity { get; init; }

    /// <summary><c>decQtyReserved</c>; nur gezählt.</summary>
    public decimal ReservedQuantity { get; init; }

    /// <summary><c>intRentAcountID</c>; nur gezählt (das Mietkonto kennt seine Positionen selbst).</summary>
    public int RentAccountId { get; init; }

    /// <summary>Zuordnung Typ 7; leer, wenn die Zeile keine hat.</summary>
    public int? MappingId { get; init; }

    /// <summary><c>intParentID</c> der Zuordnung Typ 7: die Zuordnung des Orts.</summary>
    public int ParentMappingId { get; init; }

    public bool IsMappingDeleted { get; init; }

    public static LegacyWarehouseDetailRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        ItemId = OrderJson.Key(row, "intItemID"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        ReservedQuantity = OrderJson.Decimal(row, "decQtyReserved"),
        RentAccountId = OrderJson.Key(row, "intRentAcountID"),
        MappingId = OrderJson.NullableInt(row, "intMappingID") is { } mapping && mapping > 0 ? mapping : null,
        ParentMappingId = OrderJson.Int(row, "intParentID"),
        IsMappingDeleted = string.Equals(OrderJson.Text(row, "strMappingStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase),
    };
}

/// <summary>Die Mengen eines Artikels aus <c>tblItem.json</c> der Übernahme <c>items</c> (nur Vergleich; Gesamtplan G-W05).</summary>
public sealed class LegacyItemQuantityRow : IOrderLegacyRow
{
    public const string IdColumn = "intItemID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>decQtyTotal</c>: gespeicherter Zähler des Bestands im Lager (W-L08).</summary>
    public decimal QuantityTotal { get; init; }

    public static LegacyItemQuantityRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        QuantityTotal = OrderJson.Decimal(row, "decQtyTotal"),
    };
}

/// <summary>Eine Zeile aus <c>tblWarehouseJournal</c>, wie sie <c>exports/warehouse-movements.tblWarehouseJournal.sql</c> liefert.</summary>
public sealed class LegacyWarehouseJournalRow : IOrderLegacyRow
{
    public const string IdColumn = "intJournalID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    public int ItemId { get; init; }

    /// <summary><c>intOrderDID</c>: Auftragsposition; 0 = keine.</summary>
    public int PositionId { get; init; }

    /// <summary>Auftrag und Etappe der Position im Altsystem (nur Bericht).</summary>
    public int OrderId { get; init; }

    public int TaskId { get; init; }

    /// <summary><c>intMoveType</c>: 1 Einlagern, 2 Auslagern, 3 Umlagern.</summary>
    public int MoveType { get; init; }

    /// <summary><c>decQty</c> wie gespeichert (auch 0 und negativ).</summary>
    public decimal Quantity { get; init; }

    public int WarehouseFrom { get; init; }
    public int FloorFrom { get; init; }
    public int RackFrom { get; init; }
    public int BinFrom { get; init; }
    public int WarehouseTo { get; init; }
    public int FloorTo { get; init; }
    public int RackTo { get; init; }
    public int BinTo { get; init; }

    public string? Text { get; init; }
    public DateTime? MoveDate { get; init; }
    public DateTime? MoveTime { get; init; }
    public int UserId { get; init; }
    public string? UserName { get; init; }
    public int CustomerId { get; init; }

    /// <summary><c>intQueueID</c>: Vorgang; 0 = die Zeile ist ihr eigener Vorgang.</summary>
    public int QueueId { get; init; }

    public static LegacyWarehouseJournalRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        ItemId = OrderJson.Key(row, "intItemID"),
        PositionId = OrderJson.Key(row, "intOrderDID"),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        MoveType = OrderJson.Int(row, "intMoveType"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        WarehouseFrom = OrderJson.Key(row, "intWarehouseIDFrom"),
        FloorFrom = OrderJson.Key(row, "intWFloorIDFrom"),
        RackFrom = OrderJson.Key(row, "intWRackIDFrom"),
        BinFrom = OrderJson.Key(row, "intWBinIDFrom"),
        WarehouseTo = OrderJson.Key(row, "intWarehouseIDTo"),
        FloorTo = OrderJson.Key(row, "intWFloorIDTo"),
        RackTo = OrderJson.Key(row, "intWRackIDTo"),
        BinTo = OrderJson.Key(row, "intWBinIDTo"),
        Text = OrderJson.Text(row, "strText"),
        MoveDate = OrderJson.Moment(row, "dtmMoveDate"),
        MoveTime = OrderJson.Moment(row, "dtmMoveTime"),
        UserId = OrderJson.Key(row, "intUserID"),
        UserName = OrderJson.Text(row, "strUserName"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        QueueId = OrderJson.Key(row, "intQueueID"),
    };
}

/// <summary>Eine Zeile aus <c>tblWarehouseInventory</c>, wie sie <c>exports/warehouse-inventories.tblWarehouseInventory.sql</c> liefert.</summary>
public sealed class LegacyInventoryRow : IOrderLegacyRow
{
    public const string IdColumn = "intWarehouseInventoryID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    public string? Name { get; init; }
    public DateTime? Date { get; init; }

    /// <summary><c>intStatus</c>: 0 oder 1 erfasst, 2 komprimiert, 3 verbucht, 4 ohne Buchung abgeschlossen.</summary>
    public int Status { get; init; }

    public int UserId { get; init; }
    public int DepartmentId { get; init; }

    public static LegacyInventoryRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        Name = OrderJson.Text(row, "strInventoryName"),
        Date = OrderJson.Moment(row, "dtmInventoryDate"),
        Status = OrderJson.Int(row, "intStatus"),
        UserId = OrderJson.Key(row, "intUserID"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
    };
}

/// <summary>Eine Zeile aus <c>tblWarehouseInventoryDetail</c>, wie sie <c>exports/warehouse-inventories.tblWarehouseInventoryDetail.sql</c> liefert.</summary>
public sealed class LegacyInventoryDetailRow : IOrderLegacyRow
{
    public const string IdColumn = "intWarehouseInventoryDID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    public int RunId { get; init; }
    public int MappingId { get; init; }
    public int ItemId { get; init; }

    /// <summary><c>decQty</c>: gezählte Menge.</summary>
    public decimal Quantity { get; init; }

    /// <summary><c>decUpdatedQty</c>: effektive Lagermenge; leer, wenn NULL.</summary>
    public decimal? UpdatedQuantity { get; init; }

    public int MoveType { get; init; }
    public int Status { get; init; }

    public static LegacyInventoryDetailRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        RunId = OrderJson.Key(row, "intWarehouseInventoryID"),
        MappingId = OrderJson.Key(row, "intMappingID"),
        ItemId = OrderJson.Key(row, "intItemID"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        UpdatedQuantity = RentJson.IsEmpty(row, "decUpdatedQty") ? null : OrderJson.Decimal(row, "decUpdatedQty"),
        MoveType = OrderJson.Int(row, "intMoveType"),
        Status = OrderJson.Int(row, "intStatus"),
    };
}

/// <summary>Eine Zeile aus <c>tblWarehouseInventoryJournal</c>, wie sie <c>exports/warehouse-inventories.tblWarehouseInventoryJournal.sql</c> liefert.</summary>
public sealed class LegacyInventoryCountRow : IOrderLegacyRow
{
    public const string IdColumn = "intInventoryJournalID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    public int RunId { get; init; }

    /// <summary><c>intWarehouseInventoryDID</c>: Inventurzeile nach dem Komprimieren; 0 = keine.</summary>
    public int DetailId { get; init; }

    /// <summary>Zuordnung des gezählten Orts; 0 = ohne Ort.</summary>
    public int MappingId { get; init; }

    public int ItemId { get; init; }
    public string? SerialNumber { get; init; }
    public decimal Quantity { get; init; }

    /// <summary><c>intStatus</c>: 1 erfasst, 2 komprimiert, 3 verbucht.</summary>
    public int Status { get; init; }

    public int UserId { get; init; }
    public string? UserName { get; init; }

    public static LegacyInventoryCountRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        RunId = OrderJson.Key(row, "intWarehouseInventoryID"),
        DetailId = OrderJson.Key(row, "intWarehouseInventoryDID"),
        MappingId = OrderJson.Key(row, "intMappingID"),
        ItemId = OrderJson.Key(row, "intItemID"),
        SerialNumber = OrderJson.Text(row, "strSerialNo"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        Status = OrderJson.Int(row, "intStatus"),
        UserId = OrderJson.Key(row, "intUserID"),
        UserName = OrderJson.Text(row, "strUserName"),
    };
}
