using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Domain.Salutations;

/// <summary>Identität einer Anrede in den Stammdaten.</summary>
public readonly record struct SalutationId(Guid Value) : IGuidStronglyTypedId<SalutationId>
{
    public static SalutationId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static SalutationId New() => new(Guid.CreateVersion7());

    public static SalutationId From(Guid value) => new(value);

    public static SalutationId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out SalutationId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new SalutationId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
