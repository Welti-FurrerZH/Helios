using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.Contracts;

/// <summary>Identität eines Vertrags (Gruppe von Vertragstexten) in den Stammdaten.</summary>
public readonly record struct ContractId(Guid Value) : IGuidStronglyTypedId<ContractId>
{
    public static ContractId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ContractId New() => new(Guid.CreateVersion7());

    public static ContractId From(Guid value) => new(value);

    public static ContractId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ContractId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ContractId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Textblocks eines Vertrags.</summary>
public readonly record struct ContractBlockId(Guid Value) : IGuidStronglyTypedId<ContractBlockId>
{
    public static ContractBlockId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ContractBlockId New() => new(Guid.CreateVersion7());

    public static ContractBlockId From(Guid value) => new(value);

    public static ContractBlockId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ContractBlockId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ContractBlockId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
