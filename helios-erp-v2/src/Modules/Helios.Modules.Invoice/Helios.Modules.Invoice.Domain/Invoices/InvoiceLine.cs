using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Invoice.Domain.Invoices;

/// <summary>
/// Rechnungsposition (Tabelle <c>invoice.invoice_lines</c>; Altsystem <c>tblInvoiceDetail</c>;
/// Entwurf 3.2). Gespeichert werden nur die angekreuzten Positionen. Die Zeile gehört zum Aggregat
/// <see cref="InvoiceDocument"/> und wird nur über dieses geändert.
/// </summary>
public sealed class InvoiceLine : AuditableEntity<InvoiceLineId>
{
    private readonly List<InvoiceLinePeriod> _periods = [];

    private InvoiceLine(InvoiceLineId id)
        : base(id)
    {
    }

    private InvoiceLine()
    {
    }

    public InvoiceDocumentId InvoiceId { get; private set; }

    /// <summary>Reihenfolge innerhalb der Rechnung (R-90).</summary>
    public int Sequence { get; private set; }

    public InvoiceLineOrigin Origin { get; private set; }

    public Guid? OrderId { get; private set; }

    /// <summary>Auftragsnummer als Kopie; 0 = ohne Auftrag.</summary>
    public int OrderNumber { get; private set; }

    /// <summary>Kundenreferenz des Auftrags als Kopie.</summary>
    public string OrderReference { get; private set; } = string.Empty;

    public Guid? OrderTaskId { get; private set; }

    /// <summary>Etappennummer («Dokumentnr.»).</summary>
    public int DocumentNumber { get; private set; }

    public Guid? OrderPositionId { get; private set; }

    /// <summary>Artikel; leer (<see cref="Guid.Empty"/>) nur bei übernommenen Zeilen, deren Artikel fehlt.</summary>
    public Guid ItemId { get; private set; }

    public string ItemNumber { get; private set; } = string.Empty;

    public string ItemName { get; private set; } = string.Empty;

    public int UnitNumber { get; private set; }

    public bool IsOverwritable { get; private set; }

    public bool IsDiscountAllowed { get; private set; }

    public bool IsFlatPrice { get; private set; }

    public PriceLineKind Kind { get; private set; }

    /// <summary>Textblock, formatierter Text.</summary>
    public string TextBlock { get; private set; } = string.Empty;

    public Guid? LedgerAccountId { get; private set; }

    public string LedgerAccountNumber { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    /// <summary>Stunden bzw. Periode.</summary>
    public decimal Factor { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal UnitPriceForeign { get; private set; }

    /// <summary>Wirksamer Rabatt der Zeile in Prozent (V RK-4).</summary>
    public decimal DiscountPercent { get; private set; }

    public Guid? VatCodeId { get; private set; }

    public decimal? VatRatePercent { get; private set; }

    public string VatKey { get; private set; } = string.Empty;

    /// <summary>Stichtag des MwSt.-Satzes und Lieferdatum der Übergabe (R-41).</summary>
    public DateOnly? ServiceDate { get; private set; }

    public decimal NetAmount { get; private set; }
    public decimal Discount1Amount { get; private set; }
    public decimal Discount2Amount { get; private set; }
    public decimal Discount3Amount { get; private set; }
    public decimal Discount4Amount { get; private set; }
    public decimal VatAmount { get; private set; }
    public decimal GrossAmount { get; private set; }

    public decimal NetAmountForeign { get; private set; }
    public decimal Discount1AmountForeign { get; private set; }
    public decimal Discount2AmountForeign { get; private set; }
    public decimal Discount3AmountForeign { get; private set; }
    public decimal Discount4AmountForeign { get; private set; }
    public decimal VatAmountForeign { get; private set; }
    public decimal GrossAmountForeign { get; private set; }

    public DateOnly? DateFrom { get; private set; }

    public DateOnly? DateTo { get; private set; }

    /// <summary>Miete: «Abschlussrechnung».</summary>
    public bool IsFinalInvoice { get; private set; }

    public bool HasReturns { get; private set; }

    /// <summary>Das Konto ist ein Akontokonto (R-50).</summary>
    public bool IsAdvance { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intInvoiceDID</c>).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Mietperioden der Zeile.</summary>
    public IReadOnlyCollection<InvoiceLinePeriod> Periods => _periods.AsReadOnly();

    /// <summary>Total der Zeile nach Rabatten, vor MwSt.: <c>N − D1 − D2 − D3 − D4</c>.</summary>
    public decimal TotalAmount => NetAmount - Discount1Amount - Discount2Amount - Discount3Amount - Discount4Amount;

    /// <summary>Total der Zeile in Fremdwährung.</summary>
    public decimal TotalAmountForeign =>
        NetAmountForeign - Discount1AmountForeign - Discount2AmountForeign - Discount3AmountForeign - Discount4AmountForeign;

    /// <summary>Die Zeile hält eine Auftragsposition besetzt (R-73); Abschriften einer Gutschrift nicht (R-76).</summary>
    public bool ReservesOrderPosition => OrderPositionId is not null && Origin != InvoiceLineOrigin.Copy;

    internal static InvoiceLine Create(InvoiceDocumentId invoiceId, InvoiceLineData data, bool lenient)
    {
        var line = new InvoiceLine(data.Id.IsEmpty ? InvoiceLineId.New() : data.Id) { InvoiceId = invoiceId };
        line.Apply(data, lenient);
        return line;
    }

    /// <summary>Übernimmt die Felder ohne Beträge. Streng: Regeln der Felder; nachsichtig (Übernahme): kürzen statt ablehnen.</summary>
    internal void Apply(InvoiceLineData data, bool lenient)
    {
        if (!lenient && data.ItemId == Guid.Empty)
        {
            throw InvoiceRules.Violation(InvoiceRules.RequiredPrefix + "item", "Jede Position braucht einen Artikel.");
        }

        Sequence = data.Sequence;
        Origin = data.Origin;
        OrderId = InvoiceValues.OptionalId(data.OrderId);
        OrderNumber = data.OrderNumber;
        OrderReference = Text(data.OrderReference, InvoiceValues.OrderReferenceMaxLength, "Die Referenz des Auftrags", lenient);
        OrderTaskId = InvoiceValues.OptionalId(data.OrderTaskId);
        DocumentNumber = data.DocumentNumber;
        OrderPositionId = InvoiceValues.OptionalId(data.OrderPositionId);
        ItemId = data.ItemId;
        ItemNumber = Text(data.ItemNumber, InvoiceValues.ItemNumberMaxLength, "Die Artikelnummer", lenient);
        ItemName = Text(data.ItemName, InvoiceValues.ItemNameMaxLength, "Die Bezeichnung der Position", lenient);
        UnitNumber = data.UnitNumber;
        IsOverwritable = data.IsOverwritable;
        IsDiscountAllowed = data.IsDiscountAllowed;
        IsFlatPrice = data.IsFlatPrice;
        Kind = data.Kind;
        TextBlock = lenient
            ? InvoiceValues.Truncate(data.TextBlock, InvoiceValues.RichTextMaxLength)
            : InvoiceValues.FormattedText(data.TextBlock, InvoiceRules.TextTooLong, "Der Textblock");
        LedgerAccountId = InvoiceValues.OptionalId(data.LedgerAccountId);
        LedgerAccountNumber = Text(data.LedgerAccountNumber, InvoiceValues.LedgerAccountNumberMaxLength, "Die Kontonummer", lenient);
        Quantity = Money(data.Quantity, "Die Menge", lenient);
        Factor = Money(data.Factor, "Stunden/Periode", lenient);
        UnitPrice = Money(data.UnitPrice, "Der Preis", lenient);
        UnitPriceForeign = Money(data.UnitPriceForeign, "Der Preis in Fremdwährung", lenient);
        DiscountPercent = Percent(data.DiscountPercent, lenient);
        VatCodeId = InvoiceValues.OptionalId(data.VatCodeId);
        VatRatePercent = data.VatRatePercent is { } rate ? Percent(rate, lenient) : null;
        VatKey = Text(data.VatKey, InvoiceValues.VatKeyMaxLength, "Der MwSt.-Schlüssel", lenient);
        ServiceDate = data.ServiceDate;
        DateFrom = data.DateFrom;
        DateTo = data.DateTo;
        IsFinalInvoice = data.IsFinalInvoice;
        HasReturns = data.HasReturns;
        IsAdvance = data.IsAdvance;

        SyncPeriods(data.Periods ?? [], lenient);
    }

    /// <summary>Übernimmt die gerechneten Beträge und den wirksamen Rabatt (V RK-4).</summary>
    internal void ApplyAmounts(InvoiceLineAmounts amounts)
    {
        DiscountPercent = Percent(amounts.EffectiveDiscountPercent, lenient: false);
        SetAmounts(amounts.Home, amounts.Foreign, amounts.VatAmount, amounts.VatAmountForeign, amounts.GrossAmount, amounts.GrossAmountForeign, lenient: false);
    }

    /// <summary>Übernimmt gespeicherte Beträge des Altsystems unverändert (7.4).</summary>
    internal void ApplyLegacyAmounts(InvoiceLegacyLineData data)
    {
        LegacyId = data.LegacyId;
        SetAmounts(data.Home, data.Foreign, data.VatAmount, data.VatAmountForeign, data.GrossAmount, data.GrossAmountForeign, lenient: true);
    }

    /// <summary>Die Zeile als Datensatz ohne Beträge (mit ihren Perioden).</summary>
    public InvoiceLineData ToData() => new()
    {
        Id = Id,
        Sequence = Sequence,
        Origin = Origin,
        OrderId = OrderId,
        OrderNumber = OrderNumber,
        OrderReference = OrderReference,
        OrderTaskId = OrderTaskId,
        DocumentNumber = DocumentNumber,
        OrderPositionId = OrderPositionId,
        ItemId = ItemId,
        ItemNumber = ItemNumber,
        ItemName = ItemName,
        UnitNumber = UnitNumber,
        IsOverwritable = IsOverwritable,
        IsDiscountAllowed = IsDiscountAllowed,
        IsFlatPrice = IsFlatPrice,
        Kind = Kind,
        TextBlock = TextBlock,
        LedgerAccountId = LedgerAccountId,
        LedgerAccountNumber = LedgerAccountNumber,
        Quantity = Quantity,
        Factor = Factor,
        UnitPrice = UnitPrice,
        UnitPriceForeign = UnitPriceForeign,
        DiscountPercent = DiscountPercent,
        VatCodeId = VatCodeId,
        VatRatePercent = VatRatePercent,
        VatKey = VatKey,
        ServiceDate = ServiceDate,
        DateFrom = DateFrom,
        DateTo = DateTo,
        IsFinalInvoice = IsFinalInvoice,
        HasReturns = HasReturns,
        IsAdvance = IsAdvance,
        Periods = [.. _periods.OrderBy(period => period.DateFrom).ThenBy(period => period.Id.Value).Select(period => period.ToData())],
    };

    /// <summary>Die gespeicherten Beträge der Zeile im Format des Rechenwegs.</summary>
    public InvoiceLineAmounts ToAmounts() => new(
        Id.Value,
        DiscountPercent,
        new PriceAmounts(NetAmount, Discount1Amount, Discount2Amount, Discount3Amount, Discount4Amount, TotalAmount),
        new PriceAmounts(
            NetAmountForeign,
            Discount1AmountForeign,
            Discount2AmountForeign,
            Discount3AmountForeign,
            Discount4AmountForeign,
            TotalAmountForeign),
        VatAmount,
        VatAmountForeign,
        GrossAmount,
        GrossAmountForeign);

    private void SyncPeriods(IReadOnlyList<InvoiceLinePeriodData> periods, bool lenient)
    {
        var kept = new HashSet<InvoiceLinePeriodId>();
        foreach (var data in periods)
        {
            var existing = data.Id is { IsEmpty: false } id ? _periods.Find(period => period.Id == id) : null;
            if (existing is null)
            {
                existing = InvoiceLinePeriod.Create(InvoiceId, Id, data, lenient);
                _periods.Add(existing);
            }
            else
            {
                existing.Apply(data, lenient);
            }

            if (!kept.Add(existing.Id))
            {
                throw InvoiceRules.Violation(InvoiceRules.DuplicateLine, "Dieselbe Mietperiode steht zweimal in der Position.");
            }
        }

        _periods.RemoveAll(period => !kept.Contains(period.Id));
    }

    private void SetAmounts(
        PriceAmounts home,
        PriceAmounts foreign,
        decimal vat,
        decimal vatForeign,
        decimal gross,
        decimal grossForeign,
        bool lenient)
    {
        NetAmount = Money(home.Net, "Der Nettobetrag", lenient);
        Discount1Amount = Money(home.Discount1, "Der Rabattbetrag", lenient);
        Discount2Amount = Money(home.Discount2, "Der Rabattbetrag 2", lenient);
        Discount3Amount = Money(home.Discount3, "Der Rabattbetrag 3", lenient);
        Discount4Amount = Money(home.Discount4, "Der Rabattbetrag 4", lenient);
        VatAmount = Money(vat, "Der MwSt.-Betrag", lenient);
        GrossAmount = Money(gross, "Der Gesamtbetrag", lenient);

        NetAmountForeign = Money(foreign.Net, "Der Nettobetrag in Fremdwährung", lenient);
        Discount1AmountForeign = Money(foreign.Discount1, "Der Rabattbetrag in Fremdwährung", lenient);
        Discount2AmountForeign = Money(foreign.Discount2, "Der Rabattbetrag 2 in Fremdwährung", lenient);
        Discount3AmountForeign = Money(foreign.Discount3, "Der Rabattbetrag 3 in Fremdwährung", lenient);
        Discount4AmountForeign = Money(foreign.Discount4, "Der Rabattbetrag 4 in Fremdwährung", lenient);
        VatAmountForeign = Money(vatForeign, "Der MwSt.-Betrag in Fremdwährung", lenient);
        GrossAmountForeign = Money(grossForeign, "Der Gesamtbetrag in Fremdwährung", lenient);
    }

    private static string Text(string? value, int maxLength, string fieldName, bool lenient) =>
        lenient
            ? InvoiceValues.Truncate((value ?? string.Empty).Trim(), maxLength)
            : InvoiceValues.Text(value, maxLength, InvoiceRules.TextTooLong, fieldName);

    private static decimal Money(decimal value, string fieldName, bool lenient)
    {
        if (!lenient)
        {
            return InvoiceValues.Money(value, InvoiceRules.ValueOutOfRange, fieldName);
        }

        var rounded = Math.Round(value, InvoiceValues.MoneyScale, MidpointRounding.AwayFromZero);
        return Math.Clamp(rounded, -InvoiceValues.MoneyMax, InvoiceValues.MoneyMax);
    }

    private static decimal Percent(decimal value, bool lenient)
    {
        if (!lenient)
        {
            return InvoiceValues.Percent(value, InvoiceRules.ValueOutOfRange, "Der Prozentsatz");
        }

        // Altdaten: der Wert bleibt, soweit die Spalte decimal(5,2) ihn fasst.
        var rounded = Math.Round(value, InvoiceValues.PercentScale, MidpointRounding.AwayFromZero);
        return Math.Clamp(rounded, -999.99m, 999.99m);
    }
}
