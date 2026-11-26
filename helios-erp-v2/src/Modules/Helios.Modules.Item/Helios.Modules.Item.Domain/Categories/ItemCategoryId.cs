using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Categories;

/// <summary>Identität einer Artikelkategorie.</summary>
public readonly record struct ItemCategoryId(Guid Value) : IGuidStronglyTypedId<ItemCategoryId>
{
    public static ItemCategoryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ItemCategoryId New() => new(Guid.CreateVersion7());

    public static ItemCategoryId From(Guid value) => new(value);

    public static ItemCategoryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ItemCategoryId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ItemCategoryId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
