using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.OfferMailing;

/// <summary>Identität eines Eintrags im Ausgang und Protokoll des Nachfassens (Tabelle <c>quotation.offer_follow_ups</c>).</summary>
public readonly record struct OfferFollowUpId(Guid Value) : IGuidStronglyTypedId<OfferFollowUpId>
{
    public static OfferFollowUpId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OfferFollowUpId New() => new(Guid.CreateVersion7());

    public static OfferFollowUpId From(Guid value) => new(value);

    public static OfferFollowUpId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferFollowUpId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferFollowUpId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
