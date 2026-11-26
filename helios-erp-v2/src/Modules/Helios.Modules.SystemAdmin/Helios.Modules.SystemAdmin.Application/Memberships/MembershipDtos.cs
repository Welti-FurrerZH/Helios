using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Memberships;

/// <summary>Zuordnung eines Benutzers zur Firma, wie die Maske «Firmenbenutzer» sie zeigt.</summary>
/// <param name="UserName">Anmeldename des Benutzers.</param>
/// <param name="DisplayName">Vor- und Nachname, ersatzweise der Anmeldename.</param>
/// <param name="IsUserLocked">Der Benutzer ist gesperrt (Maske «Benutzer»).</param>
/// <param name="IsUserDeleted">Der Benutzer ist gelöscht; die Zuordnung ist ohne Wirkung und kann entfernt werden.</param>
/// <param name="Printer1">«1. Drucker»; leer bedeutet «Drucker der Firma». Ebenso die beiden weiteren.</param>
/// <param name="DepartmentId">Bereich, in dem der Benutzer in der Firma arbeitet; <c>null</c> ohne Bereich.</param>
/// <param name="DepartmentNumber">Nummer des Bereichs; <c>null</c> ohne Bereich.</param>
/// <param name="DepartmentAbbreviation">Abkürzung des Bereichs; leer ohne Bereich.</param>
/// <param name="DepartmentName">Name des Bereichs; leer ohne Bereich.</param>
/// <param name="IsDepartmentDeleted">
/// Der eingetragene Bereich ist gelöscht. Die Sitzung des Benutzers hat dann keinen Bereich;
/// die Zuordnung lässt sich weiterhin ändern, der Bereich aber nur durch einen bestehenden
/// ersetzen oder entfernen.
/// </param>
/// <param name="IsOwn">
/// Es ist die Zuordnung des angemeldeten Benutzers. Rolle, Bereich und Kennzeichen
/// «Administrator» lassen sich dann nicht ändern, und die Zuordnung lässt sich nicht löschen.
/// </param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record MembershipDto(
    Guid Id,
    Guid UserId,
    string UserName,
    string DisplayName,
    bool IsUserLocked,
    bool IsUserDeleted,
    Guid RoleId,
    string RoleName,
    bool IsAdministrator,
    string Printer1,
    string Printer2,
    string Printer3,
    bool IsOwn,
    uint Version,
    Guid? DepartmentId,
    int? DepartmentNumber,
    string DepartmentAbbreviation,
    string DepartmentName,
    bool IsDepartmentDeleted);

/// <summary>Benutzer, der sich der Firma zuordnen lässt.</summary>
public sealed record AssignableUserDto(Guid Id, string UserName, string DisplayName, bool IsLocked);

/// <summary>Rolle der Firma für die Auswahl.</summary>
public sealed record RoleOptionDto(Guid Id, string Name);

/// <summary>Auswahllisten des Formulars der Maske «Firmenbenutzer».</summary>
/// <param name="AssignableUsers">
/// Benutzer ohne Zuordnung zu irgendeiner Firma. Leer für Aufrufer ohne Änderungsrecht: sie
/// können niemanden zuordnen und brauchen die Liste nicht.
/// </param>
/// <param name="Roles">Die Rollen der Firma.</param>
public sealed record MembershipLookupsDto(
    IReadOnlyList<AssignableUserDto> AssignableUsers,
    IReadOnlyList<RoleOptionDto> Roles);

internal static class MembershipMapping
{
    public static MembershipDto ToDto(this MembershipRow row, UserId? currentUserId) =>
        new(
            row.Id.Value,
            row.UserId.Value,
            row.UserName,
            DisplayName(row.FirstName, row.LastName, row.UserName),
            row.IsUserLocked,
            row.IsUserDeleted,
            row.RoleId.Value,
            row.RoleName,
            row.IsAdministrator,
            row.Printer1,
            row.Printer2,
            row.Printer3,
            currentUserId is { } own && own == row.UserId,
            row.Version,
            row.DepartmentId?.Value,
            row.Department?.Number,
            row.Department?.Abbreviation ?? string.Empty,
            row.Department?.Name ?? string.Empty,
            // Ein Verweis, zu dem es keinen Bereich gibt, gilt wie ein gelöschter Bereich.
            row.DepartmentId is not null && row.Department is not { IsDeleted: false });

    public static AssignableUserDto ToDto(this AssignableUserRow row) =>
        new(row.Id.Value, row.UserName, DisplayName(row.FirstName, row.LastName, row.UserName), row.IsLocked);

    /// <summary>Vor- und Nachname, ersatzweise der Anmeldename (wie <c>User.DisplayName</c>).</summary>
    private static string DisplayName(string firstName, string lastName, string userName)
    {
        var name = $"{firstName} {lastName}".Trim();
        return name.Length > 0 ? name : userName;
    }
}
