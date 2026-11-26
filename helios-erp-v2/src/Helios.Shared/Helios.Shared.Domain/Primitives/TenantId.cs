using System.Diagnostics.CodeAnalysis;

namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Typisierter Identifikator eines Mandanten.
/// </summary>
/// <param name="Value">Der zugrunde liegende <c>Guid</c>-Wert.</param>
public readonly record struct TenantId(Guid Value) : IGuidStronglyTypedId<TenantId>
{
    /// <inheritdoc />
    public static TenantId Empty => new(Guid.Empty);

    /// <inheritdoc />
    public bool IsEmpty => Value == Guid.Empty;

    /// <inheritdoc />
    public static TenantId New() => new(Guid.NewGuid());

    /// <inheritdoc />
    public static TenantId From(Guid value) => new(value);

    /// <inheritdoc />
    public static TenantId Parse(string value) => new(Guid.Parse(value));

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? value, out TenantId result)
    {
        if (Guid.TryParse(value, out var parsed))
        {
            result = new TenantId(parsed);
            return true;
        }

        result = Empty;
        return false;
    }

    /// <inheritdoc />
    public override string ToString() => Value.ToString();
}
