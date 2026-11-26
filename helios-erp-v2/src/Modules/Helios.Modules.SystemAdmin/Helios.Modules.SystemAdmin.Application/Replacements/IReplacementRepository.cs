using Helios.Modules.SystemAdmin.Domain.Replacements;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Replacements;

/// <summary>Ein Benutzer, wie die Maske ihn links in der Liste zeigt.</summary>
/// <param name="IsDeleted">Der Benutzer ist gelöscht (Maske «Benutzer»).</param>
/// <param name="IsMember">Der Benutzer hat eine nicht gelöschte Zuordnung zu dieser Firma.</param>
/// <param name="RepresentedCount">Anzahl der Benutzer, die er in dieser Firma vertritt.</param>
public sealed record ReplacementUserRow(
    UserId Id,
    string UserName,
    string FirstName,
    string LastName,
    bool IsLocked,
    bool IsDeleted,
    bool IsMember,
    int RepresentedCount);

/// <summary>Eine Stellvertretung mit den Angaben des vertretenen Benutzers.</summary>
/// <param name="IsDeleted">Der vertretene Benutzer ist gelöscht.</param>
/// <param name="IsMember">Der vertretene Benutzer hat eine nicht gelöschte Zuordnung zu dieser Firma.</param>
public sealed record ReplacementRow(
    UserReplacementId Id,
    UserId UserId,
    UserId RepresentedUserId,
    string UserName,
    string FirstName,
    string LastName,
    bool IsLocked,
    bool IsDeleted,
    bool IsMember);

/// <summary>
/// Datenzugriff der Maske «Benutzer Stellvertreter / Gruppenleiter».
/// </summary>
/// <remarks>
/// «Diese Firma» ist überall die Firma der laufenden Anfrage; Stellvertretungen anderer
/// Firmen sind unsichtbar, logisch gelöschte gelten als nicht vorhanden. Benutzer stehen
/// über den Firmen: zu dieser Firma gehört, wer eine nicht gelöschte Zuordnung
/// («Firmenbenutzer») hat.
/// </remarks>
public interface IReplacementRepository
{
    /// <summary>
    /// Die Benutzer der Maske: alle nicht gelöschten Benutzer mit Zuordnung zu dieser Firma
    /// und zusätzlich jeder Benutzer, der in dieser Firma noch jemanden vertritt (auch wenn er
    /// gelöscht oder nicht mehr zugeordnet ist, damit sich seine Einträge entfernen lassen).
    /// </summary>
    Task<IReadOnlyList<ReplacementUserRow>> ListUsersAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Ein Benutzer mit seinem Stand in dieser Firma, auch wenn er gelöscht oder nicht
    /// zugeordnet ist; <c>null</c>, wenn es die Id nicht gibt.
    /// </summary>
    Task<ReplacementUserRow?> FindUserAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Die Stellvertretungen eines Benutzers in dieser Firma (wen er vertritt).</summary>
    Task<IReadOnlyList<ReplacementRow>> ListForUserAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Eine Stellvertretung dieser Firma mit den Angaben des vertretenen Benutzers, im gespeicherten Stand.</summary>
    Task<ReplacementRow?> FindRowAsync(UserReplacementId id, CancellationToken cancellationToken);

    /// <summary>Eine Stellvertretung dieser Firma zum Löschen.</summary>
    Task<UserReplacement?> GetByIdAsync(UserReplacementId id, CancellationToken cancellationToken);

    /// <summary>Es gibt in dieser Firma bereits die Stellvertretung für dieses Paar.</summary>
    Task<bool> ExistsAsync(UserId userId, UserId representedUserId, CancellationToken cancellationToken);

    /// <summary>Fügt eine Stellvertretung hinzu; sie gehört zu dieser Firma.</summary>
    Task AddAsync(UserReplacement replacement, CancellationToken cancellationToken);

    /// <summary>Löscht die Stellvertretung logisch: die Zeile bleibt als Historie erhalten.</summary>
    void Remove(UserReplacement replacement);

    /// <summary>Ids der Benutzer, die <paramref name="userId"/> in dieser Firma vertritt.</summary>
    Task<IReadOnlyList<UserId>> ListRepresentedUserIdsAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Ids der Benutzer, die <paramref name="representedUserId"/> in dieser Firma vertreten.</summary>
    Task<IReadOnlyList<UserId>> ListRepresentingUserIdsAsync(UserId representedUserId, CancellationToken cancellationToken);
}
