using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Replacements;

internal static class ReplacementSupport
{
    public const string UserRequiredMessage = "Der Benutzer ist erforderlich.";

    public const string RepresentedUserRequiredMessage = "Der vertretene Benutzer ist erforderlich.";

    public const string UserNotAvailableMessage =
        "Den Benutzer gibt es in dieser Firma nicht (mehr).";

    public const string RepresentedUserNotAvailableMessage =
        "Der vertretene Benutzer ist in dieser Firma nicht (mehr) verfügbar: er ist gelöscht, gesperrt oder der Firma nicht zugeordnet.";

    public const string AlreadyExistsMessage =
        "Diese Stellvertretung gibt es bereits.";

    /// <summary>
    /// Prüft die Berechtigung. Ohne Firma der Anfrage gibt es keine Stellvertretungen zu
    /// verwalten; das gilt wie eine fehlende Berechtigung.
    /// </summary>
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission) && currentUser.TenantId is { IsEmpty: false }
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Der Benutzer kann in dieser Firma neue Stellvertretungen erhalten: zugeordnet und nicht
    /// gelöscht. Ein gesperrter Benutzer darf vorbereitet werden; er kann sich ohnehin nicht anmelden.
    /// </summary>
    public static bool CanRepresent(ReplacementUserRow user) => user.IsMember && !user.IsDeleted;

    /// <summary>Der Benutzer lässt sich als vertretener Benutzer hinzufügen: zugeordnet, nicht gelöscht, nicht gesperrt.</summary>
    public static bool CanBeRepresented(ReplacementUserRow user) => user.IsMember && !user.IsDeleted && !user.IsLocked;

    /// <summary>Der Benutzer erscheint in der Maske: zugeordnet und nicht gelöscht, oder er vertritt noch jemanden.</summary>
    public static bool IsListed(ReplacementUserRow user) => CanRepresent(user) || user.RepresentedCount > 0;

    /// <summary>
    /// Früherer Benutzer: es gibt ihn noch, er ist dieser Firma aber nicht (mehr) zugeordnet.
    /// Seine bestehenden Stellvertretungen (auch die aus dem Altsystem übernommenen) bleiben
    /// lesbar; neue lassen sich für ihn auf keiner Seite anlegen
    /// (<see cref="CanRepresent"/>, <see cref="CanBeRepresented"/>).
    /// </summary>
    public static bool IsFormerUser(bool isMember, bool isDeleted) => !isMember && !isDeleted;

    public static NotFoundError UserNotFound(Guid id) => new("Benutzer", id);

    public static NotFoundError ReplacementNotFound(Guid id) => new("Stellvertretung", id);
}
