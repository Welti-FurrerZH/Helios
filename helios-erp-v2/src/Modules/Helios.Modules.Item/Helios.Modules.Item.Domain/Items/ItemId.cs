using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Items;

/// <summary>Identität eines Artikels.</summary>
public readonly record struct ItemId(Guid Value) : IGuidStronglyTypedId<ItemId>
{
    public static ItemId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ItemId New() => new(Guid.CreateVersion7());

    public static ItemId From(Guid value) => new(value);

    public static ItemId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ItemId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ItemId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
