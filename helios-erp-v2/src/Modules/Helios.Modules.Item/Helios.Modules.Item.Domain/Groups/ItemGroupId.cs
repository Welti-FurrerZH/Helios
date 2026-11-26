using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Groups;

/// <summary>Identität einer Artikelgruppe.</summary>
public readonly record struct ItemGroupId(Guid Value) : IGuidStronglyTypedId<ItemGroupId>
{
    public static ItemGroupId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ItemGroupId New() => new(Guid.CreateVersion7());

    public static ItemGroupId From(Guid value) => new(value);

    public static ItemGroupId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ItemGroupId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ItemGroupId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
