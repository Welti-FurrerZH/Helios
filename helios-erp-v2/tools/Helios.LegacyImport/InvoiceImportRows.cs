using System.Text.Json;

namespace Helios.LegacyImport;

// Die Zeilen der Alttabellen der Rechnung, wie die Exporte unter exports/invoice*.sql sie liefern
// (Paket R8; Entwurf Rechnung, Abschnitt 7). Nur Lesen und Umformen der Spalten; jede Regel steht
// in InvoiceImportSupport.cs.

/// <summary>Eine Zeile aus <c>tblInvoice</c>, wie sie <c>exports/invoices.tblInvoice.sql</c> liefert.</summary>
public sealed class LegacyInvoiceRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intInvoiceNo</c>; 0 = keine Nummer.</summary>
    public int Number { get; init; }

    /// <summary><c>intProjectID</c>: «Gutschrifts-Dossier».</summary>
    public int DossierId { get; init; }

    /// <summary><c>intTargetProjectID</c>: «Belastungs-Dossier».</summary>
    public int TargetDossierId { get; init; }

    public DateTime? InvoiceDate { get; init; }
    public DateTime? ValueDate { get; init; }
    public DateTime? PeriodEndDate { get; init; }

    public int ResponsibleUserId { get; init; }
    public int CustomerId { get; init; }

    /// <summary><c>intSesamID</c>: die Debitorennummer, die das Altsystem beim Speichern an der Rechnung ablegt.</summary>
    public int DebtorNumber { get; init; }

    /// <summary><c>intConditionID</c>: Nummer der Zahlungskondition (Typgruppe 1273).</summary>
    public int PaymentTermNumber { get; init; }

    public int CurrencyId { get; init; }
    public int InvoiceAddressId { get; init; }
    public int InvoiceContactId { get; init; }
    public string? AddressText { get; init; }

    public decimal DiscountPercent { get; init; }
    public decimal Discount2Percent { get; init; }
    public decimal Discount3Percent { get; init; }
    public decimal Discount4Percent { get; init; }

    public string? HeaderText { get; init; }
    public string? FooterText { get; init; }

    public decimal NetAmount { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal VatAmount { get; init; }
    public decimal GrossAmount { get; init; }
    public decimal AdvanceAmount { get; init; }

    /// <summary><c>decRoundingDifference</c> mit dem Vorzeichen des Altsystems.</summary>
    public decimal RoundingDifference { get; init; }

    public decimal NetAmountForeign { get; init; }
    public decimal DiscountAmountForeign { get; init; }
    public decimal VatAmountForeign { get; init; }
    public decimal GrossAmountForeign { get; init; }
    public decimal AdvanceAmountForeign { get; init; }

    /// <summary><c>intPaymentType</c> (Typgruppe 1189): 1 = Rechnung, sonst Gutschrift.</summary>
    public int PaymentType { get; init; }

    /// <summary><c>intStatus</c> (Typgruppe 1092); leer, wenn das Altsystem keinen nennt.</summary>
    public int? Status { get; init; }

    /// <summary><c>IsISR</c> (Typgruppe 1630): 0 ohne, 1 ESR, 2 QR.</summary>
    public int PaymentSlip { get; init; }

    /// <summary><c>strISRNumber</c>: die Codierzeile; die Referenz steht zwischen «&gt;» und «+».</summary>
    public string? PaymentSlipLine { get; init; }

    public int VatCodeId { get; init; }
    public int BankId { get; init; }

    /// <summary><c>intConversionRate</c>; leer, wenn das Altsystem keinen Kurs nennt.</summary>
    public decimal? ExchangeRate { get; init; }

    public bool IsSeries { get; init; }
    public int DepartmentId { get; init; }
    public int BranchId { get; init; }

    // Spalten ohne Feld im neuen System: nur für die Zählung im Bericht (Entwurf 7.5).
    public int TargetDepartmentId { get; init; }
    public int TargetBranchId { get; init; }
    public bool IsCashInvoice { get; init; }
    public bool IsExport { get; init; }
    public int AlternateCompanyId { get; init; }

    /// <summary><c>IsReadyForTransfer</c>: 1 = das Altsystem hat die Rechnung der Buchhaltung übergeben; leer möglich (F-26).</summary>
    public int? IsReadyForTransfer { get; init; }

    public bool IsLedgerTransferDateFilled { get; init; }
    public bool IsPrintedDateFilled { get; init; }

    public static LegacyInvoiceRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intInvoiceID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        Number = OrderJson.Int(row, "intInvoiceNo"),
        DossierId = OrderJson.Key(row, "intProjectID"),
        TargetDossierId = OrderJson.Key(row, "intTargetProjectID"),
        InvoiceDate = OrderJson.Moment(row, "dtmInvoiceDate"),
        ValueDate = OrderJson.Moment(row, "dtmValueDate"),
        PeriodEndDate = OrderJson.Moment(row, "dtmPeriodEndDate"),
        ResponsibleUserId = OrderJson.Key(row, "intInvoiceUserID"),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        DebtorNumber = OrderJson.Int(row, "intSesamID"),
        PaymentTermNumber = OrderJson.Int(row, "intConditionID"),
        CurrencyId = OrderJson.Key(row, "intCurrencyID"),
        InvoiceAddressId = OrderJson.Key(row, "intInvoiceAddrID"),
        InvoiceContactId = OrderJson.Key(row, "intInvoiceAddrDID"),
        AddressText = OrderJson.Text(row, "strAddressText"),
        DiscountPercent = OrderJson.Decimal(row, "decDiscount"),
        Discount2Percent = OrderJson.Decimal(row, "decDiscount2"),
        Discount3Percent = OrderJson.Decimal(row, "decDiscount3"),
        Discount4Percent = OrderJson.Decimal(row, "decDiscount4"),
        HeaderText = OrderJson.Text(row, "strHeader"),
        FooterText = OrderJson.Text(row, "strFooter"),
        NetAmount = OrderJson.Decimal(row, "decNetAmount"),
        DiscountAmount = OrderJson.Decimal(row, "decDisAmount"),
        VatAmount = OrderJson.Decimal(row, "decVATAmount"),
        GrossAmount = OrderJson.Decimal(row, "decGrossAmount"),
        AdvanceAmount = OrderJson.Decimal(row, "decAkonto"),
        RoundingDifference = OrderJson.Decimal(row, "decRoundingDifference"),
        NetAmountForeign = OrderJson.Decimal(row, "decNetAmountFC"),
        DiscountAmountForeign = OrderJson.Decimal(row, "decDisAmountFC"),
        VatAmountForeign = OrderJson.Decimal(row, "decVATAmountFC"),
        GrossAmountForeign = OrderJson.Decimal(row, "decGrossAmountFC"),
        AdvanceAmountForeign = OrderJson.Decimal(row, "decAkontoFC"),
        PaymentType = OrderJson.Int(row, "intPaymentType"),
        Status = OrderJson.NullableInt(row, "intStatus"),
        PaymentSlip = OrderJson.Int(row, "IsISR"),
        PaymentSlipLine = OrderJson.Text(row, "strISRNumber"),
        VatCodeId = OrderJson.Key(row, "intVATID"),
        BankId = OrderJson.Key(row, "intBankID"),
        ExchangeRate = InvoiceJson.NullableDecimal(row, "intConversionRate"),
        IsSeries = OrderJson.Flag(row, "IsInvoiceSeries"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
        BranchId = OrderJson.Key(row, "intCompDepBraID"),
        TargetDepartmentId = OrderJson.Key(row, "intTargetCompDepID"),
        TargetBranchId = OrderJson.Key(row, "intTargetCompDepBraID"),
        IsCashInvoice = OrderJson.Flag(row, "IsCashInvoice"),
        IsExport = OrderJson.Flag(row, "IsExport"),
        AlternateCompanyId = OrderJson.Key(row, "intAlternateCompanyID"),
        IsReadyForTransfer = OrderJson.NullableInt(row, "IsReadyForTransfer"),
        IsLedgerTransferDateFilled = OrderJson.Flag(row, "IsSesamTransferDateFilled"),
        IsPrintedDateFilled = OrderJson.Flag(row, "IsPrintedDateFilled"),
    };
}

/// <summary>Eine Zeile aus <c>tblInvoiceDetail</c>, wie sie <c>exports/invoices.tblInvoiceDetail.sql</c> liefert.</summary>
public sealed class LegacyInvoiceLineRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intInvoiceID</c>: die Rechnung; 0 ohne.</summary>
    public int InvoiceId { get; init; }

    /// <summary>Die Rechnung gibt es im Altsystem nicht (mehr).</summary>
    public bool IsInvoiceMissing { get; init; }

    /// <summary>Die Rechnung ist im Altsystem gelöscht.</summary>
    public bool IsInvoiceDeleted { get; init; }

    /// <summary>Rechnungsdatum und Erstelldatum des Kopfs: für das Stichjahr.</summary>
    public DateTime? HeadInvoiceDate { get; init; }

    public DateTime? HeadCreatedDate { get; init; }

    public int OrderId { get; init; }

    /// <summary><c>intOrderDID</c>: die Auftragsposition; 0 = von Hand erfasst.</summary>
    public int OrderPositionId { get; init; }

    /// <summary><c>intPostOrderTaskID</c>: die Rückmeldung; 0 ohne.</summary>
    public int ReportId { get; init; }

    /// <summary><c>tblPostOrderTask.intOrderTaskID</c>: die Etappe der Rückmeldung; 0 ohne.</summary>
    public int TaskId { get; init; }

    /// <summary><c>tblPostOrderTask.dtmDateFrom</c>: das Datum der Rückmeldung.</summary>
    public DateTime? ReportDate { get; init; }

    /// <summary><c>intDocumentNo</c>: die Etappennummer.</summary>
    public int DocumentNumber { get; init; }

    public int ItemId { get; init; }
    public string? AccountNumber { get; init; }

    /// <summary><c>decHRPeriod</c>: Stunden bzw. Periode.</summary>
    public decimal Factor { get; init; }

    /// <summary><c>strDummyItemDesc</c>: der Text des Benutzers bei überschreibbarem Artikel.</summary>
    public string? ItemText { get; init; }

    public string? TextBlock { get; init; }
    public decimal Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal UnitPriceForeign { get; init; }
    public decimal DiscountPercent { get; init; }
    public int VatCodeId { get; init; }

    /// <summary><c>decTax</c>: der Satz der Zeile; leer, wenn das Altsystem keinen nennt.</summary>
    public decimal? VatRatePercent { get; init; }

    public decimal NetAmount { get; init; }
    public decimal Discount1Amount { get; init; }
    public decimal Discount2Amount { get; init; }
    public decimal Discount3Amount { get; init; }
    public decimal Discount4Amount { get; init; }
    public decimal VatAmount { get; init; }
    public decimal GrossAmount { get; init; }
    public decimal NetAmountForeign { get; init; }
    public decimal Discount1AmountForeign { get; init; }
    public decimal Discount2AmountForeign { get; init; }
    public decimal Discount3AmountForeign { get; init; }
    public decimal Discount4AmountForeign { get; init; }
    public decimal VatAmountForeign { get; init; }
    public decimal GrossAmountForeign { get; init; }

    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }

    /// <summary><c>strReturnDeliveries</c>: «*» = mit Rücklieferungen.</summary>
    public string? ReturnDeliveries { get; init; }

    public bool IsFinalInvoice { get; init; }

    // Spalten ohne Feld im neuen System: nur für die Zählung im Bericht (Entwurf 7.5).
    public decimal Kilometres { get; init; }
    public decimal LineRate { get; init; }
    public int DepartmentId { get; init; }
    public int BranchId { get; init; }

    public static LegacyInvoiceLineRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intInvoiceDID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        InvoiceId = OrderJson.Key(row, "intInvoiceID"),
        IsInvoiceMissing = OrderJson.Flag(row, "IsInvoiceMissing"),
        IsInvoiceDeleted = OrderJson.Flag(row, "IsInvoiceDeleted"),
        HeadInvoiceDate = OrderJson.Moment(row, "dtmHeadInvoiceDate"),
        HeadCreatedDate = OrderJson.Moment(row, "dtmHeadCreatedDate"),
        OrderId = OrderJson.Key(row, "intOrderID"),
        OrderPositionId = OrderJson.Key(row, "intOrderDID"),
        ReportId = OrderJson.Key(row, "intPostOrderTaskID"),
        TaskId = OrderJson.Key(row, "intPostTaskOrderTaskID"),
        ReportDate = OrderJson.Moment(row, "dtmPostTaskDateFrom"),
        DocumentNumber = OrderJson.Int(row, "intDocumentNo"),
        ItemId = OrderJson.Key(row, "intItemID"),
        AccountNumber = OrderJson.Text(row, "strAccountNo"),
        Factor = OrderJson.Decimal(row, "decHRPeriod"),
        ItemText = OrderJson.Text(row, "strDummyItemDesc"),
        TextBlock = OrderJson.Text(row, "strTextBlock"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        UnitPrice = OrderJson.Decimal(row, "decPrice"),
        UnitPriceForeign = OrderJson.Decimal(row, "decPriceFC"),
        DiscountPercent = OrderJson.Decimal(row, "decDiscount"),
        VatCodeId = OrderJson.Key(row, "intVATID"),
        VatRatePercent = InvoiceJson.NullableDecimal(row, "decTax"),
        NetAmount = OrderJson.Decimal(row, "decItemNetAmount"),
        Discount1Amount = OrderJson.Decimal(row, "decItemDiscAmount"),
        Discount2Amount = OrderJson.Decimal(row, "decItemDiscAmount2"),
        Discount3Amount = OrderJson.Decimal(row, "decItemDiscAmount3"),
        Discount4Amount = OrderJson.Decimal(row, "decItemDiscAmount4"),
        VatAmount = OrderJson.Decimal(row, "decItemVATAmount"),
        GrossAmount = OrderJson.Decimal(row, "deItemGrossAmount"),
        NetAmountForeign = OrderJson.Decimal(row, "decItemNetAmountFC"),
        Discount1AmountForeign = OrderJson.Decimal(row, "decItemDiscAmountFC"),
        Discount2AmountForeign = OrderJson.Decimal(row, "decItemDiscAmountFC2"),
        Discount3AmountForeign = OrderJson.Decimal(row, "decItemDiscAmountFC3"),
        Discount4AmountForeign = OrderJson.Decimal(row, "decItemDiscAmountFC4"),
        VatAmountForeign = OrderJson.Decimal(row, "decItemVATAmountFC"),
        GrossAmountForeign = OrderJson.Decimal(row, "deItemGrossAmountFC"),
        DateFrom = OrderJson.Moment(row, "dtmDateFrom"),
        DateTo = OrderJson.Moment(row, "dtmDateTo"),
        ReturnDeliveries = OrderJson.Text(row, "strReturnDeliveries"),
        IsFinalInvoice = OrderJson.Flag(row, "IsLastInvoice"),
        Kilometres = OrderJson.Decimal(row, "decKm"),
        LineRate = OrderJson.Decimal(row, "decRate"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
        BranchId = OrderJson.Key(row, "intCompDepBraID"),
    };
}

/// <summary>Eine Zeile aus <c>tblInvoiceItemPeriod</c>, wie sie <c>exports/invoices.tblInvoiceItemPeriod.sql</c> liefert.</summary>
public sealed class LegacyInvoiceLinePeriodRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intInvoiceDID</c>: die Position; 0 ohne.</summary>
    public int LineId { get; init; }

    /// <summary><c>intInvoiceID</c>: die Rechnung; bleibt auch, wenn die Position neu angelegt wurde (Fehler E).</summary>
    public int InvoiceId { get; init; }

    /// <summary>
    /// Die Position gibt es im Altsystem nicht (mehr): Das Altsystem legt Positionen beim Speichern neu an, die
    /// Periode behält den alten Schlüssel. Die Übernahme ordnet sie nach <see cref="InvoiceLegacyOrphanPeriods"/>
    /// einer Zeile derselben Rechnung zu (Fehler E).
    /// </summary>
    public bool IsLineMissing { get; init; }

    /// <summary>Die Position ist im Altsystem gelöscht.</summary>
    public bool IsLineDeleted { get; init; }

    public int OrderId { get; init; }
    public int ItemId { get; init; }

    /// <summary><c>intRentAccountDID</c>: Zeile des Mietkontos; bleibt als Zahl, bis das Mietkonto gebaut ist.</summary>
    public int RentAccountLineId { get; init; }

    /// <summary>
    /// <c>intPeriod</c>: im Altsystem der Faktor der Position, auf eine ganze Zahl gerundet (F-23); die
    /// Übernahme setzt den Faktor ein, wenn seine Rundung diese Zahl ergibt (<see cref="InvoiceLegacyPeriods.Count"/>).
    /// </summary>
    public decimal Period { get; init; }

    public decimal Quantity { get; init; }

    // dtmDateFrom und dtmDateTo sind leer, wenn die Position beim Speichern kein Datum trug; die Übernahme
    // ersetzt sie nach InvoiceLegacyPeriods.Dates und meldet jede solche Periode (Bericht Mietperioden, Fehler A).
    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }
    public bool IsFinalInvoice { get; init; }

    public static LegacyInvoiceLinePeriodRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intInvoiceItemPeriodID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        LineId = OrderJson.Key(row, "intInvoiceDID"),
        InvoiceId = OrderJson.Key(row, "intInvoiceID"),
        IsLineMissing = OrderJson.Flag(row, "IsLineMissing"),
        IsLineDeleted = OrderJson.Flag(row, "IsLineDeleted"),
        OrderId = OrderJson.Key(row, "intOrderID"),
        ItemId = OrderJson.Key(row, "intItemID"),
        RentAccountLineId = OrderJson.Key(row, "intRentAccountDID"),
        Period = OrderJson.Decimal(row, "intPeriod"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        DateFrom = OrderJson.Moment(row, "dtmDateFrom"),
        DateTo = OrderJson.Moment(row, "dtmDateTo"),
        IsFinalInvoice = OrderJson.Flag(row, "IsLastInvoice"),
    };
}

/// <summary>Eine Zeile aus <c>xst_AutoId</c>: Name und Stand eines Zählers.</summary>
/// <param name="Key"><c>strTableName</c>.</param>
/// <param name="Value"><c>intTableId</c>.</param>
public sealed record LegacyInvoiceCounterRow(string Key, long Value)
{
    public static LegacyInvoiceCounterRow Parse(JsonElement row) => new(
        (OrderJson.Text(row, "strTableName") ?? string.Empty).Trim(),
        OrderJson.Int(row, "intTableId"));
}

/// <summary>Liest Werte, die <see cref="OrderJson"/> nicht kennt.</summary>
internal static class InvoiceJson
{
    /// <summary>Dezimalzahl; eine fehlende oder leere Spalte ergibt <c>null</c> (nicht 0).</summary>
    public static decimal? NullableDecimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String when string.IsNullOrWhiteSpace(value.GetString()) => null,
            _ => OrderJson.Decimal(row, name),
        };
    }
}
