using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Invoice.Domain.Invoices;

/// <summary>
/// MwSt.-Summe einer Rechnung je MwSt.-Code und Satz (Tabelle <c>invoice.invoice_vat_totals</c>;
/// Entwurf 3.3, R-33). Das Original bildet die Aufteilung erst im Druck und höchstens für drei Sätze (F-06).
/// </summary>
public sealed class InvoiceVatTotal : AuditableEntity<InvoiceVatTotalId>
{
    private InvoiceVatTotal(InvoiceVatTotalId id)
        : base(id)
    {
    }

    private InvoiceVatTotal()
    {
    }

    public InvoiceDocumentId InvoiceId { get; private set; }

    /// <summary>MwSt.-Code; leer = Positionen ohne Code.</summary>
    public Guid? VatCodeId { get; private set; }

    /// <summary>Satz in Prozent; leer = am Stichtag gilt kein Satz.</summary>
    public decimal? RatePercent { get; private set; }

    /// <summary>Schlüssel des Codes für die Übergabe.</summary>
    public string VatKey { get; private set; } = string.Empty;

    public decimal BaseAmount { get; private set; }

    public decimal VatAmount { get; private set; }

    public decimal BaseAmountForeign { get; private set; }

    public decimal VatAmountForeign { get; private set; }

    internal static InvoiceVatTotal Create(InvoiceDocumentId invoiceId, InvoiceVatGroup group, string vatKey)
    {
        var total = new InvoiceVatTotal(InvoiceVatTotalId.New())
        {
            InvoiceId = invoiceId,
            VatCodeId = group.VatCodeId,
            RatePercent = group.RatePercent,
        };
        total.Apply(group, vatKey);
        return total;
    }

    internal void Apply(InvoiceVatGroup group, string vatKey)
    {
        VatKey = InvoiceValues.Truncate(vatKey, InvoiceValues.VatKeyMaxLength);
        BaseAmount = Round(group.BaseAmount);
        VatAmount = Round(group.VatAmount);
        BaseAmountForeign = Round(group.BaseAmountForeign);
        VatAmountForeign = Round(group.VatAmountForeign);
    }

    internal bool Matches(InvoiceVatGroup group) => VatCodeId == group.VatCodeId && RatePercent == group.RatePercent;

    /// <summary>Die Summe im Format des Rechenwegs.</summary>
    public InvoiceVatGroup ToGroup() => new(VatCodeId, RatePercent, BaseAmount, VatAmount, BaseAmountForeign, VatAmountForeign);

    private static decimal Round(decimal value) =>
        Math.Clamp(Math.Round(value, InvoiceValues.MoneyScale, MidpointRounding.AwayFromZero), -InvoiceValues.MoneyMax, InvoiceValues.MoneyMax);
}

/// <summary>
/// Abzug einer Akontorechnung auf einer Rechnung (Tabelle <c>invoice.invoice_advance_deductions</c>;
/// Entwurf 3.3, R-52). Im Original gab es nur die Summe <c>decAkonto</c> (F-12).
/// </summary>
public sealed class InvoiceAdvanceDeduction : AuditableEntity<InvoiceAdvanceDeductionId>
{
    private InvoiceAdvanceDeduction(InvoiceAdvanceDeductionId id)
        : base(id)
    {
    }

    private InvoiceAdvanceDeduction()
    {
    }

    /// <summary>Die Rechnung, die den Abzug trägt.</summary>
    public InvoiceDocumentId InvoiceId { get; private set; }

    /// <summary>Die angerechnete Akontorechnung.</summary>
    public InvoiceDocumentId AdvanceInvoiceId { get; private set; }

    public decimal Amount { get; private set; }

    public decimal AmountForeign { get; private set; }

    internal static InvoiceAdvanceDeduction Create(InvoiceDocumentId invoiceId, InvoiceAdvanceDeductionData data)
    {
        var deduction = new InvoiceAdvanceDeduction(InvoiceAdvanceDeductionId.New())
        {
            InvoiceId = invoiceId,
            AdvanceInvoiceId = InvoiceDocumentId.From(data.AdvanceInvoiceId),
        };
        deduction.Apply(data);
        return deduction;
    }

    internal void Apply(InvoiceAdvanceDeductionData data)
    {
        Amount = InvoiceValues.Money(data.Amount, InvoiceRules.ValueOutOfRange, "Der Akonto-Abzug");
        AmountForeign = InvoiceValues.Money(data.AmountForeign, InvoiceRules.ValueOutOfRange, "Der Akonto-Abzug in Fremdwährung");
    }

    /// <summary>Der Abzug als Datensatz.</summary>
    public InvoiceAdvanceDeductionData ToData() => new(AdvanceInvoiceId.Value, Amount, AmountForeign);
}

/// <summary>
/// Journaleintrag einer Rechnung (Tabelle <c>invoice.invoice_journal</c>; Entwurf 3.3); ersetzt den
/// Eintrag im Adressjournal des Originals. Einträge werden nur angefügt.
/// </summary>
public sealed class InvoiceJournalEntry : AuditableEntity<InvoiceJournalEntryId>
{
    private InvoiceJournalEntry(InvoiceJournalEntryId id)
        : base(id)
    {
    }

    private InvoiceJournalEntry()
    {
    }

    public InvoiceDocumentId InvoiceId { get; private set; }

    public InvoiceJournalKind Kind { get; private set; }

    /// <summary>Zeitpunkt des Ereignisses.</summary>
    public DateTimeOffset At { get; private set; }

    /// <summary>Benutzer; leer bei einem Hintergrunddienst.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>Text, höchstens 500 Zeichen (z. B. Empfänger einer Mail).</summary>
    public string Text { get; private set; } = string.Empty;

    internal static InvoiceJournalEntry Create(
        InvoiceDocumentId invoiceId,
        InvoiceJournalKind kind,
        DateTimeOffset at,
        Guid? userId,
        string? text) => new(InvoiceJournalEntryId.New())
        {
            InvoiceId = invoiceId,
            Kind = kind,
            At = at.ToUniversalTime(),
            UserId = InvoiceValues.OptionalId(userId),
            Text = InvoiceValues.Truncate((text ?? string.Empty).Trim(), InvoiceValues.JournalTextMaxLength),
        };
}

/// <summary>
/// Übergabesatz einer definitiven Rechnung an die Buchhaltung (Tabelle
/// <c>invoice.invoice_ledger_exports</c>; Entwurf 3.3, 4.13): je Rechnung höchstens einer. Er
/// entsteht beim Abschliessen und wird von der Schnittstelle bestätigt oder als gescheitert gemeldet.
/// </summary>
public sealed class InvoiceLedgerExport : AuditableEntity<InvoiceLedgerExportId>
{
    private InvoiceLedgerExport(InvoiceLedgerExportId id)
        : base(id)
    {
    }

    private InvoiceLedgerExport()
    {
    }

    public InvoiceDocumentId InvoiceId { get; private set; }

    /// <summary><see cref="LedgerExportState.Pending"/>, <see cref="LedgerExportState.Exported"/> oder <see cref="LedgerExportState.Failed"/>.</summary>
    public LedgerExportState State { get; private set; }

    public DateTimeOffset QueuedAt { get; private set; }

    public DateTimeOffset? ExportedAt { get; private set; }

    /// <summary>Anzahl gescheiterter Versuche.</summary>
    public int Attempts { get; private set; }

    /// <summary>Meldung des letzten gescheiterten Versuchs, höchstens 1000 Zeichen.</summary>
    public string LastError { get; private set; } = string.Empty;

    /// <summary>Kennung der Buchhaltung für den übernommenen Beleg, höchstens 100 Zeichen.</summary>
    public string ExternalReference { get; private set; } = string.Empty;

    internal static InvoiceLedgerExport Queue(InvoiceDocumentId invoiceId, DateTimeOffset at) => new(InvoiceLedgerExportId.New())
    {
        InvoiceId = invoiceId,
        State = LedgerExportState.Pending,
        QueuedAt = at.ToUniversalTime(),
    };

    internal void Confirm(DateTimeOffset at, string? externalReference)
    {
        State = LedgerExportState.Exported;
        ExportedAt = at.ToUniversalTime();
        ExternalReference = InvoiceValues.Truncate((externalReference ?? string.Empty).Trim(), InvoiceValues.ExternalReferenceMaxLength);
        LastError = string.Empty;
    }

    internal void Fail(string? message)
    {
        State = LedgerExportState.Failed;
        Attempts++;
        LastError = InvoiceValues.Truncate((message ?? string.Empty).Trim(), InvoiceValues.LedgerErrorMaxLength);
    }

    internal void Requeue(DateTimeOffset? at)
    {
        State = LedgerExportState.Pending;
        ExportedAt = null;
        ExternalReference = string.Empty;
        LastError = string.Empty;
        if (at is { } queuedAt)
        {
            QueuedAt = queuedAt.ToUniversalTime();
        }
    }
}
