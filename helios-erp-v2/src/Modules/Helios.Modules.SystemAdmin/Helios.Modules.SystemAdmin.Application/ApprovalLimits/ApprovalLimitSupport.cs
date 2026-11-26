using FluentResults;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.ApprovalLimits;

/// <summary>Meldungen der Maske «Benutzerautorisierung», die Validatoren, Handler und Tests gemeinsam verwenden.</summary>
public static class ApprovalLimitRules
{
    public const string ModuleUnknownMessage = ApprovalLimit.ModuleUnknownMessage;

    public const string UserRequiredMessage = "Der Benutzer ist erforderlich.";

    public const string UserNotAvailableMessage =
        "Der Benutzer ist in dieser Firma nicht (mehr) verfügbar: er ist gelöscht oder der Firma nicht zugeordnet.";

    public const string DepartmentNotFoundMessage = "Den Bereich gibt es in dieser Firma nicht (mehr).";

    public const string AlreadyExistsMessage =
        "Für dieses Modul, diesen Benutzer und diesen Bereich gibt es bereits eine Freigabegrenze.";

    public const string AdministratorRequiredMessage =
        "Freigabegrenzen darf nur ein Administrator anlegen, ändern oder löschen.";

    public const string OwnLimitMessage =
        "Die eigene Freigabegrenze lässt sich nicht anlegen, ändern oder löschen.";
}

internal static class ApprovalLimitSupport
{
    /// <summary>
    /// Prüft die Berechtigung. Ohne Firma der Anfrage gibt es keine Freigabegrenzen zu
    /// verwalten; das gilt wie eine fehlende Berechtigung.
    /// </summary>
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission) && currentUser.TenantId is { IsEmpty: false }
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Prüft, ob der Aufrufer Freigabegrenzen schreiben darf: das Recht der Maske und
    /// zusätzlich das Kennzeichen «Administrator». Das Altsystem prüfte nichts davon.
    /// </summary>
    public static Result EnsureMayWrite(ICurrentUser currentUser, string permission)
    {
        var granted = EnsurePermission(currentUser, permission);
        if (granted.IsFailed)
        {
            return granted;
        }

        if (currentUser.HasPermission(SystemAdminPermissions.Administrator))
        {
            return Result.Ok();
        }

        var error = new ForbiddenError(ApprovalLimitRules.AdministratorRequiredMessage);
        error.WithMetadata("permission", SystemAdminPermissions.Administrator);
        return Result.Fail(error);
    }

    /// <summary>Die Grenze gehört dem angemeldeten Benutzer selbst.</summary>
    public static bool IsOwn(ICurrentUser currentUser, UserId userId) =>
        currentUser.Id is { } own && own == userId;

    /// <summary>Niemand legt seine eigene Grenze an, ändert oder löscht sie: sonst erhöht sie sich jeder mit Änderungsrecht selbst.</summary>
    public static ForbiddenError OwnLimit() => new(ApprovalLimitRules.OwnLimitMessage);

    /// <summary>Für den Benutzer lässt sich eine Grenze anlegen: nicht gelöscht und dieser Firma zugeordnet.</summary>
    public static bool CanReceiveLimit(ApprovalLimitUserRow user) => user.IsMember && !user.IsDeleted;

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Freigabegrenze wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError LimitNotFound(Guid id) => new("Freigabegrenze", id);

    /// <summary>Name des Moduls in der Oberfläche.</summary>
    public static string NameOf(ApprovalModule module) => module switch
    {
        ApprovalModule.Quotation => "Offerte",
        _ => ((int)module).ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
}
