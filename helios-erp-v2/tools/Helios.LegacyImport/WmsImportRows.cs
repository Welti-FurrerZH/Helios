using System.Text.Json;

namespace Helios.LegacyImport;

// Die Zeilen der WMS-Exporte (exports/wms-*.sql) und der ERP-Seriennummern (exports/serial-numbers.*.sql),
// Paket WU (Entwurf «WMS-Kern» 7). Nur Lesen und Umformen der Spalten; jede Regel steht in
// WmsImportSupport.cs. Jede Zeile trägt strSourceDb (Schutz gegen die falsche Datenbank, Entwurf 7.2).

/// <summary>Gemeinsame Spalten einer WMS-Zeile.</summary>
public abstract record WmsLegacyRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>strSourceDb</c>: Datenbank, aus der die Zeile stammt.</summary>
    public string SourceDb { get; init; } = string.Empty;

    internal static string Source(JsonElement row) => OrderJson.Text(row, WmsImportSource.Column) ?? string.Empty;
}

/// <summary>Texte je Sprache (2 de, 3 fr, 4 it, 1 en), wie die Exporte sie als vier Spalten liefern.</summary>
public sealed record WmsLegacyTexts(string? De, string? Fr, string? It, string? En)
{
    public static WmsLegacyTexts Empty { get; } = new(null, null, null, null);

    internal static WmsLegacyTexts Read(JsonElement row, string prefix) => new(
        OrderJson.Text(row, prefix + "De"),
        OrderJson.Text(row, prefix + "Fr"),
        OrderJson.Text(row, prefix + "It"),
        OrderJson.Text(row, prefix + "En"));
}

/// <summary>Lagerkunde aus <c>WMS_tblCompanyDepartment.json</c>.</summary>
public sealed record WmsClientRow : WmsLegacyRow
{
    public const string IdColumn = "intCompDepID";

    public int Number { get; init; }
    public string? Abbreviation { get; init; }
    public string? Name { get; init; }
    public string? Notes { get; init; }
    public int PriceId { get; init; }
    public string? Email { get; init; }
    public int CustomerId { get; init; }

    /// <summary><c>intText1_tx_key</c> bis <c>intText6_tx_key</c> (Index 0 bis 5).</summary>
    public IReadOnlyList<int> TextKeys { get; init; } = [];

    public static WmsClientRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Number = OrderJson.Int(row, "intDepNumber"),
        Abbreviation = OrderJson.Text(row, "strAbbr"),
        Name = OrderJson.Text(row, "strName"),
        Notes = OrderJson.Text(row, "strNotes"),
        PriceId = OrderJson.Key(row, "intPriceID"),
        Email = OrderJson.Text(row, "strEMail"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        TextKeys = [.. Enumerable.Range(1, 6).Select(index => OrderJson.Key(row, $"intText{index}_tx_key"))],
    };
}

/// <summary>Ein Text aus <c>WMS_tblTextDetail.json</c>.</summary>
public sealed record WmsTextRow : WmsLegacyRow
{
    public const string IdColumn = "intTxtDID";

    public int TextId { get; init; }
    public int LanguageId { get; init; }
    public string? Text { get; init; }

    public static WmsTextRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        SourceDb = Source(row),
        TextId = OrderJson.Key(row, "intTxtID"),
        LanguageId = OrderJson.Int(row, "intLanguageID"),
        Text = OrderJson.Text(row, "strText"),
    };
}

/// <summary>Sparte eines Lagerkunden aus <c>WMS_tblCompanyDepartmentBranch.json</c>.</summary>
public sealed record WmsClientBranchRow : WmsLegacyRow
{
    public const string IdColumn = "intCompDepBraID";

    public int ClientId { get; init; }
    public int Number { get; init; }
    public string? Abbreviation { get; init; }
    public string? Name { get; init; }
    public string? Notes { get; init; }

    public static WmsClientBranchRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        ClientId = OrderJson.Key(row, "intCompDepID"),
        Number = OrderJson.Int(row, "intDepBraNumber"),
        Abbreviation = OrderJson.Text(row, "strAbbr"),
        Name = OrderJson.Text(row, "strName"),
        Notes = OrderJson.Text(row, "strNotes"),
    };
}

/// <summary>Benutzer des WMS aus <c>WMS_tblUser.json</c> (ohne Zugangsdaten).</summary>
public sealed record WmsUserRow : WmsLegacyRow
{
    public const string IdColumn = "intUserID";

    public string? UserName { get; init; }
    public int AbacusNumber { get; init; }

    /// <summary><c>strOccupation</c>: Standort (Auftragsgruppe) des Scanner-Benutzers.</summary>
    public string? Occupation { get; init; }

    public static WmsUserRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        IsDeleted = OrderJson.IsDeleted(row),
        SourceDb = Source(row),
        UserName = OrderJson.Text(row, "strUserName"),
        AbacusNumber = OrderJson.Key(row, "intAbacusID"),
        Occupation = OrderJson.Text(row, "strOccupation"),
    };
}

/// <summary>Positionsart (Liste 1087) aus <c>WMS_tblTypeMaster.json</c>.</summary>
public sealed record WmsLineTypeRow : WmsLegacyRow
{
    public const string IdColumn = "intTypeID";

    public int Value { get; init; }
    public string? Abbreviation { get; init; }
    public WmsLegacyTexts Names { get; init; } = WmsLegacyTexts.Empty;

    public static WmsLineTypeRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Value = OrderJson.Int(row, "intValue"),
        Abbreviation = OrderJson.Text(row, "strAbbr"),
        Names = WmsLegacyTexts.Read(row, "strName"),
    };
}

/// <summary>Artikelgruppe aus <c>WMS_tblItemGroup.json</c>.</summary>
public sealed record WmsItemGroupRow : WmsLegacyRow
{
    public const string IdColumn = "intItemGrpID";

    public int Type { get; init; }
    public string? Number { get; init; }
    public WmsLegacyTexts Names { get; init; } = WmsLegacyTexts.Empty;
    public bool IsOrderable { get; init; }
    public bool IsAccessories { get; init; }
    public int SortOrder { get; init; }
    public int ClientId { get; init; }

    public static WmsItemGroupRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Type = OrderJson.Int(row, "intType"),
        Number = OrderJson.Text(row, "strNo"),
        Names = WmsLegacyTexts.Read(row, "strName"),
        IsOrderable = OrderJson.Flag(row, "IsOrderable"),
        IsAccessories = OrderJson.Flag(row, "IsAccessories"),
        SortOrder = OrderJson.Int(row, "intSort"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
    };
}

/// <summary>Artikelkategorie aus <c>WMS_tblItemCategory.json</c>.</summary>
public sealed record WmsItemCategoryRow : WmsLegacyRow
{
    public const string IdColumn = "intItemCatID";

    public string? Number { get; init; }
    public WmsLegacyTexts Names { get; init; } = WmsLegacyTexts.Empty;
    public int ClientId { get; init; }

    public static WmsItemCategoryRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Number = OrderJson.Text(row, "strNo"),
        Names = WmsLegacyTexts.Read(row, "strName"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
    };
}

/// <summary>Hersteller aus <c>WMS_tblItemManufacturer.json</c>.</summary>
public sealed record WmsManufacturerRow : WmsLegacyRow
{
    public const string IdColumn = "intManufacturerID";

    public string? Company { get; init; }
    public string? Name { get; init; }
    public string? Street1 { get; init; }
    public string? Street2 { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? PostalCode { get; init; }
    public int CountryId { get; init; }
    public string? Phone { get; init; }
    public string? Fax { get; init; }
    public string? Email { get; init; }
    public string? Website { get; init; }
    public int ClientId { get; init; }

    public static WmsManufacturerRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Company = OrderJson.Text(row, "strCompany"),
        Name = OrderJson.Text(row, "strName"),
        Street1 = OrderJson.Text(row, "strAddress1"),
        Street2 = OrderJson.Text(row, "strAddress2"),
        City = OrderJson.Text(row, "strCity"),
        State = OrderJson.Text(row, "strState"),
        PostalCode = OrderJson.Text(row, "strZip"),
        CountryId = OrderJson.Key(row, "intCountryID"),
        Phone = OrderJson.Text(row, "strPhone"),
        Fax = OrderJson.Text(row, "strFax"),
        Email = OrderJson.Text(row, "strEMail"),
        Website = OrderJson.Text(row, "strWeb"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
    };
}

/// <summary>Artikel aus <c>WMS_tblItem.json</c>.</summary>
public sealed record WmsItemRow : WmsLegacyRow
{
    public const string IdColumn = "intItemID";

    public int GroupId { get; init; }

    /// <summary>Art der Artikelgruppe (<c>intType</c>, Liste 1078; Kundenartikel: 1).</summary>
    public int GroupType { get; init; }

    /// <summary>Lagerkunde der Artikelgruppe.</summary>
    public int GroupClientId { get; init; }

    public int CategoryId { get; init; }
    public string? Number { get; init; }
    public string? Number1 { get; init; }
    public string? Number2 { get; init; }
    public string? Number3 { get; init; }
    public string? Number4 { get; init; }
    public WmsLegacyTexts Names { get; init; } = WmsLegacyTexts.Empty;
    public WmsLegacyTexts Descriptions { get; init; } = WmsLegacyTexts.Empty;
    public int Unit { get; init; }
    public int ManufacturerId { get; init; }
    public decimal PurchasePrice { get; init; }
    public decimal Volume { get; init; }
    public decimal Weight { get; init; }
    public decimal MinQuantity { get; init; }
    public decimal MaxQuantity { get; init; }
    public decimal QuantityInBox { get; init; }
    public decimal QuantityOnPallet { get; init; }
    public decimal Length { get; init; }
    public decimal Width { get; init; }
    public decimal Height { get; init; }
    public string? Color { get; init; }
    public string? Material { get; init; }
    public string? Owner { get; init; }
    public bool IsFifo { get; init; }
    public bool IsLot { get; init; }
    public bool HasAssetNumber { get; init; }
    public bool HasSerialNumbers { get; init; }
    public bool IsWarehouseBox { get; init; }
    public bool IsActive { get; init; }

    /// <summary><c>intCompDepID</c>: Lagerkunde des Artikels.</summary>
    public int ClientId { get; init; }

    /// <summary>Nicht übernommene Werte (<c>intType</c>, <c>decQtyTotal</c>, <c>decQtyAtCustomer</c>, <c>decQtyReserved</c>); der Bericht zählt Werte ungleich 0.</summary>
    public int LegacyType { get; init; }

    public decimal QuantityTotal { get; init; }
    public decimal QuantityAtCustomer { get; init; }
    public decimal QuantityReserved { get; init; }

    public static WmsItemRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        GroupId = OrderJson.Key(row, "intItemGrpID"),
        GroupType = OrderJson.Int(row, "intGroupType"),
        GroupClientId = OrderJson.Key(row, "intGroupCompDepID"),
        CategoryId = OrderJson.Key(row, "intItemCatID"),
        Number = OrderJson.Text(row, "strItemNo"),
        Number1 = OrderJson.Text(row, "strItemNo1"),
        Number2 = OrderJson.Text(row, "strItemNo2"),
        Number3 = OrderJson.Text(row, "strItemNo3"),
        Number4 = OrderJson.Text(row, "strItemNo4"),
        Names = WmsLegacyTexts.Read(row, "strName"),
        Descriptions = WmsLegacyTexts.Read(row, "strText"),
        Unit = OrderJson.Int(row, "intUnit"),
        ManufacturerId = OrderJson.Key(row, "intManufacturerID"),
        PurchasePrice = OrderJson.Decimal(row, "decPurchasePrice"),
        Volume = OrderJson.Decimal(row, "decVolume"),
        Weight = OrderJson.Decimal(row, "decWeight"),
        MinQuantity = OrderJson.Decimal(row, "decQtyMin"),
        MaxQuantity = OrderJson.Decimal(row, "decQtyMax"),
        QuantityInBox = OrderJson.Decimal(row, "decQtyInBox"),
        QuantityOnPallet = OrderJson.Decimal(row, "decQtyOnPalette"),
        Length = OrderJson.Decimal(row, "decLength"),
        Width = OrderJson.Decimal(row, "decWidth"),
        Height = OrderJson.Decimal(row, "decHeight"),
        Color = OrderJson.Text(row, "strColor"),
        Material = OrderJson.Text(row, "strMaterial"),
        Owner = OrderJson.Text(row, "strOwner"),
        IsFifo = OrderJson.Flag(row, "IsFIFOItem"),
        IsLot = OrderJson.Flag(row, "IsLotItem"),
        HasAssetNumber = OrderJson.Flag(row, "IsAsset"),
        HasSerialNumbers = OrderJson.Flag(row, "IsSerialNo"),
        IsWarehouseBox = OrderJson.Flag(row, "IsWarehouseBox"),
        IsActive = OrderJson.Flag(row, "IsActive"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
        LegacyType = OrderJson.Int(row, "intType"),
        QuantityTotal = OrderJson.Decimal(row, "decQtyTotal"),
        QuantityAtCustomer = OrderJson.Decimal(row, "decQtyAtCustomer"),
        QuantityReserved = OrderJson.Decimal(row, "decQtyReserved"),
    };
}

/// <summary>Bild eines Artikels aus <c>WMS_tblItemPicture.json</c> (Inhalt als Hex).</summary>
public sealed record WmsPictureRow : WmsLegacyRow
{
    public const string IdColumn = "intItemPictureID";

    public int ItemId { get; init; }

    /// <summary>Inhalt; leer bei gelöschten Bildern und Bildern ohne Inhalt.</summary>
    public byte[] Content { get; init; } = [];

    public string? DataType { get; init; }
    public string? Description { get; init; }
    public string? FileName { get; init; }
    public int PictureType { get; init; }

    public static WmsPictureRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        ItemId = OrderJson.Key(row, "intItemID"),
        Content = WmsLegacyValues.FromHex(OrderJson.Text(row, "picItem")),
        DataType = OrderJson.Text(row, "strDataType"),
        Description = OrderJson.Text(row, "strDescription"),
        FileName = OrderJson.Text(row, "strFileName"),
        PictureType = OrderJson.Int(row, "intPictureType"),
    };
}

/// <summary>
/// Eine Stammzeile des WMS-Baums (<c>WMS_tblWarehouse</c>, <c>…Floor</c>, <c>…Rack</c>, <c>…Bin</c>) mit Kürzel,
/// Massen in cm und Palettenplätzen; nicht gelieferte Spalten bleiben leer.
/// </summary>
public sealed record WmsLocationMasterRow : WmsLegacyRow
{
    public string Table { get; init; } = string.Empty;
    public string IdColumn { get; init; } = string.Empty;
    public string? Name { get; init; }
    public string? Abbreviation { get; init; }
    public string? Street1 { get; init; }
    public string? Street2 { get; init; }
    public string? City { get; init; }
    public string? PostalCode { get; init; }
    public int CountryId { get; init; }
    public string? Phone { get; init; }
    public string? Fax { get; init; }
    public bool IsRepair { get; init; }
    public int CustomerId { get; init; }
    public int DepartmentId { get; init; }
    public decimal Volume { get; init; }
    public decimal? LengthCm { get; init; }
    public decimal? WidthCm { get; init; }
    public decimal? HeightCm { get; init; }
    public int? PalletCapacity { get; init; }
    public bool IsBonded { get; init; }
    public bool IsFreeZone { get; init; }
    public bool IsReserved { get; init; }

    public static WmsLocationMasterRow ParseWarehouse(JsonElement row) => Common(row, "tblWarehouse", "intWarehouseID") with
    {
        Name = OrderJson.Text(row, "strName"),
        Street1 = OrderJson.Text(row, "strAddress1"),
        Street2 = OrderJson.Text(row, "strAddress2"),
        City = OrderJson.Text(row, "strCity"),
        PostalCode = OrderJson.Text(row, "strZip"),
        CountryId = OrderJson.Key(row, "intCountryID"),
        Phone = OrderJson.Text(row, "strPhone"),
        Fax = OrderJson.Text(row, "strFax"),
        IsRepair = OrderJson.Flag(row, "IsRepair"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
    };

    public static WmsLocationMasterRow ParseFloor(JsonElement row) => Common(row, "tblWarehouseFloor", "intWFloorID") with
    {
        Name = OrderJson.Text(row, "strFloorName"),
        Volume = OrderJson.Decimal(row, "decVolume"),
    };

    public static WmsLocationMasterRow ParseRack(JsonElement row) => Common(row, "tblWarehouseRack", "intWRackID") with
    {
        Name = OrderJson.Text(row, "strRackName"),
        Volume = OrderJson.Decimal(row, "decVolume"),
        PalletCapacity = OrderJson.NullableInt(row, "intQtyPalette"),
    };

    public static WmsLocationMasterRow ParseBin(JsonElement row) => Common(row, "tblWarehouseBin", "intWBinID") with
    {
        Name = OrderJson.Text(row, "strBinName"),
        Volume = OrderJson.Decimal(row, "decVolume"),
        LengthCm = WmsLegacyValues.NullableDecimal(row, "decLength"),
        WidthCm = WmsLegacyValues.NullableDecimal(row, "decWidth"),
        HeightCm = WmsLegacyValues.NullableDecimal(row, "decHeight"),
        IsBonded = OrderJson.Flag(row, "IsOZL"),
        IsFreeZone = OrderJson.Flag(row, "IsZFL"),
        IsReserved = OrderJson.Flag(row, "IsReserve"),
    };

    private static WmsLocationMasterRow Common(JsonElement row, string table, string idColumn) => new()
    {
        Table = table,
        IdColumn = idColumn,
        Id = LegacyJson.ReadRequiredInt(row, idColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Abbreviation = OrderJson.Text(row, "strAbbr"),
    };
}

/// <summary>Seriennummer aus <c>WMS_tblItemSerialNo.json</c> bzw. (ERP) <c>tblItemSerialNo.json</c>.</summary>
public sealed record WmsSerialRow : WmsLegacyRow
{
    public const string IdColumn = "intSerialID";

    public int ItemId { get; init; }
    public string? Number { get; init; }
    public int Status { get; init; }
    public bool IsPrinted { get; init; }

    /// <summary><c>intMappingID</c> wie gespeichert: <c>null</c> = leer (NULL), 0 = kein Bezug.</summary>
    public int? MappingId { get; init; }

    /// <summary>Art der Zuordnung (WMS: 7 = Bestandszeile); leer, wenn die Zuordnung fehlt.</summary>
    public int? MappingType { get; init; }

    /// <summary>Übergeordnete Zuordnung (WMS: das Fach der Bestandszeile).</summary>
    public int? MappingParentId { get; init; }

    public bool IsMappingDeleted { get; init; }

    /// <summary><c>intOrderDID</c> (nur WMS).</summary>
    public int OrderLineId { get; init; }

    /// <summary>ERP: der Artikel führt Seriennummern (<c>tblItem.IsSerialNo</c>); WMS: nicht geliefert.</summary>
    public bool? ItemHasSerialNumbers { get; init; }

    public DateTime? CreatedAt { get; init; }
    public string? CreatedByName { get; init; }

    public static WmsSerialRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        ItemId = OrderJson.Key(row, "intItemID"),
        Number = OrderJson.Text(row, "strSerialNo"),
        Status = OrderJson.Int(row, "intStatus"),
        IsPrinted = OrderJson.Flag(row, "IsPrinted"),
        MappingId = OrderJson.NullableInt(row, "intMappingID"),
        MappingType = OrderJson.NullableInt(row, "intMappingType"),
        MappingParentId = OrderJson.NullableInt(row, "intMappingParentID"),
        IsMappingDeleted = string.Equals(OrderJson.Text(row, "strMappingStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase),
        OrderLineId = OrderJson.Key(row, "intOrderDID"),
        ItemHasSerialNumbers = row.TryGetProperty("IsItemSerialNo", out _) ? OrderJson.Flag(row, "IsItemSerialNo") : null,
        CreatedAt = OrderJson.Moment(row, "dtmCreatedDate"),
        CreatedByName = OrderJson.Text(row, "strCreatedByName"),
    };
}

/// <summary>Zeile des Seriennummer-Journals (WMS und ERP).</summary>
public sealed record WmsSerialJournalRow : WmsLegacyRow
{
    public const string IdColumn = "intSerialJournalID";

    public int SerialId { get; init; }
    public int ItemId { get; init; }
    public int RentAccountLineId { get; init; }
    public int OrderLineId { get; init; }
    public int CustomerId { get; init; }
    public int MappingId { get; init; }
    public int? MappingType { get; init; }
    public int? MappingParentId { get; init; }
    public int MoveType { get; init; }
    public int Status { get; init; }
    public string? Remarks { get; init; }
    public int ReadCount { get; init; }
    public string? AssetNumber { get; init; }
    public int QueueId { get; init; }
    public DateTime? CreatedAt { get; init; }
    public string? CreatedByName { get; init; }

    public static WmsSerialJournalRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        SourceDb = Source(row),
        SerialId = OrderJson.Key(row, "intSerialID"),
        ItemId = OrderJson.Key(row, "intItemID"),
        RentAccountLineId = OrderJson.Key(row, "intRentAccountDID"),
        OrderLineId = OrderJson.Key(row, "intOrderDID"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        MappingId = OrderJson.Key(row, "intMappingID"),
        MappingType = OrderJson.NullableInt(row, "intMappingType"),
        MappingParentId = OrderJson.NullableInt(row, "intMappingParentID"),
        MoveType = OrderJson.Int(row, "intMoveType"),
        Status = OrderJson.Int(row, "intStatus"),
        Remarks = OrderJson.Text(row, "strRemarks"),
        ReadCount = OrderJson.Int(row, "intReadCount"),
        AssetNumber = OrderJson.Text(row, "strAssetNo"),
        QueueId = OrderJson.Key(row, "intQueueID"),
        CreatedAt = OrderJson.Moment(row, "dtmCreatedDate"),
        CreatedByName = OrderJson.Text(row, "strCreatedByName"),
    };
}

/// <summary>Zähler aus <c>WMS_xst_AutoId.json</c> (nur <c>ITEMSERIAL_*</c>).</summary>
public sealed record WmsCounterRow : WmsLegacyRow
{
    public string TableName { get; init; } = string.Empty;
    public long Value { get; init; }

    public static WmsCounterRow Parse(JsonElement row) => new()
    {
        SourceDb = Source(row),
        TableName = OrderJson.Text(row, "strTableName")?.Trim() ?? string.Empty,
        Value = LegacyJson.ReadInt(row, "intTableId") ?? 0,
    };
}

/// <summary>Auftrag aus <c>WMS_tblOrder.json</c> (nur die Spalten, die die Übernahme braucht).</summary>
public sealed record WmsOrderRow : WmsLegacyRow
{
    public const string IdColumn = "intOrderID";

    public int ReferenceOrderId { get; init; }
    public int OrderNumber { get; init; }
    public int OrderType { get; init; }
    public int Status { get; init; }
    public int CustomerId { get; init; }
    public int OrderUserId { get; init; }
    public string? Title { get; init; }
    public DateTime? OrderDate { get; init; }
    public string? CustomerOrderNumber { get; init; }
    public string? Notes { get; init; }
    public int ClientId { get; init; }
    public int ClientBranchId { get; init; }

    // Kontakt und Kostenstelle für die Portaldaten (usp_WEBAPI_ORDE_GetOrder.sql:226-230; Nachzug W6, WUP).
    public string? ContactPerson { get; init; }
    public string? ContactPhone { get; init; }
    public string? ContactMobile { get; init; }
    public string? ContactEmail { get; init; }

    /// <summary><c>strContactFax</c>: Kostenstelle des Portals (<c>usp_WEBAPI_ORDE_GetOrder.sql:226</c>).</summary>
    public string? CostCenter { get; init; }

    public static WmsOrderRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        ReferenceOrderId = OrderJson.Key(row, "intReferenceOrderID"),
        OrderNumber = OrderJson.Int(row, "intOrderNo"),
        OrderType = OrderJson.Int(row, "intOrderTyp"),
        Status = OrderJson.Int(row, "intOrderStatus"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        OrderUserId = OrderJson.Key(row, "intOrderUserID"),
        Title = OrderJson.Text(row, "strOrderTitle"),
        OrderDate = OrderJson.Moment(row, "dtmOrderDate"),
        CustomerOrderNumber = OrderJson.Text(row, "strCustomerOrderNo1"),
        Notes = OrderJson.Text(row, "strNotes"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
        ClientBranchId = OrderJson.Key(row, "intCompDepBraID"),
        ContactPerson = OrderJson.Text(row, "strContacPerson1"),
        ContactPhone = OrderJson.Text(row, "strContacTel1"),
        ContactMobile = OrderJson.Text(row, "strContactMobile"),
        ContactEmail = OrderJson.Text(row, "strContactEMail"),
        CostCenter = OrderJson.Text(row, "strContactFax"),
    };
}

/// <summary>
/// Adresse eines Auftrags aus <c>WMS_tblOrderAddress.json</c> (je Etappe, Art 1 «von», 2 «nach»; Nachzug W6, WUP).
/// Das Portal schrieb Gebäude-Nr. → <c>strCompanyName</c>, Adresszeile 3 → <c>strFloor</c>, Gebäudecode →
/// <c>strDistance</c> (WR-P28, <c>usp_WEBAPI_ORDE_SaveOrder.sql:543</c>, <c>:554-555</c>).
/// </summary>
public sealed record WmsOrderAddressRow : WmsLegacyRow
{
    public const string IdColumn = "intOrderAddressID";

    public int OrderId { get; init; }
    public int TaskId { get; init; }
    public int Type { get; init; }
    public int Sort { get; init; }
    public string? CompanyName { get; init; }
    public string? Name { get; init; }
    public string? FirstName { get; init; }
    public string? Address1 { get; init; }
    public string? Address2 { get; init; }
    public string? Zip { get; init; }
    public string? City { get; init; }
    public int CountryId { get; init; }
    public string? Phone { get; init; }
    public string? Mobile { get; init; }
    public string? Floor { get; init; }
    public string? Distance { get; init; }
    public string? Remarks { get; init; }

    public static WmsOrderAddressRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        Type = OrderJson.Int(row, "intType"),
        Sort = OrderJson.Int(row, "intSort"),
        CompanyName = OrderJson.Text(row, "strCompanyName"),
        Name = OrderJson.Text(row, "strName"),
        FirstName = OrderJson.Text(row, "strFirstName"),
        Address1 = OrderJson.Text(row, "strAddress1"),
        Address2 = OrderJson.Text(row, "strAddress2"),
        Zip = OrderJson.Text(row, "strZip"),
        City = OrderJson.Text(row, "strCity"),
        CountryId = OrderJson.Key(row, "intCountryID"),
        Phone = OrderJson.Text(row, "strPhone1"),
        Mobile = OrderJson.Text(row, "strMobile"),
        Floor = OrderJson.Text(row, "strFloor"),
        Distance = OrderJson.Text(row, "strDistance"),
        Remarks = OrderJson.Text(row, "strRemarks"),
    };
}

/// <summary>Etappe aus <c>WMS_tblOrderTask.json</c>.</summary>
public sealed record WmsTaskRow : WmsLegacyRow
{
    public const string IdColumn = "intOrderTaskID";

    public int OrderId { get; init; }
    public int ReferenceTaskId { get; init; }
    public int Status { get; init; }
    public int TaskNumber { get; init; }

    /// <summary>
    /// <c>intStatusTransfer</c>: Personal-Nr. (<c>intAbacusID</c>) des Benutzers, der die Etappe am Gerät gesperrt hat
    /// (<c>usp_WMS_SD_ORDE_SaveOrderStatus.sql:58</c>); 0 = frei.
    /// </summary>
    public int StatusTransfer { get; init; }

    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }
    public string? Remarks { get; init; }
    public int ClientId { get; init; }

    // Für die Anlage fehlender ERP-Aufträge (wms-orders --create-missing): Felder der Etappe 1 von CreateWarehouseOrder.
    public DateTime? TimeFrom { get; init; }
    public DateTime? TimeTo { get; init; }
    public DateTime? GrossTimeFrom { get; init; }
    public DateTime? GrossTimeTo { get; init; }
    public string? DateTimeText { get; init; }
    public string? Volume { get; init; }
    public string? Instructions { get; init; }
    public string? AuxiliaryMaterial { get; init; }
    public string? Packing { get; init; }
    public bool ShowInScheduling { get; init; }

    public static WmsTaskRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        ReferenceTaskId = OrderJson.Key(row, "intReferenceOrderTaskID"),
        Status = OrderJson.Int(row, "intStatus"),
        TaskNumber = OrderJson.Int(row, "intTaskNumber"),
        StatusTransfer = OrderJson.Int(row, "intStatusTransfer"),
        DateFrom = OrderJson.Moment(row, "dtmDateFrom"),
        DateTo = OrderJson.Moment(row, "dtmDateTo"),
        Remarks = OrderJson.Text(row, "strRemarks"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
        TimeFrom = OrderJson.Moment(row, "dtmTimeFrom"),
        TimeTo = OrderJson.Moment(row, "dtmTimeTo"),
        GrossTimeFrom = OrderJson.Moment(row, "dtmGrossTimeFrom"),
        GrossTimeTo = OrderJson.Moment(row, "dtmGrossTimeTo"),
        DateTimeText = OrderJson.Text(row, "strDateTimeDesc"),
        Volume = OrderJson.Text(row, "strVolume"),
        Instructions = OrderJson.Text(row, "strInstruction"),
        AuxiliaryMaterial = OrderJson.Text(row, "strAuxMaterial"),
        Packing = OrderJson.Text(row, "strPacking"),
        ShowInScheduling = OrderJson.Flag(row, "IsShowInScheduling"),
    };
}

/// <summary>Position aus <c>WMS_tblOrderDetail.json</c> mit den Angaben der Artikelgruppe und des Artikels.</summary>
public sealed record WmsOrderDetailRow : WmsLegacyRow
{
    public const string IdColumn = "intOrderDID";

    public int OrderId { get; init; }
    public int TaskId { get; init; }
    public int ReferenceLineId { get; init; }
    public int ItemId { get; init; }
    public decimal Duration { get; init; }
    public bool HasDuration { get; init; }
    public decimal Quantity { get; init; }
    public decimal DeliveredQuantity { get; init; }
    public decimal Price { get; init; }
    public int Status { get; init; }
    public int LineType { get; init; }
    public string? Room { get; init; }
    public int GroupType { get; init; }
    public int GroupClientId { get; init; }
    public int ItemClientId { get; init; }
    public bool ItemHasSerialNumbers { get; init; }
    public string? ItemNumber { get; init; }

    public static WmsOrderDetailRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        ReferenceLineId = OrderJson.Key(row, "intReferenceOrderDID"),
        ItemId = OrderJson.Key(row, "intItemID"),
        Duration = OrderJson.Decimal(row, "decHRPeriod"),
        HasDuration = WmsLegacyValues.NullableDecimal(row, "decHRPeriod") is not null,
        Quantity = OrderJson.Decimal(row, "decQty"),
        DeliveredQuantity = OrderJson.Decimal(row, "decQtyDelivered"),
        Price = OrderJson.Decimal(row, "decPrice"),
        Status = OrderJson.Int(row, "intStatus", 15),
        LineType = OrderJson.Int(row, "intOrderTyp"),
        Room = OrderJson.Text(row, "strRoom"),
        GroupType = OrderJson.Int(row, "intGroupType"),
        GroupClientId = OrderJson.Key(row, "intGroupCompDepID"),
        ItemClientId = OrderJson.Key(row, "intItemCompDepID"),
        ItemHasSerialNumbers = OrderJson.Flag(row, "IsItemSerialNo"),
        ItemNumber = OrderJson.Text(row, "strItemNo"),
    };
}

/// <summary>Eine Zeile der Preismodell-Tabellen (<c>WMS_tblItemPriceModel*</c>); nicht gelieferte Spalten bleiben leer.</summary>
public sealed record WmsPriceRow : WmsLegacyRow
{
    public string Table { get; init; } = string.Empty;
    public string IdColumn { get; init; } = string.Empty;
    public int ModelId { get; init; }
    public int StepId { get; init; }
    public int ParentStepId { get; init; }
    public int CategoryId { get; init; }
    public int DistanceId { get; init; }
    public int LineType { get; init; }
    public string? Description { get; init; }
    public decimal Price { get; init; }
    public decimal KmFrom { get; init; }
    public decimal KmTo { get; init; }
    public bool ShowInPortal { get; init; }
    public int ClientId { get; init; }

    public static WmsPriceRow ParseModel(JsonElement row) => Common(row, "tblItemPriceModel", "intItemPriceModelID") with
    {
        Description = OrderJson.Text(row, "strDescription"),
    };

    public static WmsPriceRow ParseStep(JsonElement row) => Common(row, "tblItemPriceModelSteps", "intItemPriceModelStepsID") with
    {
        ModelId = OrderJson.Key(row, "intItemPriceModelID"),
        LineType = OrderJson.Int(row, "intOrderTyp"),
        Description = OrderJson.Text(row, "strDescription"),
    };

    public static WmsPriceRow ParseStepGroup(JsonElement row) => Common(row, "tblItemPriceModelStepsGroup", "intPriceModelStepsGroupID") with
    {
        StepId = OrderJson.Key(row, "intItemPriceModelStepsID"),
        ParentStepId = OrderJson.Key(row, "intItemPriceModelStepsParentID"),
        LineType = OrderJson.Int(row, "intOrderTyp"),
        Description = OrderJson.Text(row, "strDescription"),
    };

    public static WmsPriceRow ParseDistance(JsonElement row) => Common(row, "tblItemPriceModelDistance", "intItemPriceModelDistanceID") with
    {
        Description = OrderJson.Text(row, "strDescription"),
        KmFrom = OrderJson.Decimal(row, "decKmFrom"),
        KmTo = OrderJson.Decimal(row, "decKmTo"),
        ShowInPortal = OrderJson.Flag(row, "IsShowWeb"),
    };

    public static WmsPriceRow ParsePrice(JsonElement row) => Common(row, "tblItemPriceModelDetail", "intItemPriceModelDID") with
    {
        ModelId = OrderJson.Key(row, "intItemPriceModelID"),
        CategoryId = OrderJson.Key(row, "intItemCatID"),
        DistanceId = OrderJson.Key(row, "intItemPriceModelDistanceID"),
        StepId = OrderJson.Key(row, "intItemPriceModelStepsID"),
        Price = OrderJson.Decimal(row, "decPrice"),
    };

    private static WmsPriceRow Common(JsonElement row, string table, string idColumn) => new()
    {
        Table = table,
        IdColumn = idColumn,
        Id = LegacyJson.ReadRequiredInt(row, idColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        ClientId = OrderJson.Key(row, "intCompDepID"),
    };
}

/// <summary>Lauf der Bestandshistorie aus <c>WMS_xst_trtWMSStockHistoryQueue.json</c> (mit Summen und Zahl der Lagerorte).</summary>
public sealed record WmsHistoryRunRow : WmsLegacyRow
{
    public const string IdColumn = "intWMSStockHistoryQueueID";

    public DateTime? Date { get; init; }
    public int ClientId { get; init; }
    public int TotalId { get; init; }
    public decimal Pallets { get; init; }
    public decimal TotalQuantity { get; init; }
    public int TotalRows { get; init; }
    public int DetailRows { get; init; }
    public int? LocationCount { get; init; }

    public static WmsHistoryRunRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Date = OrderJson.Moment(row, "dtmDate"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
        TotalId = OrderJson.Key(row, "intWMSStockHistoryTotalID"),
        Pallets = OrderJson.Decimal(row, "decTotalPalette"),
        TotalQuantity = OrderJson.Decimal(row, "decTotalQty"),
        TotalRows = OrderJson.Int(row, "intTotalRows"),
        DetailRows = OrderJson.Int(row, "intDetailRows"),
        LocationCount = OrderJson.NullableInt(row, "intLocationCount"),
    };
}

/// <summary>Detailzeile der Bestandshistorie aus <c>WMS_xst_trtWMSStockHistoryDetail.json</c>.</summary>
public sealed record WmsHistoryLineRow : WmsLegacyRow
{
    public const string IdColumn = "intWMSStockHistoryDetailID";

    public int RunId { get; init; }
    public int ItemId { get; init; }
    public string? ItemName { get; init; }
    public string? ItemNumber { get; init; }
    /// <summary><c>intMappingID</c>: Zuordnung der Seriennummern (Art 7, Bestandszeile), nicht des Fachs.</summary>
    public int? MappingId { get; init; }

    /// <summary>Art der Zuordnung (7); aus dem Baum oder dem Löschprotokoll des Exports.</summary>
    public int? MappingType { get; init; }

    /// <summary>Übergeordnete Zuordnung: das Fach der Bestandszeile.</summary>
    public int? MappingParentId { get; init; }

    public string? LocationCode { get; init; }
    public decimal Quantity { get; init; }

    public static WmsHistoryLineRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        SourceDb = Source(row),
        RunId = OrderJson.Key(row, "intWMSStockHistoryQueueID"),
        ItemId = OrderJson.Key(row, "intItemID"),
        ItemName = OrderJson.Text(row, "strItemDesc"),
        ItemNumber = OrderJson.Text(row, "strItemNo"),
        MappingId = OrderJson.NullableInt(row, "intMappingID"),
        MappingType = OrderJson.NullableInt(row, "intMappingType"),
        MappingParentId = OrderJson.NullableInt(row, "intMappingParentID"),
        LocationCode = OrderJson.Text(row, "strWarehouseLocation"),
        Quantity = OrderJson.Decimal(row, "decQty"),
    };
}

/// <summary>Kopfzeile eines Dokuments aus <c>WMS_tblDocument.json</c> (ohne Inhalt).</summary>
public sealed record WmsDocumentRow : WmsLegacyRow
{
    public const string IdColumn = "intDocID";

    public int ReferenceDocumentId { get; init; }
    public int ClientId { get; init; }
    public long Bytes { get; init; }

    public static WmsDocumentRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        SourceDb = Source(row),
        ReferenceDocumentId = OrderJson.Key(row, "intReferenceDocID"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
        Bytes = (long)OrderJson.Decimal(row, "intDocumentBytes"),
    };
}

/// <summary>Freigabe aus <c>WMS_tblWarehouseShare.json</c> (nur gezählt).</summary>
public sealed record WmsShareRow : WmsLegacyRow
{
    public const string IdColumn = "intWShareID";

    public int MappingId { get; init; }
    public int ClientId { get; init; }

    public static WmsShareRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        SourceDb = Source(row),
        MappingId = OrderJson.Key(row, "intMappingID"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
    };
}
