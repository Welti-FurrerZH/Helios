using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>
/// WMS-Einstellung eines Benutzers (<c>wms_user_settings</c>; 3.12): Auftragsgruppe (Standort) der Geräteliste
/// (WR-52). Einzige Quelle; gepflegt über <c>SetWmsUserOrderGroup</c>.
/// </summary>
public sealed class WmsUserSetting : AuditableEntity<Guid>
{
    private WmsUserSetting(Guid id, Guid userId)
        : base(id)
    {
        UserId = userId;
    }

    private WmsUserSetting()
    {
    }

    /// <summary>Benutzer (eindeutig je Mandant).</summary>
    public Guid UserId { get; private set; }

    /// <summary>Auftragsgruppe (Standort); aus <c>tblUser.strOccupation</c>.</summary>
    public string OrderGroup { get; private set; } = string.Empty;

    /// <summary>Legt die Einstellung eines Benutzers an.</summary>
    public static WmsUserSetting Create(Guid id, Guid userId, string orderGroup)
    {
        if (id == Guid.Empty || userId == Guid.Empty)
        {
            throw new ArgumentException("Einstellung und Benutzer brauchen eine Id.");
        }

        var setting = new WmsUserSetting(id, userId);
        setting.SetOrderGroup(orderGroup);
        return setting;
    }

    /// <summary>Setzt die Auftragsgruppe (leer erlaubt: dann zeigt die Geräteliste nur gesperrte Etappen).</summary>
    public void SetOrderGroup(string orderGroup) =>
        OrderGroup = WmsValues.Text(orderGroup, WmsValues.OrderGroupMaxLength, "Auftragsgruppe");
}

/// <summary>Entitäten der Altschlüssel (<c>wms_legacy_keys.entity</c>; 3.12, E-4).</summary>
public static class WmsLegacyEntities
{
    public const string Location = "location";
    public const string Stock = "stock";
    public const string Movement = "movement";
    public const string User = "user";
    public const string Order = "order";
    public const string Task = "task";
    public const string Position = "position";
    public const string ErpItem = "erp-item";

    /// <summary>Alle zulässigen Entitäten.</summary>
    public static readonly IReadOnlyList<string> All = [Location, Stock, Movement, User, Order, Task, Position, ErpItem];
}

/// <summary>
/// Altschlüssel des WMS → Helios-Id (<c>wms_legacy_keys</c>; Schlüssel <c>(tenant_id, entity, legacy_id)</c>; E-4):
/// Zeilen in Tabellen anderer Pakete und Zuordnungen auf vorhandene Helios-Zeilen.
/// </summary>
public sealed class WmsLegacyKey : ITenantScoped, ITenantStamp
{
    private WmsLegacyKey(string entity, int legacyId, Guid targetId)
    {
        Entity = entity;
        LegacyId = legacyId;
        TargetId = targetId;
    }

    private WmsLegacyKey()
    {
    }

    /// <inheritdoc />
    public Guid TenantId { get; private set; }

    /// <summary>Entität (<see cref="WmsLegacyEntities"/>).</summary>
    public string Entity { get; private set; } = string.Empty;

    public int LegacyId { get; private set; }

    public Guid TargetId { get; private set; }

    /// <summary>Legt eine Zuordnung an.</summary>
    public static WmsLegacyKey Create(string entity, int legacyId, Guid targetId)
    {
        var name = WmsValues.Clean(entity).ToLowerInvariant();
        if (!WmsLegacyEntities.All.Contains(name))
        {
            throw new BusinessRuleViolationException(WmsRuleNames.LegacyEntityUnknown, $"Unbekannte Entität «{entity}» eines Altschlüssels.");
        }

        if (targetId == Guid.Empty)
        {
            throw new ArgumentException("Ein Altschlüssel braucht ein Ziel.", nameof(targetId));
        }

        return new WmsLegacyKey(name, legacyId, targetId);
    }

    /// <summary>Ändert das Ziel (wiederholte Übernahme).</summary>
    public void Retarget(Guid targetId) =>
        TargetId = targetId != Guid.Empty ? targetId : throw new ArgumentException("Ein Altschlüssel braucht ein Ziel.", nameof(targetId));

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetTenant(Guid tenantId) => TenantId = tenantId;
}
