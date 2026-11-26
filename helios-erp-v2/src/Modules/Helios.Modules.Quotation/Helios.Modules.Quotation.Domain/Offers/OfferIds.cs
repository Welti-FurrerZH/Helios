using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>Identität einer Offerte (Altsystem <c>tblQuotation.intQuotationID</c>).</summary>
public readonly record struct OfferId(Guid Value) : IGuidStronglyTypedId<OfferId>
{
    public static OfferId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OfferId New() => new(Guid.CreateVersion7());

    public static OfferId From(Guid value) => new(value);

    public static OfferId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Etappe einer Offerte (Altsystem <c>tblQuotationTask.intQuotationTaskID</c>).</summary>
public readonly record struct OfferStageId(Guid Value) : IGuidStronglyTypedId<OfferStageId>
{
    public static OfferStageId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OfferStageId New() => new(Guid.CreateVersion7());

    public static OfferStageId From(Guid value) => new(value);

    public static OfferStageId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferStageId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferStageId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Lade- oder Abladeadresse einer Etappe (Altsystem <c>tblQuotationAddress.intQuotAddressID</c>).</summary>
public readonly record struct OfferStageAddressId(Guid Value) : IGuidStronglyTypedId<OfferStageAddressId>
{
    public static OfferStageAddressId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OfferStageAddressId New() => new(Guid.CreateVersion7());

    public static OfferStageAddressId From(Guid value) => new(value);

    public static OfferStageAddressId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferStageAddressId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferStageAddressId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Eintrags im Journal einer Offerte.</summary>
public readonly record struct OfferEventId(Guid Value) : IGuidStronglyTypedId<OfferEventId>
{
    public static OfferEventId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OfferEventId New() => new(Guid.CreateVersion7());

    public static OfferEventId From(Guid value) => new(value);

    public static OfferEventId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferEventId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferEventId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
