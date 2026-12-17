using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>
/// Zeile der Rechte: Lagerkunde (über den Kopf) × Rolle × Funktion (Tabelle <c>wms_portal_permissions</c>; Original
/// <c>xst_WMSContextAccess</c>). Nur «berechtigt» wirkt; <c>IsReadOnly</c> und <c>IsDelete</c> entfallen (WR-P15, W-P05).
/// </summary>
public sealed class PortalPermission : Entity<Guid>, ITenantScoped, ITenantStamp
{
    internal PortalPermission(Guid id, PortalAccessProfileId accessId, PortalRoleId roleId, string function, bool isEnabled, int? legacyId)
        : base(id)
    {
        AccessId = accessId;
        RoleId = roleId;
        Function = function;
        IsEnabled = isEnabled;
        LegacyId = legacyId;
    }

    private PortalPermission()
    {
        Function = string.Empty;
    }

    /// <summary>Kopf (<c>wms_portal_access</c>).</summary>
    public PortalAccessProfileId AccessId { get; private set; }

    public PortalRoleId RoleId { get; private set; }

    /// <summary>Schlüssel des Funktionskatalogs (<see cref="PortalFunctions"/>).</summary>
    public string Function { get; private set; }

    public bool IsEnabled { get; private set; }

    /// <summary>Altsystem <c>intWMSContextAccessID</c>.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Mandant (wie der Kopf; gesetzt beim Speichern).</summary>
    public Guid TenantId { get; private set; }

    /// <inheritdoc />
    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    /// <summary>Ändert die Zeile; <c>true</c>, wenn sich ein Wert geändert hat.</summary>
    internal bool Change(bool isEnabled, int? legacyId)
    {
        var changed = IsEnabled != isEnabled || (legacyId is not null && legacyId != LegacyId);
        IsEnabled = isEnabled;
        if (legacyId is not null)
        {
            LegacyId = legacyId;
        }

        return changed;
    }
}

/// <summary>
/// Rechte eines Lagerkunden im Portal (Tabelle <c>wms_portal_access</c>, Kopf mit Versionsprüfung, WR-P16). Fehlt eine
/// Zeile, gilt «nicht berechtigt» (WR-P14); Lesen legt nie Zeilen an (im Original beim Öffnen der Maske).
/// </summary>
/// <remarks>
/// Die Zeilen tragen keine eigene Versionsmarke. Ändern sich nur sie, schriebe EF Core den Kopf nicht: seine Versionsmarke
/// bliebe stehen, und zwei gleichzeitige Speicherungen derselben Rechte überschrieben sich unbemerkt. Deshalb zählt
/// <see cref="Revision"/> jede wirksame Änderung; der Kopf wird mitgeschrieben, die Versionsmarke geprüft und gewechselt
/// (Muster <c>OrderTaskReport.Revision</c>).
/// </remarks>
public sealed class PortalAccessProfile : AuditableEntity<PortalAccessProfileId>
{
    private readonly List<PortalPermission> _permissions = [];

    private PortalAccessProfile(PortalAccessProfileId id)
        : base(id)
    {
    }

    private PortalAccessProfile()
    {
    }

    public Guid WmsClientId { get; private set; }

    /// <summary>Zähler der wirksamen Änderungen an den Zeilen (WR-P16); wechselt mit jeder die Versionsmarke des Kopfs.</summary>
    public int Revision { get; private set; }

    public IReadOnlyList<PortalPermission> Permissions => _permissions.AsReadOnly();

    /// <summary>Kopf ohne Zeilen.</summary>
    public static PortalAccessProfile Create(Guid wmsClientId)
    {
        if (wmsClientId == Guid.Empty)
        {
            throw new ArgumentException("Der Lagerkunde muss angegeben sein.", nameof(wmsClientId));
        }

        return new PortalAccessProfile(PortalAccessProfileId.New()) { WmsClientId = wmsClientId };
    }

    /// <summary>
    /// Setzt «berechtigt» für Rolle und Funktion. Eine unbekannte Funktion wird abgelehnt. «Nicht berechtigt» ohne
    /// bestehende Zeile legt keine an (fehlende Zeile = nicht berechtigt; die Übernahme lässt diese Zeilen weg, 7.5).
    /// Jede wirksame Änderung erhöht <see cref="Revision"/>; ein Aufruf ohne Änderung lässt den Kopf unberührt.
    /// </summary>
    /// <param name="roleId">Die Rolle.</param>
    /// <param name="function">Schlüssel des Katalogs.</param>
    /// <param name="isEnabled">berechtigt.</param>
    /// <param name="legacyId">Altsystem <c>intWMSContextAccessID</c> (Übernahme).</param>
    public PortalResult Set(PortalRoleId roleId, string function, bool isEnabled, int? legacyId = null)
    {
        if (roleId.IsEmpty)
        {
            throw new ArgumentException("Die Rolle muss angegeben sein.", nameof(roleId));
        }

        var key = PortalText.Clean(function);
        if (!PortalFunctions.IsKnown(key))
        {
            return PortalResult.Fail(
                PortalResultCodes.FunctionUnknown,
                "WR-P14",
                $"Die Funktion «{PortalText.Shorten(key, PortalLimits.FunctionMaxLength)}» steht nicht im Funktionskatalog.");
        }

        var existing = _permissions.FirstOrDefault(permission => permission.RoleId == roleId && permission.Function == key);
        if (existing is not null)
        {
            if (existing.Change(isEnabled, legacyId))
            {
                Revision++;
            }
        }
        else if (isEnabled)
        {
            _permissions.Add(new PortalPermission(Guid.CreateVersion7(), Id, roleId, key, isEnabled: true, legacyId));
            Revision++;
        }

        return PortalResult.Ok();
    }

    /// <summary>Die freigegebenen Funktionen einer Rolle (nur Schlüssel des Katalogs).</summary>
    public IReadOnlySet<string> EnabledFunctions(PortalRoleId roleId) =>
        _permissions
            .Where(permission => permission.RoleId == roleId && permission.IsEnabled && PortalFunctions.IsKnown(permission.Function))
            .Select(permission => permission.Function)
            .ToHashSet(StringComparer.Ordinal);
}
