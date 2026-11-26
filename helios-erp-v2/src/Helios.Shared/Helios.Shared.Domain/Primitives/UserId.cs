using System.Diagnostics.CodeAnalysis;

namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Typisierter Identifikator eines Benutzers.
/// </summary>
/// <param name="Value">Der zugrunde liegende <c>Guid</c>-Wert.</param>
public readonly record struct UserId(Guid Value) : IGuidStronglyTypedId<UserId>
{
    /// <inheritdoc />
    public static UserId Empty => new(Guid.Empty);

    /// <inheritdoc />
    public bool IsEmpty => Value == Guid.Empty;

    /// <inheritdoc />
    public static UserId New() => new(Guid.NewGuid());

    /// <inheritdoc />
    public static UserId From(Guid value) => new(value);

    /// <inheritdoc />
    public static UserId Parse(string value) => new(Guid.Parse(value));

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? value, out UserId result)
    {
        if (Guid.TryParse(value, out var parsed))
        {
            result = new UserId(parsed);
            return true;
        }

        result = Empty;
        return false;
    }

    /// <inheritdoc />
    public override string ToString() => Value.ToString();
}
