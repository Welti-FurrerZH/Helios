using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.MailTexts;

/// <summary>Identität eines Mailtextes (Gruppe).</summary>
public readonly record struct MailTextId(Guid Value) : IGuidStronglyTypedId<MailTextId>
{
    public static MailTextId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static MailTextId New() => new(Guid.CreateVersion7());

    public static MailTextId From(Guid value) => new(value);

    public static MailTextId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out MailTextId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new MailTextId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Textblocks innerhalb eines Mailtextes.</summary>
public readonly record struct MailTextBlockId(Guid Value) : IGuidStronglyTypedId<MailTextBlockId>
{
    public static MailTextBlockId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static MailTextBlockId New() => new(Guid.CreateVersion7());

    public static MailTextBlockId From(Guid value) => new(value);

    public static MailTextBlockId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out MailTextBlockId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new MailTextBlockId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
