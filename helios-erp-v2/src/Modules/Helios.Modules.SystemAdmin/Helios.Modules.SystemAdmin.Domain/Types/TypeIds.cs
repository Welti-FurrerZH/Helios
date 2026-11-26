using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Types;

/// <summary>Identität eines Typs (Gruppe von Werten, z. B. «Artikelgruppentyp»).</summary>
public readonly record struct TypeGroupId(Guid Value) : IGuidStronglyTypedId<TypeGroupId>
{
    public static TypeGroupId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static TypeGroupId New() => new(Guid.CreateVersion7());

    public static TypeGroupId From(Guid value) => new(value);

    public static TypeGroupId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out TypeGroupId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new TypeGroupId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Werts innerhalb eines Typs.</summary>
public readonly record struct TypeValueId(Guid Value) : IGuidStronglyTypedId<TypeValueId>
{
    public static TypeValueId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static TypeValueId New() => new(Guid.CreateVersion7());

    public static TypeValueId From(Guid value) => new(value);

    public static TypeValueId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out TypeValueId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new TypeValueId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
