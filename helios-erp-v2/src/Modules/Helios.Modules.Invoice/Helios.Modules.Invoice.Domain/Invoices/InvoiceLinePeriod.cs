using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Invoice.Domain.Invoices;

/// <summary>
/// Mietperiode einer Rechnungsposition (Tabelle <c>invoice.invoice_line_periods</c>; Altsystem
/// <c>tblInvoiceItemPeriod</c>; Entwurf 3.3). Die Periode trägt zwei Nachkommastellen (F-23: im
/// Original ganzzahlig, halbe Perioden gingen verloren).
/// </summary>
public sealed class InvoiceLinePeriod : AuditableEntity<InvoiceLinePeriodId>
{
    private InvoiceLinePeriod(InvoiceLinePeriodId id)
        : base(id)
    {
    }

    private InvoiceLinePeriod()
    {
    }

    public InvoiceDocumentId InvoiceId { get; private set; }

    public InvoiceLineId LineId { get; private set; }

    public Guid? OrderId { get; private set; }

    public Guid ItemId { get; private set; }

    /// <summary>Position des Mietkontos, sobald es gebaut ist.</summary>
    public Guid? RentAccountLineId { get; private set; }

    /// <summary>Position des Mietkontos im Altsystem (<c>intRentAccountDID</c>).</summary>
    public int? LegacyRentAccountLineId { get; private set; }

    /// <summary>Periode, <c>decimal(10,2)</c>.</summary>
    public decimal Period { get; private set; }

    /// <summary>Menge, <c>decimal(10,2)</c>.</summary>
    public decimal Quantity { get; private set; }

    public DateOnly DateFrom { get; private set; }

    public DateOnly DateTo { get; private set; }

    public bool IsFinalInvoice { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intInvoiceItemPeriodID</c>).</summary>
    public int? LegacyId { get; private set; }

    internal static InvoiceLinePeriod Create(InvoiceDocumentId invoiceId, InvoiceLineId lineId, InvoiceLinePeriodData data, bool lenient)
    {
        var period = new InvoiceLinePeriod(data.Id is { IsEmpty: false } id ? id : InvoiceLinePeriodId.New())
        {
            InvoiceId = invoiceId,
            LineId = lineId,
            LegacyId = data.LegacyId,
        };
        period.Apply(data, lenient);
        return period;
    }

    internal void Apply(InvoiceLinePeriodData data, bool lenient)
    {
        OrderId = InvoiceValues.OptionalId(data.OrderId);
        ItemId = data.ItemId;
        RentAccountLineId = InvoiceValues.OptionalId(data.RentAccountLineId);
        LegacyRentAccountLineId = data.LegacyRentAccountLineId;
        Period = Number(data.Period, lenient, "Die Periode");
        Quantity = Number(data.Quantity, lenient, "Die Menge der Periode");
        DateFrom = data.DateFrom;
        DateTo = data.DateTo;
        IsFinalInvoice = data.IsFinalInvoice;
    }

    /// <summary>Die Periode als Datensatz.</summary>
    public InvoiceLinePeriodData ToData() => new()
    {
        Id = Id,
        OrderId = OrderId,
        ItemId = ItemId,
        RentAccountLineId = RentAccountLineId,
        LegacyRentAccountLineId = LegacyRentAccountLineId,
        Period = Period,
        Quantity = Quantity,
        DateFrom = DateFrom,
        DateTo = DateTo,
        IsFinalInvoice = IsFinalInvoice,
        LegacyId = LegacyId,
    };

    private static decimal Number(decimal value, bool lenient, string fieldName)
    {
        var rounded = Math.Round(value, InvoiceValues.PeriodScale, MidpointRounding.AwayFromZero);
        if (Math.Abs(rounded) <= InvoiceValues.PeriodMax)
        {
            return rounded;
        }

        return lenient
            ? Math.Sign(rounded) * InvoiceValues.PeriodMax
            : throw InvoiceRules.Violation(InvoiceRules.ValueOutOfRange, $"{fieldName} darf im Betrag nicht grösser als {InvoiceValues.PeriodMax} sein.");
    }
}
