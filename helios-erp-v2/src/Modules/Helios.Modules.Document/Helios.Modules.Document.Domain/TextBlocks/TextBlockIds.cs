using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Document.Domain.TextBlocks;

/// <summary>Identität einer Gruppe von Textblöcken.</summary>
public readonly record struct TextBlockGroupId(Guid Value) : IGuidStronglyTypedId<TextBlockGroupId>
{
    public static TextBlockGroupId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static TextBlockGroupId New() => new(Guid.CreateVersion7());

    public static TextBlockGroupId From(Guid value) => new(value);

    public static TextBlockGroupId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out TextBlockGroupId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new TextBlockGroupId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Textblocks.</summary>
public readonly record struct TextBlockId(Guid Value) : IGuidStronglyTypedId<TextBlockId>
{
    public static TextBlockId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static TextBlockId New() => new(Guid.CreateVersion7());

    public static TextBlockId From(Guid value) => new(value);

    public static TextBlockId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out TextBlockId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new TextBlockId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
