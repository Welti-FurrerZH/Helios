using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Finance.Domain.Banks;

/// <summary>Identität einer Bankverbindung der Firma.</summary>
public readonly record struct BankId(Guid Value) : IGuidStronglyTypedId<BankId>
{
    public static BankId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static BankId New() => new(Guid.CreateVersion7());

    public static BankId From(Guid value) => new(value);

    public static BankId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out BankId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new BankId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
