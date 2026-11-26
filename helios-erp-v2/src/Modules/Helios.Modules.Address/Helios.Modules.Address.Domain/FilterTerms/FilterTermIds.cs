using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Domain.FilterTerms;

/// <summary>Identität einer Gruppe von Filterbegriffen (z. B. «Kategorie»).</summary>
public readonly record struct FilterTermGroupId(Guid Value) : IGuidStronglyTypedId<FilterTermGroupId>
{
    public static FilterTermGroupId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static FilterTermGroupId New() => new(Guid.CreateVersion7());

    public static FilterTermGroupId From(Guid value) => new(value);

    public static FilterTermGroupId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out FilterTermGroupId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new FilterTermGroupId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>
/// Identität eines Filterbegriffs. Adressen speichern diese Id; sie ändert sich nie, auch
/// nicht, wenn der Begriff umbenannt oder gelöscht wird.
/// </summary>
public readonly record struct FilterTermId(Guid Value) : IGuidStronglyTypedId<FilterTermId>
{
    public static FilterTermId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static FilterTermId New() => new(Guid.CreateVersion7());

    public static FilterTermId From(Guid value) => new(value);

    public static FilterTermId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out FilterTermId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new FilterTermId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
