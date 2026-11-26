using Helios.Modules.SystemAdmin.Application.Access;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

/// <summary>
/// Datenzugriff der Maske «Zugriffsberechtigung».
/// </summary>
/// <remarks>
/// Die Abfragefilter des Kontexts beschränken jede Abfrage auf die Firma der laufenden Anfrage
/// und auf nicht gelöschte Rollen; die Rechte-Einträge lädt das Modell immer mit.
/// </remarks>
internal sealed class AccessAdminRepository(SystemAdminDbContext context) : IAccessAdminRepository
{
    public async Task<IReadOnlyList<Role>> ListRolesAsync(CancellationToken cancellationToken) =>
        await context.Roles
            .AsNoTracking()
            .OrderBy(role => role.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<Role?> FindRoleAsync(RoleId roleId, CancellationToken cancellationToken) =>
        context.Roles
            .AsNoTracking()
            .FirstOrDefaultAsync(role => role.Id == roleId, cancellationToken);

    public Task<Role?> GetRoleForUpdateAsync(RoleId roleId, CancellationToken cancellationToken) =>
        context.Roles
            .AsTracking()
            .FirstOrDefaultAsync(role => role.Id == roleId, cancellationToken);

    /// <summary>
    /// Die Rechte-Einträge liegen in eigenen Zeilen. Ändern sich nur sie, schriebe EF Core die
    /// Zeile der Rolle nicht: ihre Versionsmarke bliebe stehen, und zwei gleichzeitige Änderungen
    /// derselben Rolle überschrieben sich unbemerkt. Deshalb wird die Rolle als geändert
    /// vorgemerkt. Das Speichern setzt dann «geändert am/von», prüft die Versionsmarke und
    /// meldet einen Konflikt, wenn die Rolle inzwischen anders gespeichert wurde.
    /// </summary>
    public void MarkAccessChanged(Role role)
    {
        ArgumentNullException.ThrowIfNull(role);

        var entry = context.Entry(role);
        if (entry.State == EntityState.Detached)
        {
            throw new InvalidOperationException(
                "Die Rolle wird nicht verfolgt. Zum Ändern muss sie über GetRoleForUpdateAsync geladen sein.");
        }

        if (entry.State == EntityState.Unchanged)
        {
            entry.Property(tracked => tracked.ModifiedAt).IsModified = true;
        }
    }
}
