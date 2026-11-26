using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Notices;

/// <summary>Identität einer internen Mitteilung.</summary>
public readonly record struct NoticeId(Guid Value) : IGuidStronglyTypedId<NoticeId>
{
    public static NoticeId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static NoticeId New() => new(Guid.CreateVersion7());

    public static NoticeId From(Guid value) => new(value);

    public static NoticeId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out NoticeId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new NoticeId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
