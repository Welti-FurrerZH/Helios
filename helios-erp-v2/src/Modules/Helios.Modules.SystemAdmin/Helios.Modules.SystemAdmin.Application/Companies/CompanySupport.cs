using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Companies;

/// <summary>Meldungen der Maske «Firma».</summary>
public static class CompanyRules
{
    public const string NameRequiredMessage = "Der Name der Firma ist erforderlich.";

    public const string LoginAllowedNeedsAdministratorMessage =
        "«Anmeldung erlaubt» darf nur ein Administrator ändern: ohne diese Markierung kann sich in der Firma niemand mehr anmelden.";
}

internal static class CompanySupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Firma wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError CompanyNotFound(Guid id) => new("Firma", id);

    /// <summary>Nur ein Administrator darf die Anmeldung in der Firma erlauben oder sperren.</summary>
    public static ForbiddenError LoginAllowedNeedsAdministrator()
    {
        var error = new ForbiddenError(CompanyRules.LoginAllowedNeedsAdministratorMessage);
        error.WithMetadata("permission", SystemAdminPermissions.Administrator);
        return error;
    }
}
