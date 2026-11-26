using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Invoice.Domain.Invoices;

/// <summary>Identität einer Rechnung (Altsystem: <c>tblInvoice.intInvoiceID</c>).</summary>
public readonly record struct InvoiceDocumentId(Guid Value) : IGuidStronglyTypedId<InvoiceDocumentId>
{
    public static InvoiceDocumentId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InvoiceDocumentId New() => new(Guid.CreateVersion7());

    public static InvoiceDocumentId From(Guid value) => new(value);

    public static InvoiceDocumentId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceDocumentId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new InvoiceDocumentId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Rechnungsposition (Altsystem: <c>tblInvoiceDetail.intInvoiceDID</c>).</summary>
public readonly record struct InvoiceLineId(Guid Value) : IGuidStronglyTypedId<InvoiceLineId>
{
    public static InvoiceLineId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InvoiceLineId New() => new(Guid.CreateVersion7());

    public static InvoiceLineId From(Guid value) => new(value);

    public static InvoiceLineId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceLineId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new InvoiceLineId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Mietperiode einer Rechnungsposition (Altsystem: <c>tblInvoiceItemPeriod</c>).</summary>
public readonly record struct InvoiceLinePeriodId(Guid Value) : IGuidStronglyTypedId<InvoiceLinePeriodId>
{
    public static InvoiceLinePeriodId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InvoiceLinePeriodId New() => new(Guid.CreateVersion7());

    public static InvoiceLinePeriodId From(Guid value) => new(value);

    public static InvoiceLinePeriodId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceLinePeriodId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new InvoiceLinePeriodId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer MwSt.-Summe je Code und Satz.</summary>
public readonly record struct InvoiceVatTotalId(Guid Value) : IGuidStronglyTypedId<InvoiceVatTotalId>
{
    public static InvoiceVatTotalId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InvoiceVatTotalId New() => new(Guid.CreateVersion7());

    public static InvoiceVatTotalId From(Guid value) => new(value);

    public static InvoiceVatTotalId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceVatTotalId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new InvoiceVatTotalId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Akonto-Abzugs.</summary>
public readonly record struct InvoiceAdvanceDeductionId(Guid Value) : IGuidStronglyTypedId<InvoiceAdvanceDeductionId>
{
    public static InvoiceAdvanceDeductionId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InvoiceAdvanceDeductionId New() => new(Guid.CreateVersion7());

    public static InvoiceAdvanceDeductionId From(Guid value) => new(value);

    public static InvoiceAdvanceDeductionId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceAdvanceDeductionId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new InvoiceAdvanceDeductionId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Journaleintrags der Rechnung.</summary>
public readonly record struct InvoiceJournalEntryId(Guid Value) : IGuidStronglyTypedId<InvoiceJournalEntryId>
{
    public static InvoiceJournalEntryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InvoiceJournalEntryId New() => new(Guid.CreateVersion7());

    public static InvoiceJournalEntryId From(Guid value) => new(value);

    public static InvoiceJournalEntryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceJournalEntryId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new InvoiceJournalEntryId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität des Übergabesatzes an die Buchhaltung.</summary>
public readonly record struct InvoiceLedgerExportId(Guid Value) : IGuidStronglyTypedId<InvoiceLedgerExportId>
{
    public static InvoiceLedgerExportId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InvoiceLedgerExportId New() => new(Guid.CreateVersion7());

    public static InvoiceLedgerExportId From(Guid value) => new(value);

    public static InvoiceLedgerExportId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceLedgerExportId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new InvoiceLedgerExportId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
