using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Domain.Countries;

/// <summary>Identität eines Landes in den Stammdaten.</summary>
public readonly record struct CountryId(Guid Value) : IGuidStronglyTypedId<CountryId>
{
    public static CountryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static CountryId New() => new(Guid.CreateVersion7());

    public static CountryId From(Guid value) => new(value);

    public static CountryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out CountryId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new CountryId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
