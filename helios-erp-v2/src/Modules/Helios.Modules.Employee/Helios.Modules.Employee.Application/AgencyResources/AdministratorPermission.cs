using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.AgencyResources;

/// <summary>
/// Das Kennzeichen «Administrator» aus Sicht des Moduls Mitarbeiter. Das Modul verweist nicht auf
/// die Systemverwaltung; die Berechtigung ist dort als <c>SystemAdminPermissions.Administrator</c>
/// mit demselben Text definiert.
/// </summary>
/// <remarks>
/// «Aktiv/Inaktiv» schaltet wie im Altsystem nur der Administrator (Entscheid C-020). Das gilt
/// für die Masken «Funktion», «Fahrzeug», «Agenturmitarbeiter» und «Agenturfahrzeug». Der Server
/// prüft es; die Oberfläche sperrt das Feld für alle anderen.
/// </remarks>
public static class AdministratorPermission
{
    /// <summary>Berechtigung, die das Kennzeichen «Administrator» der Zuordnung zur Firma verleiht.</summary>
    public const string Key = "system.administrator";

    /// <summary>Vorgabewert von «Aktiv» beim Anlegen; er gilt für alle, die es nicht schalten dürfen.</summary>
    public const bool ActiveDefault = true;

    public const string ActiveChangeDeniedMessage =
        "«Aktiv» kann nur ein Administrator ändern. Die übrigen Angaben lassen sich speichern, wenn «Aktiv» unverändert bleibt.";

    public static bool IsAdministrator(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(Key);
    }

    /// <summary>
    /// «Aktiv» beim Anlegen: Der Administrator bestimmt es, für alle anderen gilt der Vorgabewert,
    /// was auch immer die Anfrage nennt.
    /// </summary>
    public static bool ActiveOnCreate(ICurrentUser currentUser, bool requested) =>
        IsAdministrator(currentUser) ? requested : ActiveDefault;

    /// <summary>
    /// Prüft eine Änderung von «Aktiv»: Wer nicht Administrator ist, darf den gespeicherten Wert
    /// nicht ändern. <c>null</c>, wenn die Änderung erlaubt ist oder nichts ändert.
    /// </summary>
    /// <param name="current">Der gespeicherte Wert.</param>
    /// <param name="requested">Der Wert der Anfrage.</param>
    public static ForbiddenError? CheckActiveChange(ICurrentUser currentUser, bool current, bool requested)
    {
        if (current == requested || IsAdministrator(currentUser))
        {
            return null;
        }

        var error = new ForbiddenError(ActiveChangeDeniedMessage);
        error.WithMetadata("permission", Key);
        return error;
    }
}
