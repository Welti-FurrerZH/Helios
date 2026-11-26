using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Disposition.Domain.AgencyOrders;

/// <summary>Identität einer Agentur-Bestellung (Tabelle <c>disposition.agency_orders</c>).</summary>
public readonly record struct AgencyOrderId(Guid Value) : IGuidStronglyTypedId<AgencyOrderId>
{
    public static AgencyOrderId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static AgencyOrderId New() => new(Guid.CreateVersion7());

    public static AgencyOrderId From(Guid value) => new(value);

    public static AgencyOrderId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out AgencyOrderId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new AgencyOrderId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Arbeitspapiers einer Agentur-Bestellung (Tabelle <c>disposition.agency_order_papers</c>).</summary>
public readonly record struct AgencyOrderPaperId(Guid Value) : IGuidStronglyTypedId<AgencyOrderPaperId>
{
    public static AgencyOrderPaperId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static AgencyOrderPaperId New() => new(Guid.CreateVersion7());

    public static AgencyOrderPaperId From(Guid value) => new(value);

    public static AgencyOrderPaperId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out AgencyOrderPaperId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new AgencyOrderPaperId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
