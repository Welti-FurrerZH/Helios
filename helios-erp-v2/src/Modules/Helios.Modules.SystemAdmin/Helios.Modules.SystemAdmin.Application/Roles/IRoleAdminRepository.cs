using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Roles;

/// <summary>Zeile der Rollenliste: die Rolle ohne ihre Rechte-Einträge, mit der Anzahl ihrer Benutzer.</summary>
/// <param name="MemberCount">Anzahl der nicht gelöschten Firmenzuordnungen mit dieser Rolle.</param>
/// <param name="Version">Versionsmarke der Rolle.</param>
public sealed record RoleSummary(RoleId Id, string Name, string Description, int MemberCount, uint Version);

/// <summary>
/// Datenzugriff der Maske «Rolle». Alle Methoden arbeiten in der Firma der laufenden
/// Anfrage: Rollen und Firmenzuordnungen anderer Firmen sowie logisch gelöschte Zeilen
/// gelten als nicht vorhanden.
/// </summary>
public interface IRoleAdminRepository
{
    /// <summary>Alle Rollen der Firma mit der Anzahl ihrer Benutzer, unsortiert.</summary>
    Task<IReadOnlyList<RoleSummary>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Lädt eine Rolle zum Ändern; <c>null</c>, wenn es sie in der Firma nicht gibt.</summary>
    Task<Role?> GetByIdAsync(RoleId id, CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Firmenzuordnungen mit dieser Rolle.</summary>
    Task<int> CountMembersAsync(RoleId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolle, mit der ein Benutzer in der Firma arbeitet; <c>null</c>, wenn er ihr nicht
    /// zugeordnet ist.
    /// </summary>
    Task<RoleId?> FindRoleOfUserAsync(UserId userId, CancellationToken cancellationToken = default);

    Task AddAsync(Role role, CancellationToken cancellationToken = default);

    /// <summary>Meldet eine geladene Rolle als geändert.</summary>
    void Update(Role role);

    /// <summary>
    /// Löscht die Rolle logisch. Die Zeile und ihre Rechte-Einträge bleiben in der Datenbank.
    /// </summary>
    void Remove(Role role);
}
