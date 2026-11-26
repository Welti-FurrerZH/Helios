using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Notices;

/// <summary>Meldungen der Eingabeprüfung der Maske «Text Dashboard (interne Mitteilungen)».</summary>
public static class NoticeRules
{
    public const string TitleRequiredMessage = "Der Titel ist erforderlich.";

    public const string IssueDateRequiredMessage = "Das Datum ist erforderlich.";
}

internal static class NoticeSupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Mitteilung wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError NoticeNotFound(Guid id) => new("Mitteilung", id);
}
