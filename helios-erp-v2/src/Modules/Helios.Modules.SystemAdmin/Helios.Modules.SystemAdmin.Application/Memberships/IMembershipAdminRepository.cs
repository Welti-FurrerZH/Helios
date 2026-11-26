using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Memberships;

/// <summary>Der Bereich einer Zuordnung, wie die Liste ihn beschriftet.</summary>
/// <param name="IsDeleted">Der Bereich ist gelöscht; die Zuordnung verweist noch auf ihn.</param>
public sealed record MembershipDepartmentRow(DepartmentId Id, int Number, string Abbreviation, string Name, bool IsDeleted);

/// <summary>Zeile der Maske «Firmenbenutzer»: die Zuordnung mit den Namen von Benutzer, Rolle und Bereich.</summary>
/// <param name="IsUserDeleted">
/// Der Benutzer ist gelöscht, die Zuordnung besteht aber noch. Sie bleibt sichtbar, damit sie
/// sich entfernen lässt.
/// </param>
public sealed record MembershipRow(
    MembershipId Id,
    UserId UserId,
    string UserName,
    string FirstName,
    string LastName,
    bool IsUserLocked,
    bool IsUserDeleted,
    RoleId RoleId,
    string RoleName,
    bool IsAdministrator,
    string Printer1,
    string Printer2,
    string Printer3,
    uint Version,
    DepartmentId? DepartmentId)
{
    /// <summary>
    /// Nummer, Abkürzung und Name des Bereichs; <c>null</c>, wenn die Zuordnung keinen Bereich hat.
    /// Auch ein gelöschter Bereich wird geliefert, damit die Zeile beschriftet bleibt.
    /// </summary>
    public MembershipDepartmentRow? Department { get; init; }
}

/// <summary>Benutzer, der noch keiner Firma zugeordnet ist.</summary>
public sealed record AssignableUserRow(UserId Id, string UserName, string FirstName, string LastName, bool IsLocked);

/// <summary>Rolle der eigenen Firma für die Auswahl im Formular.</summary>
public sealed record RoleOptionRow(RoleId Id, string Name);

/// <summary>
/// Datenzugriff der Maske «Firmenbenutzer».
/// </summary>
/// <remarks>
/// «Diese Firma» ist überall die Firma der laufenden Anfrage. Zuordnungen und Rollen anderer
/// Firmen sind unsichtbar; die einzige Ausnahme ist
/// <see cref="HasMembershipInOtherCompanyAsync"/>, das ausdrücklich über die Firmen hinweg
/// fragt. Logisch gelöschte Zuordnungen und Rollen gelten als nicht vorhanden.
/// </remarks>
public interface IMembershipAdminRepository
{
    /// <summary>Alle Zuordnungen dieser Firma mit den Namen von Benutzer und Rolle.</summary>
    Task<IReadOnlyList<MembershipRow>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Eine Zuordnung dieser Firma mit den Namen von Benutzer und Rolle, im gespeicherten Stand.</summary>
    Task<MembershipRow?> FindRowAsync(MembershipId id, CancellationToken cancellationToken);

    /// <summary>Eine Zuordnung dieser Firma zum Ändern oder Löschen.</summary>
    Task<Membership?> GetByIdAsync(MembershipId id, CancellationToken cancellationToken);

    /// <summary>Fügt eine Zuordnung hinzu; sie gehört zu dieser Firma.</summary>
    Task AddAsync(Membership membership, CancellationToken cancellationToken);

    /// <summary>Löscht die Zuordnung logisch: die Zeile bleibt als Historie erhalten.</summary>
    void Remove(Membership membership);

    /// <summary>Es gibt einen nicht gelöschten Benutzer mit dieser Id (Benutzer stehen über den Firmen).</summary>
    Task<bool> UserExistsAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Der Benutzer ist dieser Firma bereits zugeordnet.</summary>
    Task<bool> HasMembershipInThisCompanyAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Der Benutzer ist einer anderen Firma zugeordnet (Abfrage über alle Firmen).</summary>
    Task<bool> HasMembershipInOtherCompanyAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Es gibt in dieser Firma eine nicht gelöschte Rolle mit dieser Id.</summary>
    Task<bool> RoleExistsAsync(RoleId roleId, CancellationToken cancellationToken);

    /// <summary>Es gibt in dieser Firma einen nicht gelöschten Bereich mit dieser Id.</summary>
    Task<bool> DepartmentExistsAsync(DepartmentId departmentId, CancellationToken cancellationToken);

    /// <summary>Nicht gelöschte Benutzer, die noch keiner Firma zugeordnet sind.</summary>
    Task<IReadOnlyList<AssignableUserRow>> ListAssignableUsersAsync(CancellationToken cancellationToken);

    /// <summary>Die Rollen dieser Firma.</summary>
    Task<IReadOnlyList<RoleOptionRow>> ListRolesAsync(CancellationToken cancellationToken);
}
