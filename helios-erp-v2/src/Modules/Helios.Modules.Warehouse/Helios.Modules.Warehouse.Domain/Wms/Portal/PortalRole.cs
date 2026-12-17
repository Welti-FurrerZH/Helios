using System.Globalization;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>
/// Portalrolle (Tabelle <c>wms_portal_roles</c>; Original <c>tblRole</c> mit <c>IsWebAPI = 1</c>, gepflegt in der Maske
/// «Rolle»). Gepflegt in der Maske «Zugriffsberechtigung Web» (WR-P20, A-P19); eine Rolle mit aktiven Konten wird nur
/// deaktiviert, wenn keines mehr aktiv ist.
/// </summary>
public sealed class PortalRole : AuditableEntity<PortalRoleId>
{
    private PortalRole(PortalRoleId id)
        : base(id)
    {
    }

    private PortalRole()
    {
    }

    /// <summary>Nummer, eindeutig je Mandant (Original <c>intRoleID</c>).</summary>
    public int Number { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    /// <summary>Altsystem <c>intRoleID</c>.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Legt eine aktive Rolle an; die Eindeutigkeit der Nummer prüft der Befehl (Index).</summary>
    public static PortalRole Create(int number, string name, string description, int? legacyId)
    {
        if (number < 1)
        {
            throw new BusinessRuleViolationException(
                PortalRuleNames.ValueInvalid,
                string.Create(CultureInfo.InvariantCulture, $"Die Nummer der Rolle muss ab 1 sein (erhalten: {number})."));
        }

        var role = new PortalRole(PortalRoleId.New())
        {
            Number = number,
            IsActive = true,
            LegacyId = legacyId,
        };
        role.Update(name, description);
        return role;
    }

    /// <summary>Benennt die Rolle um.</summary>
    public void Update(string name, string description)
    {
        var newName = PortalText.Required(name, PortalLimits.RoleNameMaxLength, "Name der Rolle");
        Description = PortalText.Clean(description);
        Name = newName;
    }

    /// <summary>Deaktiviert die Rolle; mit aktiven (nicht deaktivierten) Konten abgelehnt (WR-P20).</summary>
    public PortalResult Deactivate(bool hasActiveAccounts)
    {
        if (hasActiveAccounts)
        {
            return PortalResult.Fail(
                PortalResultCodes.RoleInUse,
                "WR-P20",
                "Die Rolle hat noch aktive Konten und lässt sich nicht deaktivieren.");
        }

        IsActive = false;
        return PortalResult.Ok();
    }

    public void Activate() => IsActive = true;
}
