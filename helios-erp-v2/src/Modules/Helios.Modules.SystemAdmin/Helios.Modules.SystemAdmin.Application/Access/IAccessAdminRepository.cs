using Helios.Modules.SystemAdmin.Domain.Identity;

namespace Helios.Modules.SystemAdmin.Application.Access;

/// <summary>
/// Datenzugriff der Maske «Zugriffsberechtigung». Implementierungen liefern nur Rollen der
/// Firma der laufenden Anfrage, die nicht gelöscht sind, und immer zusammen mit ihren
/// Rechte-Einträgen.
/// </summary>
public interface IAccessAdminRepository
{
    /// <summary>Alle Rollen der Firma zum Lesen. Die gelieferten Objekte werden nicht gespeichert.</summary>
    Task<IReadOnlyList<Role>> ListRolesAsync(CancellationToken cancellationToken);

    /// <summary>Eine Rolle der Firma im gespeicherten Stand, zum Lesen.</summary>
    Task<Role?> FindRoleAsync(RoleId roleId, CancellationToken cancellationToken);

    /// <summary>Eine Rolle der Firma zum Ändern. Änderungen an ihr werden mit dem Befehl gespeichert.</summary>
    Task<Role?> GetRoleForUpdateAsync(RoleId roleId, CancellationToken cancellationToken);

    /// <summary>
    /// Meldet, dass sich Rechte-Einträge der Rolle geändert haben. Die Rolle selbst wird dann
    /// mitgeschrieben: nur so ändert sich ihre Versionsmarke, und nur so bemerkt das Speichern,
    /// wenn inzwischen jemand anderes dieselbe Rolle geändert hat.
    /// </summary>
    void MarkAccessChanged(Role role);
}
