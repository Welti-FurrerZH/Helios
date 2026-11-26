using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Invoice.Domain.Series;

/// <summary>Identität eines Laufs der Serienfakturierung.</summary>
public readonly record struct InvoiceSeriesRunId(Guid Value) : IGuidStronglyTypedId<InvoiceSeriesRunId>
{
    public static InvoiceSeriesRunId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InvoiceSeriesRunId New() => new(Guid.CreateVersion7());

    public static InvoiceSeriesRunId From(Guid value) => new(value);

    public static InvoiceSeriesRunId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceSeriesRunId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new InvoiceSeriesRunId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Zeile (Auftrag) eines Laufs der Serienfakturierung.</summary>
public readonly record struct InvoiceSeriesRunItemId(Guid Value) : IGuidStronglyTypedId<InvoiceSeriesRunItemId>
{
    public static InvoiceSeriesRunItemId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static InvoiceSeriesRunItemId New() => new(Guid.CreateVersion7());

    public static InvoiceSeriesRunItemId From(Guid value) => new(value);

    public static InvoiceSeriesRunItemId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out InvoiceSeriesRunItemId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new InvoiceSeriesRunItemId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
