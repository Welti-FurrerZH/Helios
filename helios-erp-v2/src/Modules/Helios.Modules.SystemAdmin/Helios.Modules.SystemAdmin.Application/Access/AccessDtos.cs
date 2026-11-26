using Helios.Modules.SystemAdmin.Domain.Identity;

namespace Helios.Modules.SystemAdmin.Application.Access;

/// <summary>Die vier Schalter einer Rolle auf einer Maske.</summary>
/// <param name="ScreenKey">Schlüssel der Maske im Menükatalog, z. B. «Currency».</param>
/// <param name="IsEnabled">«Berechtigt»: die Maske darf geöffnet werden.</param>
/// <param name="IsVisible">«Sichtbar»: der Menüpunkt wird angezeigt.</param>
/// <param name="IsReadOnly">«Nur Lesen»: Neu, Speichern und Löschen sind gesperrt.</param>
/// <param name="CanDelete">«Löschen»: Datensätze dürfen gelöscht werden; wirkt nur ohne «Nur Lesen».</param>
public sealed record AccessEntryDto(string ScreenKey, bool IsEnabled, bool IsVisible, bool IsReadOnly, bool CanDelete)
{
    public AccessRights ToRights() => new(IsEnabled, IsVisible, IsReadOnly, CanDelete);

    public static AccessEntryDto From(string screenKey, AccessRights rights) =>
        new(screenKey, rights.IsEnabled, rights.IsVisible, rights.IsReadOnly, rights.CanDelete);
}

/// <summary>Eine Maske des Menükatalogs mit ihrem Platz im Menü.</summary>
/// <param name="Key">Schlüssel der Maske.</param>
/// <param name="Title">Titel des Menüpunkts.</param>
/// <param name="MenuPath">Untermenüs, die zur Maske führen, z. B. «Stammdaten», «Finanzen».</param>
/// <param name="Path">Ganzer Menüpfad mit Titel, z. B. «Stammdaten › Finanzen › Währung».</param>
/// <param name="RequiresAdministrator">
/// Die Rechte auf dieser Maske darf nur ändern, wer das Kennzeichen «Administrator» trägt.
/// </param>
public sealed record AccessScreenDto(
    string Key,
    string Title,
    IReadOnlyList<string> MenuPath,
    string Path,
    bool RequiresAdministrator);

/// <summary>Eine Rolle mit ihren Rechten auf allen Masken des Katalogs.</summary>
/// <param name="Version">Versionsmarke der Rolle; muss beim Ändern mitgegeben werden.</param>
/// <param name="Entries">
/// Je Maske des Katalogs genau ein Eintrag, in der Reihenfolge von <see cref="AccessMatrixDto.Screens"/>.
/// Hat die Rolle für eine Maske keinen Eintrag, sind alle vier Schalter aus.
/// </param>
public sealed record AccessRoleDto(Guid Id, string Name, uint Version, IReadOnlyList<AccessEntryDto> Entries);

/// <summary>
/// Alles, was die Maske «Zugriffsberechtigung» anzeigt: die Masken in Menüreihenfolge und die
/// Rollen der Firma mit ihren Rechten. Beide Sichten (je Rolle, je Maske) lesen daraus.
/// </summary>
/// <param name="OwnRoleId">
/// Die Rolle, mit der der Aufrufer angemeldet ist. Ihre Rechte darf nur ein Administrator
/// ändern, und der Zugriff auf die Maske «Zugriffsberechtigung» lässt sich ihr nicht entziehen.
/// </param>
public sealed record AccessMatrixDto(
    IReadOnlyList<AccessScreenDto> Screens,
    IReadOnlyList<AccessRoleDto> Roles,
    Guid? OwnRoleId);

internal static class AccessMapping
{
    public static AccessRoleDto ToDto(this Role role, IReadOnlyList<AccessScreenDto> screens)
    {
        // Einmal nachschlagen statt je Maske die Einträge der Rolle zu durchsuchen.
        var rights = new Dictionary<string, AccessRights>(StringComparer.Ordinal);
        foreach (var entry in role.Access)
        {
            rights[entry.ScreenKey] = entry.Rights;
        }

        var entries = new List<AccessEntryDto>(screens.Count);
        foreach (var screen in screens)
        {
            entries.Add(AccessEntryDto.From(screen.Key, rights.GetValueOrDefault(screen.Key, AccessRights.None)));
        }

        return new AccessRoleDto(role.Id.Value, role.Name, role.Version, entries);
    }
}
