using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.OfferCalculations;

/// <summary>Identität eines Verkehrsträgers einer Offerte (Altsystem <c>tblQuotationCarrier.intQuotCarrierID</c>).</summary>
public readonly record struct OfferCarrierId(Guid Value) : IGuidStronglyTypedId<OfferCarrierId>
{
    public static OfferCarrierId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OfferCarrierId New() => new(Guid.CreateVersion7());

    public static OfferCarrierId From(Guid value) => new(value);

    public static OfferCarrierId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferCarrierId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferCarrierId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Zeile der Kalkulation eines Verkehrsträgers (Altsystem <c>tblQuotationCalculation.intQuotCalculationID</c>).</summary>
public readonly record struct OfferCalculationLineId(Guid Value) : IGuidStronglyTypedId<OfferCalculationLineId>
{
    public static OfferCalculationLineId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OfferCalculationLineId New() => new(Guid.CreateVersion7());

    public static OfferCalculationLineId From(Guid value) => new(value);

    public static OfferCalculationLineId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferCalculationLineId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferCalculationLineId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
