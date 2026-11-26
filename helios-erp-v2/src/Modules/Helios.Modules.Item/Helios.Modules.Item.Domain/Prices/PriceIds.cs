using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Prices;

/// <summary>Identität einer Preisliste.</summary>
public readonly record struct PriceListId(Guid Value) : IGuidStronglyTypedId<PriceListId>
{
    public static PriceListId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PriceListId New() => new(Guid.CreateVersion7());

    public static PriceListId From(Guid value) => new(value);

    public static PriceListId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PriceListId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new PriceListId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Gültigkeitsperiode einer Preisliste.</summary>
public readonly record struct PriceListPeriodId(Guid Value) : IGuidStronglyTypedId<PriceListPeriodId>
{
    public static PriceListPeriodId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PriceListPeriodId New() => new(Guid.CreateVersion7());

    public static PriceListPeriodId From(Guid value) => new(value);

    public static PriceListPeriodId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PriceListPeriodId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new PriceListPeriodId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Artikelpreises (Preis eines Artikels in einer Periode).</summary>
public readonly record struct ItemPriceId(Guid Value) : IGuidStronglyTypedId<ItemPriceId>
{
    public static ItemPriceId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ItemPriceId New() => new(Guid.CreateVersion7());

    public static ItemPriceId From(Guid value) => new(value);

    public static ItemPriceId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ItemPriceId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ItemPriceId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
