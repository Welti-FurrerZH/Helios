using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Identity;

/// <summary>Identität einer Rolle.</summary>
public readonly record struct RoleId(Guid Value) : IGuidStronglyTypedId<RoleId>
{
    public static RoleId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    public static RoleId New() => new(Guid.CreateVersion7());

    public static RoleId From(Guid value) => new(value);

    public static RoleId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out RoleId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new RoleId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Rechte-Eintrags (Rolle und Maske).</summary>
public readonly record struct ScreenAccessId(Guid Value) : IGuidStronglyTypedId<ScreenAccessId>
{
    public static ScreenAccessId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    public static ScreenAccessId New() => new(Guid.CreateVersion7());

    public static ScreenAccessId From(Guid value) => new(value);

    public static ScreenAccessId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ScreenAccessId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ScreenAccessId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Firmenzuordnung (Benutzer in einer Firma).</summary>
public readonly record struct MembershipId(Guid Value) : IGuidStronglyTypedId<MembershipId>
{
    public static MembershipId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    public static MembershipId New() => new(Guid.CreateVersion7());

    public static MembershipId From(Guid value) => new(value);

    public static MembershipId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out MembershipId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new MembershipId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Sitzung. Nicht geheim; das Geheimnis ist das Sitzungs-Token.</summary>
public readonly record struct SessionId(Guid Value) : IGuidStronglyTypedId<SessionId>
{
    public static SessionId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    public static SessionId New() => new(Guid.CreateVersion7());

    public static SessionId From(Guid value) => new(value);

    public static SessionId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out SessionId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new SessionId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}
