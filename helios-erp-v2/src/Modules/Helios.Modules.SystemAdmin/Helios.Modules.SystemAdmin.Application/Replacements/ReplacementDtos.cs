namespace Helios.Modules.SystemAdmin.Application.Replacements;

/// <summary>Benutzer in der Liste der Maske «Benutzer Stellvertreter / Gruppenleiter».</summary>
/// <param name="UserName">Anmeldename.</param>
/// <param name="DisplayName">Vor- und Nachname, ersatzweise der Anmeldename.</param>
/// <param name="IsLocked">Der Benutzer ist gesperrt (Maske «Benutzer»).</param>
/// <param name="IsDeleted">Der Benutzer ist gelöscht.</param>
/// <param name="IsMember">Der Benutzer ist dieser Firma zugeordnet (Maske «Firmenbenutzer»).</param>
/// <param name="RepresentedCount">Anzahl der Benutzer, die er vertritt.</param>
/// <param name="CanBeAdded">
/// Der Benutzer lässt sich als vertretener Benutzer hinzufügen: zugeordnet, nicht gelöscht,
/// nicht gesperrt.
/// </param>
/// <param name="IsFormerUser">
/// Früherer Benutzer: nicht gelöscht, aber dieser Firma nicht (mehr) zugeordnet. Er steht nur
/// noch in der Liste, weil er jemanden vertritt; seine Einträge bleiben lesbar und lassen sich
/// entfernen, neue erhält er nicht.
/// </param>
public sealed record ReplacementUserDto(
    Guid Id,
    string UserName,
    string DisplayName,
    bool IsLocked,
    bool IsDeleted,
    bool IsMember,
    int RepresentedCount,
    bool CanBeAdded,
    bool IsFormerUser);

/// <summary>Eine Stellvertretung: der Benutzer vertritt den vertretenen Benutzer und sieht dessen Vorgänge.</summary>
/// <param name="UserId">Der Stellvertreter oder Gruppenleiter.</param>
/// <param name="RepresentedUserId">Der vertretene Benutzer.</param>
/// <param name="UserName">Anmeldename des vertretenen Benutzers.</param>
/// <param name="DisplayName">Vor- und Nachname des vertretenen Benutzers, ersatzweise der Anmeldename.</param>
/// <param name="IsLocked">Der vertretene Benutzer ist gesperrt.</param>
/// <param name="IsDeleted">Der vertretene Benutzer ist gelöscht.</param>
/// <param name="IsMember">Der vertretene Benutzer ist dieser Firma zugeordnet.</param>
/// <param name="IsFormerUser">
/// Der vertretene Benutzer ist ein früherer Benutzer: nicht gelöscht, aber dieser Firma nicht
/// (mehr) zugeordnet. Seine Vorgänge bleiben für den Stellvertreter sichtbar.
/// </param>
public sealed record ReplacementDto(
    Guid Id,
    Guid UserId,
    Guid RepresentedUserId,
    string UserName,
    string DisplayName,
    bool IsLocked,
    bool IsDeleted,
    bool IsMember,
    bool IsFormerUser);

/// <summary>Ein Benutzer mit allen Benutzern, die er vertritt.</summary>
public sealed record UserReplacementsDto(ReplacementUserDto User, IReadOnlyList<ReplacementDto> Replacements);

internal static class ReplacementMapping
{
    public static ReplacementUserDto ToDto(this ReplacementUserRow row) =>
        new(
            row.Id.Value,
            row.UserName,
            DisplayName(row.FirstName, row.LastName, row.UserName),
            row.IsLocked,
            row.IsDeleted,
            row.IsMember,
            row.RepresentedCount,
            ReplacementSupport.CanBeRepresented(row),
            ReplacementSupport.IsFormerUser(row.IsMember, row.IsDeleted));

    public static ReplacementDto ToDto(this ReplacementRow row) =>
        new(
            row.Id.Value,
            row.UserId.Value,
            row.RepresentedUserId.Value,
            row.UserName,
            DisplayName(row.FirstName, row.LastName, row.UserName),
            row.IsLocked,
            row.IsDeleted,
            row.IsMember,
            ReplacementSupport.IsFormerUser(row.IsMember, row.IsDeleted));

    /// <summary>Vor- und Nachname, ersatzweise der Anmeldename (wie <c>User.DisplayName</c>).</summary>
    private static string DisplayName(string firstName, string lastName, string userName)
    {
        var name = $"{firstName} {lastName}".Trim();
        return name.Length > 0 ? name : userName;
    }
}
