using Helios.Modules.SystemAdmin.Domain.Identity;

namespace Helios.Modules.SystemAdmin.Application.Roles;

/// <summary>Rolle der Firma, wie die Maske «Rolle» sie zeigt.</summary>
/// <param name="MemberCount">
/// Anzahl der Benutzer der Firma, die mit dieser Rolle arbeiten (nicht gelöschte
/// Firmenzuordnungen). Eine Rolle mit Benutzern lässt sich nicht löschen.
/// </param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record RoleDto(
    Guid Id,
    string Name,
    string Description,
    int MemberCount,
    uint Version);

internal static class RoleMapping
{
    public static RoleDto ToDto(this RoleSummary role) =>
        new(role.Id.Value, role.Name, role.Description, role.MemberCount, role.Version);

    public static RoleDto ToDto(this Role role, int memberCount) =>
        new(role.Id.Value, role.Name, role.Description, memberCount, role.Version);
}
