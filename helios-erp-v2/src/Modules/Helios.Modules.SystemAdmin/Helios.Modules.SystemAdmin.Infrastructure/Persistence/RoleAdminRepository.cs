using Helios.Modules.SystemAdmin.Application.Roles;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

/// <summary>
/// Datenzugriff der Maske «Rolle». Mandanten- und Löschfilter sind im Modell hinterlegt und
/// gelten für jede Abfrage, auch für die Firmenzuordnungen in den Unterabfragen: gezählt
/// und gefunden wird nur, was zur Firma der laufenden Anfrage gehört und nicht gelöscht ist.
/// </summary>
internal sealed class RoleAdminRepository(
    SystemAdminDbContext context,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IRoleAdminRepository
{
    /// <summary>
    /// Liest nur die Spalten der Liste; die Rechte-Einträge der Rollen werden nicht geladen.
    /// </summary>
    public async Task<IReadOnlyList<RoleSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        IQueryable<Membership> memberships = context.Memberships;

        return await context.Roles
            .AsNoTracking()
            .Select(role => new RoleSummary(
                role.Id,
                role.Name,
                role.Description,
                memberships.Count(membership => membership.RoleId == role.Id),
                role.Version))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Die Rolle wird mit ihren Rechte-Einträgen geladen und von EF Core verfolgt; geänderte
    /// Felder erkennt es beim Speichern selbst.
    /// </summary>
    public Task<Role?> GetByIdAsync(RoleId id, CancellationToken cancellationToken = default) =>
        context.Roles.FirstOrDefaultAsync(role => role.Id == id, cancellationToken);

    public Task<int> CountMembersAsync(RoleId id, CancellationToken cancellationToken = default) =>
        context.Memberships.CountAsync(membership => membership.RoleId == id, cancellationToken);

    public async Task<RoleId?> FindRoleOfUserAsync(UserId userId, CancellationToken cancellationToken = default)
    {
        var membership = await context.Memberships
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.UserId == userId, cancellationToken)
            .ConfigureAwait(false);

        return membership?.RoleId;
    }

    public async Task AddAsync(Role role, CancellationToken cancellationToken = default) =>
        await context.Roles.AddAsync(role, cancellationToken).ConfigureAwait(false);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(Role role)
    {
        if (context.Entry(role).State == EntityState.Detached)
        {
            context.Roles.Update(role);
        }
    }

    /// <summary>
    /// Löschen ist ein Soft Delete: die Zeile bleibt als Historie erhalten. Bewusst nicht über
    /// <c>context.Remove</c>: EF Core würde die Rechte-Einträge der Rolle (Fremdschlüssel mit
    /// kaskadierendem Löschen) physisch mitlöschen, bevor der Speicher-Interceptor das Löschen
    /// der Rolle in ein Soft Delete umwandelt.
    /// </summary>
    public void Remove(Role role)
    {
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;
        role.MarkDeleted(clock.UtcNow, actor);
    }
}
