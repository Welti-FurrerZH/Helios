using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.OfferPositions;

/// <summary>Identität einer Position der Offerte (Altsystem <c>tblQuotationDetail.intQuotationDetailID</c>).</summary>
public readonly record struct OfferPositionId(Guid Value) : IGuidStronglyTypedId<OfferPositionId>
{
    public static OfferPositionId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OfferPositionId New() => new(Guid.CreateVersion7());

    public static OfferPositionId From(Guid value) => new(value);

    public static OfferPositionId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferPositionId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferPositionId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>
/// Identität der Summen einer Offerte. Es gibt höchstens eine Zeile je Offerte; ihre Id ist
/// deshalb die Id der Offerte.
/// </summary>
public readonly record struct OfferTotalsId(Guid Value) : IGuidStronglyTypedId<OfferTotalsId>
{
    public static OfferTotalsId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7). Für Summen gilt sonst die Id der Offerte.</summary>
    public static OfferTotalsId New() => new(Guid.CreateVersion7());

    public static OfferTotalsId From(Guid value) => new(value);

    public static OfferTotalsId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferTotalsId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferTotalsId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
