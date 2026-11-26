using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Memberships;

/// <summary>Gemeinsame Validierungsregeln der Anwendungsfälle der Maske «Firmenbenutzer».</summary>
public static class MembershipRules
{
    public const string UserRequiredMessage = "Der Benutzer ist erforderlich.";
    public const string RoleRequiredMessage = "Die Rolle ist erforderlich.";

    /// <summary>Druckername in der zulässigen Länge; leer ist erlaubt und bedeutet «Drucker der Firma».</summary>
    public static IRuleBuilderOptions<T, string?> ValidPrinter<T>(this IRuleBuilder<T, string?> rule) =>
        rule.MaximumLength(Membership.PrinterMaxLength)
            .WithMessage($"Der Name des Druckers darf höchstens {Membership.PrinterMaxLength} Zeichen lang sein.");
}

internal static class MembershipSupport
{
    public const string UserAlreadyAssignedMessage =
        "Dieser Benutzer ist der Firma bereits zugeordnet.";

    public const string UserInOtherCompanyMessage =
        "Dieser Benutzer gehört bereits einer anderen Firma an und kann hier nicht zugeordnet werden.";

    public const string UserNotFoundMessage =
        "Den Benutzer gibt es nicht (mehr).";

    public const string RoleNotFoundMessage =
        "Die Rolle gibt es in dieser Firma nicht (mehr).";

    public const string DepartmentNotFoundMessage =
        "Den Bereich gibt es in dieser Firma nicht (mehr).";

    public const string AdministratorFlagMessage =
        "Das Kennzeichen «Administrator» darf nur ein Administrator setzen oder entfernen.";

    public const string AdministratorMembershipMessage =
        "Die Zuordnung eines Administrators darf nur ein Administrator ändern oder löschen.";

    public const string OwnMembershipChangeMessage =
        "Rolle, Bereich und Kennzeichen «Administrator» der eigenen Zuordnung lassen sich nicht ändern.";

    public const string OwnMembershipDeleteMessage =
        "Die eigene Zuordnung lässt sich nicht löschen.";

    /// <summary>
    /// Prüft die Berechtigung. Ohne Firma der Anfrage gibt es keine Zuordnungen zu verwalten;
    /// das gilt wie eine fehlende Berechtigung.
    /// </summary>
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission) && currentUser.TenantId is { IsEmpty: false }
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>Der Aufrufer trägt selbst das Kennzeichen «Administrator».</summary>
    public static bool IsAdministrator(ICurrentUser currentUser) =>
        currentUser.HasPermission(SystemAdminPermissions.Administrator);

    /// <summary>
    /// Der Bereich aus einem Befehl. «Kein Bereich» kommt als <c>null</c> oder als leere Id;
    /// beides bedeutet dasselbe.
    /// </summary>
    public static DepartmentId? ToDepartmentId(Guid? value) =>
        value is { } id && id != Guid.Empty ? DepartmentId.From(id) : null;

    /// <summary>Die Zuordnung gehört dem angemeldeten Benutzer selbst.</summary>
    public static bool IsOwn(ICurrentUser currentUser, UserId userId) =>
        currentUser.Id is { } own && own == userId;

    /// <summary>Fehler mit Meldung und dem Namen der fehlenden Berechtigung «Administrator».</summary>
    public static ForbiddenError AdministratorRequired(string message)
    {
        var error = new ForbiddenError(message);
        error.WithMetadata("permission", SystemAdminPermissions.Administrator);
        return error;
    }

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Zuordnung wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError MembershipNotFound(Guid id) => new("Firmenbenutzer", id);
}
