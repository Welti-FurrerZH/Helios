using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Finance.Domain.LedgerAccounts;

/// <summary>Identität eines Buchungskontos.</summary>
public readonly record struct LedgerAccountId(Guid Value) : IGuidStronglyTypedId<LedgerAccountId>
{
    public static LedgerAccountId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static LedgerAccountId New() => new(Guid.CreateVersion7());

    public static LedgerAccountId From(Guid value) => new(value);

    public static LedgerAccountId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out LedgerAccountId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new LedgerAccountId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
