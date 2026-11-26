using System.Text.Json;

namespace Helios.LegacyImport;

// Zeilen der Exporte der Offerte (tools/Helios.LegacyImport/exports/offers.*.sql,
// offer-positions.*.sql, offer-calculations.*.sql). Verweise stehen als Schlüssel des
// Altsystems; 0 heisst «keiner». Spaltennamen nach output/db/XS_ERP_V250_Welti/sql/tables/.

/// <summary>Leichte Zeile aus <c>tblQuotation.json</c> für die Planung der Offertnummern.</summary>
public sealed record LegacyOfferNumberRow(int Id, string? Number, int CompanyId, bool IsDeleted, DateTime? CreatedAt)
{
    public static LegacyOfferNumberRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intQuotationID"),
            LegacyJson.ReadText(row, "strQuotationNo"),
            OfferLegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadDateTime(row, "dtmCreatedDate"));
}

/// <summary>Eine Zeile aus <c>tblQuotation</c> (<c>exports/offers.tblQuotation.sql</c>).</summary>
public sealed record LegacyOfferRow
{
    public required int Id { get; init; }

    public string? Number { get; init; }

    /// <summary><c>intOrderStatus</c>; leer = 1.</summary>
    public int StatusNumber { get; init; } = 1;

    public int CustomerLegacyId { get; init; }

    public int AddressLegacyId { get; init; }

    public int ContactLegacyId { get; init; }

    /// <summary><c>intAcountAddrID</c> («Firma/Account»).</summary>
    public int InvoiceAddressLegacyId { get; init; }

    public int InvoiceContactLegacyId { get; init; }

    /// <summary><c>intAgentAddrID</c> (Buchungsagent).</summary>
    public int BookingAgentAddressLegacyId { get; init; }

    public int BookingAgentContactLegacyId { get; init; }

    public int OriginAgentAddressLegacyId { get; init; }

    public int OriginAgentContactLegacyId { get; init; }

    public int DestinationAgentAddressLegacyId { get; init; }

    public int DestinationAgentContactLegacyId { get; init; }

    /// <summary><c>intVersion</c>; leer, wenn NULL.</summary>
    public int? EditionNumber { get; init; }

    public string? Title { get; init; }

    public DateTime? OfferDate { get; init; }

    public DateTime? FirstContactDate { get; init; }

    public DateTime? SurveyDate { get; init; }

    /// <summary><c>strCustomerOrderNo1</c> («Referenz»).</summary>
    public string? Reference { get; init; }

    /// <summary><c>intQuotationUserID</c> (Sachbearbeiter).</summary>
    public int ClerkUserLegacyId { get; init; }

    /// <summary><c>intExternalUserID</c> (Berater/Vermittler).</summary>
    public int ConsultantUserLegacyId { get; init; }

    /// <summary><c>intAccountManagerUserID</c> (Verkäufer).</summary>
    public int SalesUserLegacyId { get; init; }

    public int CurrencyLegacyId { get; init; }

    public bool IsFlatRate { get; init; }

    public decimal NetFlatRate { get; init; }

    public decimal DiscountAmount { get; init; }

    public decimal GrossFlatRate { get; init; }

    public decimal NetFlatRateForeign { get; init; }

    public decimal DiscountAmountForeign { get; init; }

    public decimal GrossFlatRateForeign { get; init; }

    /// <summary><c>decDiscount</c> (Gesamtrabatt).</summary>
    public decimal DiscountPercent { get; init; }

    public string? ContactPerson1 { get; init; }

    public string? ContactPerson2 { get; init; }

    public string? ContactPhone1 { get; init; }

    public string? ContactPhone2 { get; init; }

    public string? ContactMobile { get; init; }

    public string? ContactFax { get; init; }

    public string? ContactEmail { get; init; }

    public DateTime? ContactTime1 { get; init; }

    public DateTime? ContactTime2 { get; init; }

    public bool IsVisitRequired { get; init; }

    public int ContactTypeNumber { get; init; }

    public int DeliveryTypeNumber { get; init; }

    /// <summary><c>strNotes</c> (interne Notizen, vereinzelt RTF).</summary>
    public string? Notes { get; init; }

    /// <summary><c>intNotAcceptType</c> (Ablehnungsgrund).</summary>
    public int DeclineReasonNumber { get; init; }

    public string? DeclineText { get; init; }

    public int PriceListLegacyId { get; init; }

    public int CleaningStatusNumber { get; init; }

    public int CleaningCompanyAddressLegacyId { get; init; }

    public string? VolumeText { get; init; }

    /// <summary><c>intPaymentType</c> (Zahlungskondition).</summary>
    public int PaymentTermNumber { get; init; }

    /// <summary><c>strValue</c> («Objekt»).</summary>
    public string? ObjectText { get; init; }

    public int DepartmentLegacyId { get; init; }

    public int BranchLegacyId { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public required LegacyStamp Stamp { get; init; }

    /// <summary>Spalten ohne Feld in der Maske (Entwurf 2.5); nur gezählt.</summary>
    public LegacyOfferUnusedColumns Unused { get; init; } = new();

    public static LegacyOfferRow Parse(JsonElement row) =>
        new()
        {
            Id = LegacyJson.ReadRequiredInt(row, "intQuotationID"),
            Number = LegacyJson.ReadText(row, "strQuotationNo"),
            StatusNumber = LegacyJson.ReadInt(row, "intOrderStatus") ?? 1,
            CustomerLegacyId = OfferLegacyJson.ReadInt(row, "intCustomerID"),
            AddressLegacyId = OfferLegacyJson.ReadInt(row, "intAddrID"),
            ContactLegacyId = OfferLegacyJson.ReadInt(row, "intAddrDID"),
            InvoiceAddressLegacyId = OfferLegacyJson.ReadInt(row, "intAcountAddrID"),
            InvoiceContactLegacyId = OfferLegacyJson.ReadInt(row, "intAcountAddrDID"),
            BookingAgentAddressLegacyId = OfferLegacyJson.ReadInt(row, "intAgentAddrID"),
            BookingAgentContactLegacyId = OfferLegacyJson.ReadInt(row, "intAgentAddrDID"),
            OriginAgentAddressLegacyId = OfferLegacyJson.ReadInt(row, "intOriginAgentAddrID"),
            OriginAgentContactLegacyId = OfferLegacyJson.ReadInt(row, "intOriginAgentAddrDID"),
            DestinationAgentAddressLegacyId = OfferLegacyJson.ReadInt(row, "intDestinationAgentAddrID"),
            DestinationAgentContactLegacyId = OfferLegacyJson.ReadInt(row, "intDestinationAgentAddrDID"),
            EditionNumber = LegacyJson.ReadInt(row, "intVersion"),
            Title = LegacyJson.ReadText(row, "strQuotationTitle"),
            OfferDate = LegacyJson.ReadDateTime(row, "dtmQuotationDate"),
            FirstContactDate = LegacyJson.ReadDateTime(row, "dtmFirstContactDate"),
            SurveyDate = LegacyJson.ReadDateTime(row, "dtmSurveyDate"),
            Reference = LegacyJson.ReadText(row, "strCustomerOrderNo1"),
            ClerkUserLegacyId = OfferLegacyJson.ReadInt(row, "intQuotationUserID"),
            ConsultantUserLegacyId = OfferLegacyJson.ReadInt(row, "intExternalUserID"),
            SalesUserLegacyId = OfferLegacyJson.ReadInt(row, "intAccountManagerUserID"),
            CurrencyLegacyId = OfferLegacyJson.ReadInt(row, "intCurrencyID"),
            IsFlatRate = LegacyJson.ReadFlag(row, "IsFlatRate"),
            NetFlatRate = OfferLegacyJson.ReadDecimal(row, "decNetFlatRate"),
            DiscountAmount = OfferLegacyJson.ReadDecimal(row, "decDiscAmount"),
            GrossFlatRate = OfferLegacyJson.ReadDecimal(row, "decGrossFlatRate"),
            NetFlatRateForeign = OfferLegacyJson.ReadDecimal(row, "decNetFlatRateFC"),
            DiscountAmountForeign = OfferLegacyJson.ReadDecimal(row, "decDiscAmountFC"),
            GrossFlatRateForeign = OfferLegacyJson.ReadDecimal(row, "decGrossFlatRateFC"),
            DiscountPercent = OfferLegacyJson.ReadDecimal(row, "decDiscount"),
            ContactPerson1 = LegacyJson.ReadText(row, "strContacPerson1"),
            ContactPerson2 = LegacyJson.ReadText(row, "strContacPerson2"),
            ContactPhone1 = LegacyJson.ReadText(row, "strContacTel1"),
            ContactPhone2 = LegacyJson.ReadText(row, "strContacTel2"),
            ContactMobile = LegacyJson.ReadText(row, "strContactMobile"),
            ContactFax = LegacyJson.ReadText(row, "strContactFax"),
            ContactEmail = LegacyJson.ReadText(row, "strContactEMail"),
            ContactTime1 = LegacyJson.ReadDateTime(row, "dtmContactTime1"),
            ContactTime2 = LegacyJson.ReadDateTime(row, "dtmContactTime2"),
            IsVisitRequired = LegacyJson.ReadFlag(row, "IsVisitRequired"),
            ContactTypeNumber = OfferLegacyJson.ReadInt(row, "intContactType"),
            DeliveryTypeNumber = OfferLegacyJson.ReadInt(row, "intDeliveryType"),
            Notes = LegacyJson.ReadText(row, "strNotes"),
            DeclineReasonNumber = OfferLegacyJson.ReadInt(row, "intNotAcceptType"),
            DeclineText = LegacyJson.ReadText(row, "strNotAcceptText"),
            PriceListLegacyId = OfferLegacyJson.ReadInt(row, "intPriceID"),
            CleaningStatusNumber = OfferLegacyJson.ReadInt(row, "intCleaningOfferStatus"),
            CleaningCompanyAddressLegacyId = OfferLegacyJson.ReadInt(row, "intCleaningOfferAddrID"),
            VolumeText = LegacyJson.ReadText(row, "strVolume"),
            PaymentTermNumber = OfferLegacyJson.ReadInt(row, "intPaymentType"),
            ObjectText = LegacyJson.ReadText(row, "strValue"),
            DepartmentLegacyId = OfferLegacyJson.ReadInt(row, "intCompDepID"),
            BranchLegacyId = OfferLegacyJson.ReadInt(row, "intCompDepBraID"),
            CompanyId = OfferLegacyJson.ReadInt(row, "intCompanyID"),
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
            Unused = new LegacyOfferUnusedColumns
            {
                OrderType = OfferLegacyJson.ReadInt(row, "intOrderTyp"),
                IsResponsiblePersonFilled = LegacyJson.ReadFlag(row, "IsResponsiblePersonFilled"),
                IsExport = LegacyJson.ReadFlag(row, "IsExport"),
                IsCashInvoice = LegacyJson.ReadFlag(row, "IsCashInvoice"),
                IsNotAccepted = LegacyJson.ReadFlag(row, "IsNotAccepted"),
                CarrierType = OfferLegacyJson.ReadInt(row, "intCarrierType"),
                Discount2 = OfferLegacyJson.ReadDecimal(row, "decDiscount2"),
                Discount3 = OfferLegacyJson.ReadDecimal(row, "decDiscount3"),
                Discount4 = OfferLegacyJson.ReadDecimal(row, "decDiscount4"),
                WeightKg = OfferLegacyJson.ReadDecimal(row, "decWeightKg"),
                WeightLbs = OfferLegacyJson.ReadDecimal(row, "decWeightLbs"),
                PickupDate = LegacyJson.ReadDateTime(row, "dtmPickupDate"),
                DeliveryDate = LegacyJson.ReadDateTime(row, "dtmDeliveryDate"),
                PackingDate = LegacyJson.ReadDateTime(row, "dtmPackingDate"),
                CollisCount = OfferLegacyJson.ReadInt(row, "intNoOfCollis"),
                IsDurationFilled = LegacyJson.ReadFlag(row, "IsDurationFilled"),
                SuccessType = OfferLegacyJson.ReadInt(row, "intQuotationSuccessType"),
            },
        };
}

/// <summary>
/// Spalten aus <c>tblQuotation</c> ohne Feld im neuen System (Entwurf Offerte 2.5 und 9.1). Der
/// Bericht zählt, wie viele Offerten einen Wert tragen. Texte werden nicht geliefert, nur ob sie
/// gefüllt sind.
/// </summary>
public sealed record LegacyOfferUnusedColumns
{
    public int OrderType { get; init; }

    public bool IsResponsiblePersonFilled { get; init; }

    public bool IsExport { get; init; }

    public bool IsCashInvoice { get; init; }

    public bool IsNotAccepted { get; init; }

    public int CarrierType { get; init; }

    public decimal Discount2 { get; init; }

    public decimal Discount3 { get; init; }

    public decimal Discount4 { get; init; }

    public decimal WeightKg { get; init; }

    public decimal WeightLbs { get; init; }

    public DateTime? PickupDate { get; init; }

    public DateTime? DeliveryDate { get; init; }

    public DateTime? PackingDate { get; init; }

    public int CollisCount { get; init; }

    public bool IsDurationFilled { get; init; }

    public int SuccessType { get; init; }
}

/// <summary>Eine Zeile aus <c>tblQuotationTask</c> (Etappe, <c>exports/offers.tblQuotationTask.sql</c>).</summary>
public sealed record LegacyOfferStageRow
{
    public required int Id { get; init; }

    public required int OfferLegacyId { get; init; }

    /// <summary><c>intStatus</c>; nicht übernommen (nur gezählt).</summary>
    public int StatusNumber { get; init; }

    /// <summary><c>intTaskNumber</c>; leer, wenn NULL.</summary>
    public int? Number { get; init; }

    public DateTime? DateFrom { get; init; }

    public DateTime? DateTo { get; init; }

    public DateTime? TimeFrom { get; init; }

    public DateTime? TimeTo { get; init; }

    /// <summary><c>strDateTimeDesc</c> («Datum/Zeit (Text)»).</summary>
    public string? DateTimeText { get; init; }

    /// <summary><c>dtmPlannedDate</c>; nicht übernommen (nur gezählt).</summary>
    public DateTime? PlannedDate { get; init; }

    public bool IsOption { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public required LegacyStamp Stamp { get; init; }

    public static LegacyOfferStageRow Parse(JsonElement row) =>
        new()
        {
            Id = LegacyJson.ReadRequiredInt(row, "intQuotationTaskID"),
            OfferLegacyId = OfferLegacyJson.ReadInt(row, "intQuotationID"),
            StatusNumber = OfferLegacyJson.ReadInt(row, "intStatus"),
            Number = LegacyJson.ReadInt(row, "intTaskNumber"),
            DateFrom = LegacyJson.ReadDateTime(row, "dtmDateFrom"),
            DateTo = LegacyJson.ReadDateTime(row, "dtmDateTo"),
            TimeFrom = LegacyJson.ReadDateTime(row, "dtmTimeFrom"),
            TimeTo = LegacyJson.ReadDateTime(row, "dtmTimeTo"),
            DateTimeText = LegacyJson.ReadText(row, "strDateTimeDesc"),
            PlannedDate = LegacyJson.ReadDateTime(row, "dtmPlannedDate"),
            IsOption = LegacyJson.ReadFlag(row, "IsOption"),
            CompanyId = OfferLegacyJson.ReadInt(row, "intCompanyID"),
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        };
}

/// <summary>Eine Zeile aus <c>tblQuotationAddress</c> (Etappenadresse, <c>exports/offers.tblQuotationAddress.sql</c>).</summary>
public sealed record LegacyOfferAddressRow
{
    public required int Id { get; init; }

    public required int OfferLegacyId { get; init; }

    /// <summary><c>intQuotationTaskID</c>; 0, wenn keine Etappe eingetragen ist.</summary>
    public int StageLegacyId { get; init; }

    /// <summary><c>intType</c> (Typgruppe 1106).</summary>
    public int TypeNumber { get; init; }

    /// <summary><c>intSort</c>; leer, wenn NULL.</summary>
    public int? SortOrder { get; init; }

    public string? CompanyName { get; init; }

    public string? Name { get; init; }

    public string? FirstName { get; init; }

    /// <summary><c>strAddress1</c>.</summary>
    public string? Street1 { get; init; }

    /// <summary><c>strAddress2</c>.</summary>
    public string? Street2 { get; init; }

    public string? Zip { get; init; }

    public string? City { get; init; }

    public int CountryLegacyId { get; init; }

    public string? Phone1 { get; init; }

    public string? Phone2 { get; init; }

    public string? Mobile { get; init; }

    public string? Floor { get; init; }

    public string? Distance { get; init; }

    public string? Elevator { get; init; }

    public string? Remarks { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public required LegacyStamp Stamp { get; init; }

    public static LegacyOfferAddressRow Parse(JsonElement row) =>
        new()
        {
            Id = LegacyJson.ReadRequiredInt(row, "intQuotAddressID"),
            OfferLegacyId = OfferLegacyJson.ReadInt(row, "intQuotationID"),
            StageLegacyId = OfferLegacyJson.ReadInt(row, "intQuotationTaskID"),
            TypeNumber = OfferLegacyJson.ReadInt(row, "intType"),
            SortOrder = LegacyJson.ReadInt(row, "intSort"),
            CompanyName = LegacyJson.ReadText(row, "strCompanyName"),
            Name = LegacyJson.ReadText(row, "strName"),
            FirstName = LegacyJson.ReadText(row, "strFirstName"),
            Street1 = LegacyJson.ReadText(row, "strAddress1"),
            Street2 = LegacyJson.ReadText(row, "strAddress2"),
            Zip = LegacyJson.ReadText(row, "strZip"),
            City = LegacyJson.ReadText(row, "strCity"),
            CountryLegacyId = OfferLegacyJson.ReadInt(row, "intCountryID"),
            Phone1 = LegacyJson.ReadText(row, "strPhone1"),
            Phone2 = LegacyJson.ReadText(row, "strPhone2"),
            Mobile = LegacyJson.ReadText(row, "strMobile"),
            Floor = LegacyJson.ReadText(row, "strFloor"),
            Distance = LegacyJson.ReadText(row, "strDistance"),
            Elevator = LegacyJson.ReadText(row, "strElevator"),
            Remarks = LegacyJson.ReadText(row, "strRemarks"),
            CompanyId = OfferLegacyJson.ReadInt(row, "intCompanyID"),
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        };
}

/// <summary>
/// Ein Text einer Offerte in einer Sprache (<c>tblTextDetail</c> über die sieben Textschlüssel von
/// <c>tblQuotation</c>; <c>exports/offers.tblQuotationText.sql</c>).
/// </summary>
/// <param name="TextNo">Nummer des Textschlüssels: 1 bis 7 für <c>intText1_tx_key</c> bis <c>intText7_tx_key</c>.</param>
/// <param name="DetailId"><c>intTxtDID</c>; bei mehreren Zeilen derselben Sprache gilt die jüngste.</param>
public sealed record LegacyOfferTextRow(int OfferLegacyId, int TextNo, int DetailId, int LanguageId, string? LanguageCode, string? Text)
{
    public static LegacyOfferTextRow Parse(JsonElement row) =>
        new(
            OfferLegacyJson.ReadInt(row, "intQuotationID"),
            OfferLegacyJson.ReadInt(row, "intTextNo"),
            OfferLegacyJson.ReadInt(row, "intTxtDID"),
            OfferLegacyJson.ReadInt(row, "intLanguageID"),
            LegacyJson.ReadText(row, "strLangCode"),
            LegacyJson.ReadText(row, "strText"));
}

/// <summary>
/// Ein Text einer Etappe in einer Sprache (Bezeichnung = 1, «weitere Angaben» = 2;
/// <c>exports/offers.tblQuotationTaskText.sql</c>).
/// </summary>
public sealed record LegacyOfferStageTextRow(int OfferLegacyId, int StageLegacyId, int TextNo, int DetailId, int LanguageId, string? LanguageCode, string? Text)
{
    public static LegacyOfferStageTextRow Parse(JsonElement row) =>
        new(
            OfferLegacyJson.ReadInt(row, "intQuotationID"),
            OfferLegacyJson.ReadInt(row, "intQuotationTaskID"),
            OfferLegacyJson.ReadInt(row, "intTextNo"),
            OfferLegacyJson.ReadInt(row, "intTxtDID"),
            OfferLegacyJson.ReadInt(row, "intLanguageID"),
            LegacyJson.ReadText(row, "strLangCode"),
            LegacyJson.ReadText(row, "strText"));
}

/// <summary>Ein Zähler aus <c>xst_AutoId</c> (<c>exports/offers.xst_AutoId.sql</c>).</summary>
/// <param name="LastNumber"><c>intTableId</c>: die zuletzt vergebene laufende Nummer (<c>usp_SYST_GetNextID</c>).</param>
public sealed record LegacyOfferCounterRow(string? Name, int LastNumber)
{
    public static LegacyOfferCounterRow Parse(JsonElement row) =>
        new(LegacyJson.ReadText(row, "strTableName"), OfferLegacyJson.ReadInt(row, "intTableId"));
}

/// <summary>Kopfbeträge einer Offerte (<c>exports/offer-positions.tblQuotationAmounts.sql</c>).</summary>
public sealed record LegacyOfferAmountsRow(
    int OfferLegacyId,
    bool IsFlatRate,
    decimal NetFlatRate,
    decimal DiscountAmount,
    decimal GrossFlatRate,
    decimal NetFlatRateForeign,
    decimal DiscountAmountForeign,
    decimal GrossFlatRateForeign,
    int CompanyId,
    bool IsDeleted)
{
    public static LegacyOfferAmountsRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intQuotationID"),
            LegacyJson.ReadFlag(row, "IsFlatRate"),
            OfferLegacyJson.ReadDecimal(row, "decNetFlatRate"),
            OfferLegacyJson.ReadDecimal(row, "decDiscAmount"),
            OfferLegacyJson.ReadDecimal(row, "decGrossFlatRate"),
            OfferLegacyJson.ReadDecimal(row, "decNetFlatRateFC"),
            OfferLegacyJson.ReadDecimal(row, "decDiscAmountFC"),
            OfferLegacyJson.ReadDecimal(row, "decGrossFlatRateFC"),
            OfferLegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadIsDeleted(row));
}

/// <summary>Eine Zeile aus <c>tblQuotationDetail</c> (Position, <c>exports/offer-positions.tblQuotationDetail.sql</c>).</summary>
public sealed record LegacyOfferPositionRow
{
    public required int Id { get; init; }

    public required int OfferLegacyId { get; init; }

    public int StageLegacyId { get; init; }

    public int ItemLegacyId { get; init; }

    /// <summary><c>decHRPeriod</c> (Stunden bzw. Periode).</summary>
    public decimal Period { get; init; }

    public decimal Quantity { get; init; }

    /// <summary><c>decPrice</c>.</summary>
    public decimal UnitPrice { get; init; }

    public decimal UnitPriceForeign { get; init; }

    public decimal DiscountPercent { get; init; }

    public decimal NetAmount { get; init; }

    public decimal DiscountAmount { get; init; }

    public decimal DiscountAmount2 { get; init; }

    public decimal DiscountAmount3 { get; init; }

    public decimal DiscountAmount4 { get; init; }

    /// <summary><c>decGrossAmount</c> (Zeilentotal).</summary>
    public decimal TotalAmount { get; init; }

    public decimal NetAmountForeign { get; init; }

    public decimal DiscountAmountForeign { get; init; }

    public decimal DiscountAmountForeign2 { get; init; }

    public decimal DiscountAmountForeign3 { get; init; }

    public decimal DiscountAmountForeign4 { get; init; }

    public decimal TotalAmountForeign { get; init; }

    /// <summary><c>intStatus</c>; nicht übernommen (nur gezählt).</summary>
    public int StatusNumber { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public required LegacyStamp Stamp { get; init; }

    /// <summary>Einer der Rabattbeträge 2 bis 4 (Haus- oder Fremdwährung) ist nicht 0 (F-01).</summary>
    public bool HasFurtherDiscounts =>
        DiscountAmount2 != 0m || DiscountAmount3 != 0m || DiscountAmount4 != 0m
        || DiscountAmountForeign2 != 0m || DiscountAmountForeign3 != 0m || DiscountAmountForeign4 != 0m;

    public static LegacyOfferPositionRow Parse(JsonElement row) =>
        new()
        {
            Id = LegacyJson.ReadRequiredInt(row, "intQuotationDID"),
            OfferLegacyId = OfferLegacyJson.ReadInt(row, "intQuotationID"),
            StageLegacyId = OfferLegacyJson.ReadInt(row, "intQuotationTaskID"),
            ItemLegacyId = OfferLegacyJson.ReadInt(row, "intItemID"),
            Period = OfferLegacyJson.ReadDecimal(row, "decHRPeriod"),
            Quantity = OfferLegacyJson.ReadDecimal(row, "decQty"),
            UnitPrice = OfferLegacyJson.ReadDecimal(row, "decPrice"),
            UnitPriceForeign = OfferLegacyJson.ReadDecimal(row, "decPriceFC"),
            DiscountPercent = OfferLegacyJson.ReadDecimal(row, "decDiscount"),
            NetAmount = OfferLegacyJson.ReadDecimal(row, "decNetAmount"),
            DiscountAmount = OfferLegacyJson.ReadDecimal(row, "decDiscAmount"),
            DiscountAmount2 = OfferLegacyJson.ReadDecimal(row, "decDiscAmount2"),
            DiscountAmount3 = OfferLegacyJson.ReadDecimal(row, "decDiscAmount3"),
            DiscountAmount4 = OfferLegacyJson.ReadDecimal(row, "decDiscAmount4"),
            TotalAmount = OfferLegacyJson.ReadDecimal(row, "decGrossAmount"),
            NetAmountForeign = OfferLegacyJson.ReadDecimal(row, "decNetAmountFC"),
            DiscountAmountForeign = OfferLegacyJson.ReadDecimal(row, "decDiscAmountFC"),
            DiscountAmountForeign2 = OfferLegacyJson.ReadDecimal(row, "decDiscAmountFC2"),
            DiscountAmountForeign3 = OfferLegacyJson.ReadDecimal(row, "decDiscAmountFC3"),
            DiscountAmountForeign4 = OfferLegacyJson.ReadDecimal(row, "decDiscAmountFC4"),
            TotalAmountForeign = OfferLegacyJson.ReadDecimal(row, "decGrossAmountFC"),
            StatusNumber = OfferLegacyJson.ReadInt(row, "intStatus"),
            CompanyId = OfferLegacyJson.ReadInt(row, "intCompanyID"),
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        };
}

/// <summary>Eine Zeile aus <c>tblQuotationCarrier</c> (Verkehrsträger, <c>exports/offer-calculations.tblQuotationCarrier.sql</c>).</summary>
public sealed record LegacyOfferCarrierRow
{
    public required int Id { get; init; }

    public required int OfferLegacyId { get; init; }

    public int CarrierTypeNumber { get; init; }

    public int SortOrder { get; init; }

    public int ShippingAddressLegacyId { get; init; }

    public int ShippingContactLegacyId { get; init; }

    public int LiftvanCount { get; init; }

    /// <summary><c>strBLNo</c>.</summary>
    public string? BillOfLadingNo { get; init; }

    public string? SealNo { get; init; }

    public string? ContainerNo { get; init; }

    public DateTime? EtsDate { get; init; }

    public string? EtsCity { get; init; }

    public DateTime? EtaDate { get; init; }

    public string? EtaCity { get; init; }

    public int SkyboxCount { get; init; }

    public string? Awb { get; init; }

    public string? Airline { get; init; }

    public string? ShipName { get; init; }

    /// <summary><c>strPortOfArrival</c>, in der Maske «Motor-Fahrzeug».</summary>
    public string? PortOfArrival { get; init; }

    /// <summary><c>strPortOfDeparture</c>, in der Maske «Chargeable weight(lbs)».</summary>
    public string? PortOfDeparture { get; init; }

    public decimal VolumeM3 { get; init; }

    public decimal VolumeCuft { get; init; }

    public decimal WeightCuft { get; init; }

    public decimal WeightKg { get; init; }

    public decimal WeightLbs { get; init; }

    public DateTime? PickupDate { get; init; }

    public DateTime? DeliveryDate { get; init; }

    public DateTime? PackingDate { get; init; }

    public int CollisCount { get; init; }

    public string? Duration { get; init; }

    /// <summary><c>decAmountFC</c>: Summe des Altsystems über alle Zeilen ausser «Total» (F-13).</summary>
    public decimal AmountForeign { get; init; }

    public decimal Amount { get; init; }

    public decimal ProfitPercent { get; init; }

    public decimal ProfitAmount { get; init; }

    public decimal AmountSell { get; init; }

    /// <summary>Spalten ohne Feld im neuen System (Entwurf 9.1): Preis VK, MwSt., ef. Menge, ef. Betrag, Währung.</summary>
    public bool HasUnusedValues { get; init; }

    public bool IsPrint { get; init; }

    public bool IsActive { get; init; }

    public bool IsApproved { get; init; }

    public string? Description { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public required LegacyStamp Stamp { get; init; }

    public static LegacyOfferCarrierRow Parse(JsonElement row) =>
        new()
        {
            Id = LegacyJson.ReadRequiredInt(row, "intQuotCarrierID"),
            OfferLegacyId = OfferLegacyJson.ReadInt(row, "intQuotationID"),
            CarrierTypeNumber = OfferLegacyJson.ReadInt(row, "intCarrierType"),
            SortOrder = OfferLegacyJson.ReadInt(row, "intSort"),
            ShippingAddressLegacyId = OfferLegacyJson.ReadInt(row, "intShippingAddrID"),
            ShippingContactLegacyId = OfferLegacyJson.ReadInt(row, "intShippingAddrDID"),
            LiftvanCount = OfferLegacyJson.ReadInt(row, "intNoOfLiftvan"),
            BillOfLadingNo = LegacyJson.ReadText(row, "strBLNo"),
            SealNo = LegacyJson.ReadText(row, "strSealNo"),
            ContainerNo = LegacyJson.ReadText(row, "strContainerNo"),
            EtsDate = LegacyJson.ReadDateTime(row, "dtmETSDate"),
            EtsCity = LegacyJson.ReadText(row, "strETSCity"),
            EtaDate = LegacyJson.ReadDateTime(row, "dtmETADate"),
            EtaCity = LegacyJson.ReadText(row, "strETACity"),
            SkyboxCount = OfferLegacyJson.ReadInt(row, "intNoOfSkybox"),
            Awb = LegacyJson.ReadText(row, "strAWB"),
            Airline = LegacyJson.ReadText(row, "strAirline"),
            ShipName = LegacyJson.ReadText(row, "strShipName"),
            PortOfArrival = LegacyJson.ReadText(row, "strPortOfArrival"),
            PortOfDeparture = LegacyJson.ReadText(row, "strPortOfDeparture"),
            VolumeM3 = OfferLegacyJson.ReadDecimal(row, "decVolumeM3"),
            VolumeCuft = OfferLegacyJson.ReadDecimal(row, "decVolumeCuft"),
            WeightCuft = OfferLegacyJson.ReadDecimal(row, "decWeightCuft"),
            WeightKg = OfferLegacyJson.ReadDecimal(row, "decWeightKg"),
            WeightLbs = OfferLegacyJson.ReadDecimal(row, "decWeightLbs"),
            PickupDate = LegacyJson.ReadDateTime(row, "dtmPickupDate"),
            DeliveryDate = LegacyJson.ReadDateTime(row, "dtmDeliveryDate"),
            PackingDate = LegacyJson.ReadDateTime(row, "dtmPackingDate"),
            CollisCount = OfferLegacyJson.ReadInt(row, "intNoOfCollis"),
            Duration = LegacyJson.ReadText(row, "strDuration"),
            AmountForeign = OfferLegacyJson.ReadDecimal(row, "decAmountFC"),
            Amount = OfferLegacyJson.ReadDecimal(row, "decAmount"),
            ProfitPercent = OfferLegacyJson.ReadDecimal(row, "decProfitPercent"),
            ProfitAmount = OfferLegacyJson.ReadDecimal(row, "decProfitAmount"),
            AmountSell = OfferLegacyJson.ReadDecimal(row, "decAmountSell"),
            HasUnusedValues = OfferLegacyJson.ReadDecimal(row, "decPriceSell") != 0m
                || OfferLegacyJson.ReadInt(row, "intVATID") > 0
                || OfferLegacyJson.ReadDecimal(row, "decQtyActual") != 0m
                || OfferLegacyJson.ReadDecimal(row, "decAmountActual") != 0m
                || OfferLegacyJson.ReadInt(row, "intCurrencyID") > 0,
            IsPrint = LegacyJson.ReadFlag(row, "IsPrint"),
            IsActive = LegacyJson.ReadFlag(row, "IsActive"),
            IsApproved = LegacyJson.ReadFlag(row, "IsApproved"),
            Description = LegacyJson.ReadText(row, "strDescription"),
            CompanyId = OfferLegacyJson.ReadInt(row, "intCompanyID"),
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        };
}

/// <summary>Eine Zeile aus <c>tblQuotationCalculation</c> (Kalkulation, <c>exports/offer-calculations.tblQuotationCalculation.sql</c>).</summary>
public sealed record LegacyOfferCalculationRow
{
    public required int Id { get; init; }

    /// <summary>Offerte des Verkehrsträgers (<c>tblQuotationCarrier.intQuotationID</c>), ersatzweise die der Zeile.</summary>
    public required int OfferLegacyId { get; init; }

    public required int CarrierLegacyId { get; init; }

    public string? Description { get; init; }

    /// <summary><c>intCustomerID</c> («Agent»).</summary>
    public int AgentCustomerLegacyId { get; init; }

    /// <summary><c>strSupplier</c>: im Original der Filter auf die Etappen, z. B. «intQuotationTaskID IN (…)».</summary>
    public string? Supplier { get; init; }

    public int CurrencyLegacyId { get; init; }

    /// <summary><c>strCalc</c> (Kennzeichen «Calc»).</summary>
    public string? CalcCode { get; init; }

    public decimal Quantity { get; init; }

    /// <summary><c>decRate</c>, im Altsystem auf zwei Stellen gekürzt (F-14).</summary>
    public decimal Rate { get; init; }

    public decimal PriceForeign { get; init; }

    public decimal AmountForeign { get; init; }

    public decimal Price { get; init; }

    public decimal Amount { get; init; }

    public decimal ProfitPercent { get; init; }

    public bool IsProfitPercentEdited { get; init; }

    public decimal ProfitAmount { get; init; }

    public bool IsProfitAmountEdited { get; init; }

    public decimal PriceSell { get; init; }

    public decimal AmountSell { get; init; }

    public int VatLegacyId { get; init; }

    public decimal VatAmount { get; init; }

    public decimal QuantityActual { get; init; }

    public decimal AmountActual { get; init; }

    /// <summary><c>intProfitOrTotal</c>: 0 Kosten, 1 Profit, 2 Total.</summary>
    public int ProfitOrTotal { get; init; }

    /// <summary><c>IsOption</c>, in der Maske «inkludiert».</summary>
    public bool IsIncluded { get; init; }

    public bool IsServiceItem { get; init; }

    public bool IsSellItem { get; init; }

    public int SortOrder { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public required LegacyStamp Stamp { get; init; }

    public static LegacyOfferCalculationRow Parse(JsonElement row)
    {
        var carrierOffer = OfferLegacyJson.ReadInt(row, "intCarrierQuotationID");
        return new LegacyOfferCalculationRow
        {
            Id = LegacyJson.ReadRequiredInt(row, "intQuotCalculationID"),
            OfferLegacyId = carrierOffer > 0 ? carrierOffer : OfferLegacyJson.ReadInt(row, "intQuotationID"),
            CarrierLegacyId = OfferLegacyJson.ReadInt(row, "intQuotCarrierID"),
            Description = LegacyJson.ReadText(row, "strDescription"),
            AgentCustomerLegacyId = OfferLegacyJson.ReadInt(row, "intCustomerID"),
            Supplier = LegacyJson.ReadText(row, "strSupplier"),
            CurrencyLegacyId = OfferLegacyJson.ReadInt(row, "intCurrencyID"),
            CalcCode = LegacyJson.ReadText(row, "strCalc"),
            Quantity = OfferLegacyJson.ReadDecimal(row, "decQty"),
            Rate = OfferLegacyJson.ReadDecimal(row, "decRate"),
            PriceForeign = OfferLegacyJson.ReadDecimal(row, "decPriceFC"),
            AmountForeign = OfferLegacyJson.ReadDecimal(row, "decAmountFC"),
            Price = OfferLegacyJson.ReadDecimal(row, "decPrice"),
            Amount = OfferLegacyJson.ReadDecimal(row, "decAmount"),
            ProfitPercent = OfferLegacyJson.ReadDecimal(row, "decProfitPercent"),
            IsProfitPercentEdited = LegacyJson.ReadFlag(row, "IsProfitPercentEdited"),
            ProfitAmount = OfferLegacyJson.ReadDecimal(row, "decProfitAmount"),
            IsProfitAmountEdited = LegacyJson.ReadFlag(row, "IsProfitAmountEdited"),
            PriceSell = OfferLegacyJson.ReadDecimal(row, "decPriceSell"),
            AmountSell = OfferLegacyJson.ReadDecimal(row, "decAmountSell"),
            VatLegacyId = OfferLegacyJson.ReadInt(row, "intVATID"),
            VatAmount = OfferLegacyJson.ReadDecimal(row, "decVATAmount"),
            QuantityActual = OfferLegacyJson.ReadDecimal(row, "decQtyActual"),
            AmountActual = OfferLegacyJson.ReadDecimal(row, "decAmountActual"),
            ProfitOrTotal = OfferLegacyJson.ReadInt(row, "intProfitOrTotal"),
            IsIncluded = LegacyJson.ReadFlag(row, "IsOption"),
            IsServiceItem = LegacyJson.ReadFlag(row, "IsServiceItem"),
            IsSellItem = LegacyJson.ReadFlag(row, "IsSellItem"),
            SortOrder = OfferLegacyJson.ReadInt(row, "intSort"),
            CompanyId = OfferLegacyJson.ReadInt(row, "intCompanyID"),
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        };
    }
}
