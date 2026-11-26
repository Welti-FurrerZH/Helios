using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Customer.Domain.Groups;

/// <summary>Identität einer Kundengruppe.</summary>
public readonly record struct CustomerGroupId(Guid Value) : IGuidStronglyTypedId<CustomerGroupId>
{
    public static CustomerGroupId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static CustomerGroupId New() => new(Guid.CreateVersion7());

    public static CustomerGroupId From(Guid value) => new(value);

    public static CustomerGroupId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out CustomerGroupId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new CustomerGroupId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
