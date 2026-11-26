using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Users;

/// <summary>
/// Benutzer, wie die Maske «Benutzer» ihn zeigt. Das Passwort und sein Hash gehören nie dazu;
/// die Maske erfährt nur, ob eines gesetzt ist.
/// </summary>
/// <param name="Initials">Kürzel (Feld «Initiale»).</param>
/// <param name="AbacusNumber">Mitarbeiter-Nummer; <c>null</c>, wenn keine erfasst ist.</param>
/// <param name="IsLocked">Feld «Gesperrt»: von einem Verwalter gesperrt.</param>
/// <param name="HasPassword">Es ist ein Passwort gesetzt; ohne Passwort ist keine Anmeldung möglich.</param>
/// <param name="MustChangePassword">Der Benutzer muss das Passwort bei der nächsten Anmeldung ersetzen.</param>
/// <param name="IsLockedOut">Die Anmeldung ist nach zu vielen Fehlversuchen vorübergehend gesperrt.</param>
/// <param name="LockoutEnd">Ende dieser vorübergehenden Sperre; <c>null</c>, wenn keine läuft.</param>
/// <param name="IsCompanyMember">Der Benutzer ist der Firma des Aufrufers zugeordnet (Maske «Firmenbenutzer»).</param>
/// <param name="IsAdministrator">Seine Zuordnung zu dieser Firma trägt das Kennzeichen «Administrator».</param>
/// <param name="BelongsToOtherCompany">Der Benutzer gehört auch einer anderen Firma an.</param>
/// <param name="IsCurrentUser">Es ist der angemeldete Benutzer selbst; er kann sich weder sperren noch löschen.</param>
/// <param name="Editable">
/// Der Aufrufer darf diesen Benutzer ändern und löschen, sofern seine Rolle das Recht dazu
/// hat. <c>false</c>, wenn der Benutzer auch einer anderen Firma angehört oder Administrator
/// ist und der Aufrufer nicht.
/// </param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record UserDto(
    Guid Id,
    string UserName,
    string FirstName,
    string LastName,
    string DisplayName,
    string Initials,
    int? AbacusNumber,
    string Email,
    string Phone,
    string Fax,
    string Website,
    string Street,
    string PostalCode,
    string City,
    string JobFunction,
    string ManagementLevel,
    string LanguageCode,
    string WorkLanguageCode,
    bool IsLocked,
    bool IsFieldStaff,
    bool CanTransferOrders,
    bool IsMiddleman,
    bool CanLockCustomers,
    bool CanEditInvoiceValueDate,
    bool HasPassword,
    bool MustChangePassword,
    DateTimeOffset? LastSignInAt,
    bool IsLockedOut,
    DateTimeOffset? LockoutEnd,
    bool IsCompanyMember,
    bool IsAdministrator,
    bool BelongsToOtherCompany,
    bool IsCurrentUser,
    bool Editable,
    uint Version);

internal static class UserMapping
{
    public static UserDto ToDto(this UserAdminRow row, ICurrentUser currentUser, DateTimeOffset now)
    {
        var user = row.User;
        var isLockedOut = user.IsLockedOut(now);

        return new UserDto(
            user.Id.Value,
            user.UserName,
            user.FirstName,
            user.LastName,
            user.DisplayName,
            user.Initials,
            user.AbacusNumber,
            user.Email,
            user.Phone,
            user.Fax,
            user.Website,
            user.Street,
            user.PostalCode,
            user.City,
            user.JobFunction,
            user.ManagementLevel,
            user.LanguageCode,
            user.WorkLanguageCode,
            user.IsLocked,
            user.IsFieldStaff,
            user.CanTransferOrders,
            user.IsMiddleman,
            user.CanLockCustomers,
            user.CanEditInvoiceValueDate,
            user.HasPassword,
            user.MustChangePassword,
            user.LastSignInAt,
            isLockedOut,
            isLockedOut ? user.LockoutEnd : null,
            row.Scope.IsMember,
            row.Scope.IsAdministrator,
            row.Scope.BelongsToOtherCompany,
            UserAdminSupport.IsSelf(currentUser, user.Id),
            UserAdminSupport.ChangeDenied(row, currentUser) is null,
            user.Version);
    }
}
