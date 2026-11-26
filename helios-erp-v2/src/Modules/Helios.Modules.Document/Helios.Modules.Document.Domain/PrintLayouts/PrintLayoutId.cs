using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Domain.PrintLayouts;

/// <summary>Identität eines Drucklayouts.</summary>
public readonly record struct PrintLayoutId(Guid Value) : IGuidStronglyTypedId<PrintLayoutId>
{
    public static PrintLayoutId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PrintLayoutId New() => new(Guid.CreateVersion7());

    public static PrintLayoutId From(Guid value) => new(value);

    public static PrintLayoutId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PrintLayoutId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new PrintLayoutId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
