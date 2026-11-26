using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Customer.Domain.Customers;

/// <summary>Identität eines Kunden.</summary>
public readonly record struct CustomerEntryId(Guid Value) : IGuidStronglyTypedId<CustomerEntryId>
{
    public static CustomerEntryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static CustomerEntryId New() => new(Guid.CreateVersion7());

    public static CustomerEntryId From(Guid value) => new(value);

    public static CustomerEntryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out CustomerEntryId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new CustomerEntryId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
