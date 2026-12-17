using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

// Identitäten des Kundenportals (Entwurf «Kundenportal» 8.2; Muster WmsIds.cs). Neue Ids sind zeitlich sortierbar
// (UUID Version 7).

/// <summary>Identität eines Portalkontos (<c>wms_portal_accounts</c>; Altsystem <c>AspNetUsers.Id</c> bzw. <c>tblUser.intUserID</c> des WMS).</summary>
public readonly record struct PortalAccountId(Guid Value) : IGuidStronglyTypedId<PortalAccountId>
{
    public static PortalAccountId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PortalAccountId New() => new(Guid.CreateVersion7());

    public static PortalAccountId From(Guid value) => new(value);

    public static PortalAccountId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PortalAccountId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new PortalAccountId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Portalrolle (<c>wms_portal_roles</c>; Altsystem <c>tblRole.intRoleID</c> mit <c>IsWebAPI = 1</c>).</summary>
public readonly record struct PortalRoleId(Guid Value) : IGuidStronglyTypedId<PortalRoleId>
{
    public static PortalRoleId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PortalRoleId New() => new(Guid.CreateVersion7());

    public static PortalRoleId From(Guid value) => new(value);

    public static PortalRoleId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PortalRoleId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new PortalRoleId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität der Rechte eines Lagerkunden (<c>wms_portal_access</c>; Kopf der Zeilen aus <c>xst_WMSContextAccess</c>).</summary>
public readonly record struct PortalAccessProfileId(Guid Value) : IGuidStronglyTypedId<PortalAccessProfileId>
{
    public static PortalAccessProfileId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PortalAccessProfileId New() => new(Guid.CreateVersion7());

    public static PortalAccessProfileId From(Guid value) => new(value);

    public static PortalAccessProfileId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PortalAccessProfileId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new PortalAccessProfileId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Einmal-Links (<c>wms_portal_tokens</c>; neu).</summary>
public readonly record struct PortalCredentialTokenId(Guid Value) : IGuidStronglyTypedId<PortalCredentialTokenId>
{
    public static PortalCredentialTokenId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PortalCredentialTokenId New() => new(Guid.CreateVersion7());

    public static PortalCredentialTokenId From(Guid value) => new(value);

    public static PortalCredentialTokenId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PortalCredentialTokenId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new PortalCredentialTokenId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Portalsitzung (<c>wms_portal_sessions</c>; neu).</summary>
public readonly record struct PortalSessionId(Guid Value) : IGuidStronglyTypedId<PortalSessionId>
{
    public static PortalSessionId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PortalSessionId New() => new(Guid.CreateVersion7());

    public static PortalSessionId From(Guid value) => new(value);

    public static PortalSessionId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PortalSessionId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new PortalSessionId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Adresse des Adressbuchs (<c>wms_portal_addresses</c>; Altsystem <c>tblAddress.intAddrID</c> des WMS).</summary>
public readonly record struct PortalAddressId(Guid Value) : IGuidStronglyTypedId<PortalAddressId>
{
    public static PortalAddressId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PortalAddressId New() => new(Guid.CreateVersion7());

    public static PortalAddressId From(Guid value) => new(value);

    public static PortalAddressId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PortalAddressId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new PortalAddressId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität der Portal-Einstellungen eines Lagerkunden (<c>wms_portal_client_settings</c>).</summary>
public readonly record struct PortalClientSettingsId(Guid Value) : IGuidStronglyTypedId<PortalClientSettingsId>
{
    public static PortalClientSettingsId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PortalClientSettingsId New() => new(Guid.CreateVersion7());

    public static PortalClientSettingsId From(Guid value) => new(value);

    public static PortalClientSettingsId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PortalClientSettingsId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new PortalClientSettingsId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Benachrichtigung der Ausgangsliste (<c>wms_portal_notifications</c>; neu).</summary>
public readonly record struct PortalNotificationId(Guid Value) : IGuidStronglyTypedId<PortalNotificationId>
{
    public static PortalNotificationId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static PortalNotificationId New() => new(Guid.CreateVersion7());

    public static PortalNotificationId From(Guid value) => new(value);

    public static PortalNotificationId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out PortalNotificationId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new PortalNotificationId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
