using System.Collections.Frozen;
using FluentResults;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Access;

/// <summary>Regeln, die die Rechteverwaltung vor Aussperren und vor Selbstbedienung schützen.</summary>
public static class AccessRules
{
    /// <summary>Schlüssel der Maske «Zugriffsberechtigung» selbst.</summary>
    public const string AccessScreenKey = "ContextAccess";

    /// <summary>Name der Regel «Die eigene Rolle behält den Zugriff auf die Maske Zugriffsberechtigung».</summary>
    public const string OwnAccessRequiredRule = "systemadmin.access.own_access_required";

    /// <summary>
    /// Masken, auf denen nur ein Administrator Rechte vergeben darf: «Benutzer», «Rolle»,
    /// «Firmenbenutzer» und «Zugriffsberechtigung».
    /// </summary>
    /// <remarks>
    /// Diese vier Masken bestimmen, wer Benutzer anlegt, wer welcher Rolle angehört und was eine
    /// Rolle darf. Wer einer Rolle dort Rechte gibt, gibt ihr die Verwaltung aller Rechte. Das
    /// Recht, die Maske «Zugriffsberechtigung» zu bearbeiten, soll dafür allein nicht genügen.
    /// Kommt eine Maske hinzu, die über Benutzer oder Rechte bestimmt, gehört sie hierher.
    /// </remarks>
    public static readonly FrozenSet<string> AdministratorOnlyScreens =
        new[] { "User", "Role", "UserCompany", AccessScreenKey }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Ob eine Rolle mit diesen Rechten die Maske «Zugriffsberechtigung» bedienen kann:
    /// berechtigt, im Menü sichtbar und nicht schreibgeschützt.
    /// </summary>
    public static bool KeepsAccessUsable(AccessRights rights) =>
        rights.IsEnabled && rights.IsVisible && !rights.IsReadOnly;
}

internal static class AccessSupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static NotFoundError RoleNotFound(Guid id) => new("Rolle", id);

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Rolle wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static ValidationError UnknownScreen(string screenKey) =>
        new(nameof(UpdateRoleAccess.Entries), $"Die Maske «{screenKey}» gibt es nicht.", screenKey);

    public static ValidationError DuplicateScreen(string screenKey) =>
        new(nameof(UpdateRoleAccess.Entries), $"Die Maske «{screenKey}» ist mehrfach angegeben.", screenKey);

    public static IError OwnRoleNeedsAdministrator() =>
        new ForbiddenError("Die Rechte der eigenen Rolle darf nur ändern, wer das Kennzeichen «Administrator» trägt.")
            .WithMetadata("permission", SystemAdminPermissions.Administrator);

    public static IError ScreenNeedsAdministrator(IEnumerable<string> titles) =>
        new ForbiddenError(
                "Die Rechte auf den Masken der Benutzer- und Rechteverwaltung darf nur ändern, wer das Kennzeichen "
                + $"«Administrator» trägt. Betroffen: {string.Join(", ", titles)}.")
            .WithMetadata("permission", SystemAdminPermissions.Administrator);

    public static IError OwnAccessRequired() =>
        new BusinessRuleError(
                "Der eigenen Rolle lässt sich der Zugriff auf die Maske «Zugriffsberechtigung» nicht entziehen: "
                + "«Berechtigt» und «Sichtbar» müssen gesetzt sein, «Nur Lesen» nicht. "
                + "Sonst könnte am Ende niemand mehr die Rechte verwalten.")
            .WithMetadata(BusinessRuleError.RuleMetadataKey, AccessRules.OwnAccessRequiredRule);
}

/// <summary>Die Masken des Menükatalogs in der Form, in der die Maske «Zugriffsberechtigung» sie zeigt.</summary>
public static class AccessScreens
{
    /// <summary>Trennzeichen zwischen den Stufen eines Menüpfads.</summary>
    public const string PathSeparator = " › ";

    private static readonly Lazy<IReadOnlyList<AccessScreenDto>> LazyDefault = new(() => Build(MenuCatalog.Default));

    /// <summary>Die Masken des ausgelieferten Katalogs.</summary>
    public static IReadOnlyList<AccessScreenDto> Default => LazyDefault.Value;

    /// <summary>
    /// Jede Maske des Katalogs genau einmal, in der Reihenfolge des Menüs. Steht eine Maske
    /// mehrfach im Menü, zählt die erste Stelle; steht sie gar nicht im Menü, folgt sie am
    /// Schluss ohne Menüpfad. So fehlt keine Maske, für die sich Rechte vergeben lassen.
    /// </summary>
    public static IReadOnlyList<AccessScreenDto> Build(MenuCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        var result = new List<AccessScreenDto>(catalog.Screens.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Collect(catalog, catalog.Menu, [], result, seen);

        foreach (var screen in catalog.Screens)
        {
            if (seen.Add(screen.Key))
            {
                result.Add(Create(screen.Key, screen.Title, []));
            }
        }

        return result;
    }

    private static void Collect(
        MenuCatalog catalog,
        IReadOnlyList<MenuNode> nodes,
        IReadOnlyList<string> trail,
        List<AccessScreenDto> result,
        HashSet<string> seen)
    {
        foreach (var node in nodes)
        {
            if (node.IsSeparator)
            {
                continue;
            }

            if (node.ScreenKey is { } screenKey)
            {
                // Nur Masken des Katalogs: für andere Schlüssel gibt es keine Rechte.
                if (catalog.Find(screenKey) is not null && seen.Add(screenKey))
                {
                    result.Add(Create(screenKey, node.Title, trail));
                }

                continue;
            }

            Collect(catalog, node.Children, [.. trail, node.Title], result, seen);
        }
    }

    private static AccessScreenDto Create(string key, string title, IReadOnlyList<string> menuPath) =>
        new(
            key,
            title,
            menuPath,
            menuPath.Count == 0 ? title : string.Join(PathSeparator, menuPath) + PathSeparator + title,
            AccessRules.AdministratorOnlyScreens.Contains(key));
}
