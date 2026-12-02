using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Rental;

/// <summary>Identität eines Mietkontos (Altsystem: <c>tblCustRentAccount.intRentAccountID</c>; Entwurf Mietkonto 3.1).</summary>
public readonly record struct RentAccountId(Guid Value) : IGuidStronglyTypedId<RentAccountId>
{
    public static RentAccountId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static RentAccountId New() => new(Guid.CreateVersion7());

    public static RentAccountId From(Guid value) => new(value);

    public static RentAccountId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out RentAccountId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new RentAccountId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Position des Mietkontos (Altsystem: <c>tblCustRentAccountDetail.intRentAccountDID</c>; Entwurf 3.2).</summary>
public readonly record struct RentAccountLineId(Guid Value) : IGuidStronglyTypedId<RentAccountLineId>
{
    public static RentAccountLineId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static RentAccountLineId New() => new(Guid.CreateVersion7());

    public static RentAccountLineId From(Guid value) => new(value);

    public static RentAccountLineId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out RentAccountLineId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new RentAccountLineId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Journalzeile des Mietkontos (Altsystem: <c>tblCustRentAccountJournal.intRAJournalID</c>; Entwurf 3.3).</summary>
public readonly record struct RentJournalEntryId(Guid Value) : IGuidStronglyTypedId<RentJournalEntryId>
{
    public static RentJournalEntryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static RentJournalEntryId New() => new(Guid.CreateVersion7());

    public static RentJournalEntryId From(Guid value) => new(value);

    public static RentJournalEntryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out RentJournalEntryId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new RentJournalEntryId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Laufs «Mietverlauf sichern» (Entwurf 3.4).</summary>
public readonly record struct RentHistoryRunId(Guid Value) : IGuidStronglyTypedId<RentHistoryRunId>
{
    public static RentHistoryRunId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static RentHistoryRunId New() => new(Guid.CreateVersion7());

    public static RentHistoryRunId From(Guid value) => new(value);

    public static RentHistoryRunId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out RentHistoryRunId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new RentHistoryRunId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Eintrags im Mietverlauf (Entwurf 3.4).</summary>
public readonly record struct RentHistoryEntryId(Guid Value) : IGuidStronglyTypedId<RentHistoryEntryId>
{
    public static RentHistoryEntryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static RentHistoryEntryId New() => new(Guid.CreateVersion7());

    public static RentHistoryEntryId From(Guid value) => new(value);

    public static RentHistoryEntryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out RentHistoryEntryId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new RentHistoryEntryId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Transfers von Mietartikeln (Entwurf 3.5).</summary>
public readonly record struct RentTransferId(Guid Value) : IGuidStronglyTypedId<RentTransferId>
{
    public static RentTransferId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static RentTransferId New() => new(Guid.CreateVersion7());

    public static RentTransferId From(Guid value) => new(value);

    public static RentTransferId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out RentTransferId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new RentTransferId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Schritts eines Transfers (Entwurf 3.5).</summary>
public readonly record struct RentTransferStepId(Guid Value) : IGuidStronglyTypedId<RentTransferStepId>
{
    public static RentTransferStepId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static RentTransferStepId New() => new(Guid.CreateVersion7());

    public static RentTransferStepId From(Guid value) => new(value);

    public static RentTransferStepId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out RentTransferStepId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new RentTransferStepId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
