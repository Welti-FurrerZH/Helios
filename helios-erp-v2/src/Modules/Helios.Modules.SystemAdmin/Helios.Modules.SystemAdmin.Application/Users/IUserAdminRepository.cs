using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Users;

/// <summary>
/// Stellung eines Benutzers zur Firma des Aufrufers. Benutzer stehen über den Firmen; diese
/// Angaben entscheiden, ob ein Benutzer in der Maske erscheint und ob er dort änderbar ist.
/// </summary>
/// <param name="IsMember">Der Benutzer hat eine nicht gelöschte Zuordnung zu dieser Firma.</param>
/// <param name="IsAdministrator">Seine Zuordnung zu dieser Firma trägt das Kennzeichen «Administrator».</param>
/// <param name="BelongsToOtherCompany">Der Benutzer hat eine nicht gelöschte Zuordnung zu einer anderen Firma.</param>
public readonly record struct UserCompanyScope(bool IsMember, bool IsAdministrator, bool BelongsToOtherCompany)
{
    /// <summary>
    /// Die Maske zeigt die Benutzer der eigenen Firma und Benutzer ohne jede Zuordnung
    /// (damit neu angelegte Benutzer zugeordnet werden können). Wer nur einer anderen Firma
    /// angehört, gilt als nicht vorhanden.
    /// </summary>
    public bool IsVisible => IsMember || !BelongsToOtherCompany;

    /// <summary>Leitet die Stellung aus den nicht gelöschten Zuordnungen eines Benutzers über alle Firmen ab.</summary>
    /// <param name="companyId">Die Firma des Aufrufers.</param>
    /// <param name="memberships">Firma und Kennzeichen «Administrator» jeder nicht gelöschten Zuordnung des Benutzers.</param>
    public static UserCompanyScope From(TenantId companyId, IEnumerable<(Guid TenantId, bool IsAdministrator)> memberships)
    {
        ArgumentNullException.ThrowIfNull(memberships);

        var isMember = false;
        var isAdministrator = false;
        var belongsToOtherCompany = false;

        foreach (var (tenantId, administrator) in memberships)
        {
            if (tenantId == companyId.Value)
            {
                isMember = true;
                isAdministrator |= administrator;
            }
            else
            {
                belongsToOtherCompany = true;
            }
        }

        return new UserCompanyScope(isMember, isAdministrator, belongsToOtherCompany);
    }
}

/// <summary>Ein Benutzer zusammen mit seiner Stellung zur Firma des Aufrufers.</summary>
public sealed record UserAdminRow(User User, UserCompanyScope Scope);

/// <summary>
/// Ein Benutzer für die Auswahllisten anderer Masken, mit seiner Zuordnung zur Firma des Aufrufers.
/// </summary>
/// <param name="User">Der Benutzer, nur zum Lesen; auch ein logisch gelöschter, wo verlangt.</param>
/// <param name="IsCompanyMember">Der Benutzer hat eine nicht gelöschte Zuordnung zu dieser Firma.</param>
/// <param name="DepartmentId">Bereich dieser Zuordnung; <c>null</c> ohne Bereich oder ohne Zuordnung.</param>
public sealed record UserOptionRow(User User, bool IsCompanyMember, DepartmentId? DepartmentId);

/// <summary>
/// Datenzugriff der Maske «Benutzer».
/// </summary>
/// <remarks>
/// Benutzer stehen über den Firmen, Zuordnungen gehören zu einer Firma. Die Firma des
/// Aufrufers wird deshalb ausdrücklich genannt; für die Frage «gehört der Benutzer auch
/// einer anderen Firma an?» liest die Implementierung Zuordnungen über alle Firmen hinweg.
/// Logisch gelöschte Benutzer und Zuordnungen gelten überall als nicht vorhanden, ausser in
/// den Abfragen für die Auswahllisten anderer Masken, die gelöschte Benutzer ausdrücklich
/// liefern (<see cref="ListOptionRowsAsync"/>, <see cref="ListOptionRowsByIdsAsync"/>).
/// </remarks>
public interface IUserAdminRepository
{
    /// <summary>
    /// Die Benutzer mit einer nicht gelöschten Zuordnung zu dieser Firma, je mit dem Bereich der
    /// Zuordnung; in einer einzigen Abfrage und nur zum Lesen. Die Reihenfolge ist nicht bestimmt.
    /// </summary>
    /// <param name="companyId">Die Firma des Aufrufers.</param>
    /// <param name="includeDeleted">
    /// Auch logisch gelöschte Benutzer; ihre Zuordnung bleibt beim Löschen des Benutzers stehen.
    /// </param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    Task<IReadOnlyList<UserOptionRow>> ListOptionRowsAsync(TenantId companyId, bool includeDeleted, CancellationToken cancellationToken);

    /// <summary>
    /// Die Benutzer mit diesen Ids, auch logisch gelöschte und solche ohne Zuordnung zu dieser
    /// Firma (<see cref="UserOptionRow.IsCompanyMember"/>); in einer einzigen Abfrage und nur zum
    /// Lesen. Unbekannte Ids fehlen im Ergebnis, die Reihenfolge ist nicht bestimmt.
    /// </summary>
    /// <param name="ids">Die gesuchten Benutzer.</param>
    /// <param name="companyId">Die Firma des Aufrufers; <see cref="TenantId.Empty"/> = keine Firma, dann ist niemand zugeordnet.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    Task<IReadOnlyList<UserOptionRow>> ListOptionRowsByIdsAsync(
        IReadOnlyCollection<UserId> ids,
        TenantId companyId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Alle Benutzer, die die Maske in dieser Firma zeigt (<see cref="UserCompanyScope.IsVisible"/>).
    /// Nur zum Lesen: Änderungen an den gelieferten Benutzern werden nicht gespeichert.
    /// </summary>
    Task<IReadOnlyList<UserAdminRow>> ListAsync(TenantId companyId, CancellationToken cancellationToken);

    /// <summary>
    /// Ein Benutzer, sofern die Maske ihn in dieser Firma zeigt; sonst <c>null</c>. Änderungen
    /// am gelieferten Benutzer werden beim Abschluss des Befehls gespeichert.
    /// </summary>
    Task<UserAdminRow?> FindAsync(UserId id, TenantId companyId, CancellationToken cancellationToken);

    /// <summary>
    /// Ob ein anderer nicht gelöschter Benutzer (gleich welcher Firma) diesen Anmeldenamen trägt.
    /// </summary>
    /// <param name="normalizedUserName">Der Name in der Vergleichsform (<see cref="User.Normalize"/>).</param>
    /// <param name="except">Der Benutzer, der den Namen behalten oder erhalten soll.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    Task<bool> IsUserNameTakenAsync(string normalizedUserName, UserId? except, CancellationToken cancellationToken);

    Task AddAsync(User user, CancellationToken cancellationToken);

    /// <summary>Löscht den Benutzer logisch: die Zeile bleibt als Historie erhalten.</summary>
    void Remove(User user);

    /// <summary>Alle noch nicht beendeten Sitzungen des Benutzers, in allen Firmen.</summary>
    Task<IReadOnlyList<Session>> ListOpenSessionsAsync(UserId userId, CancellationToken cancellationToken);
}
