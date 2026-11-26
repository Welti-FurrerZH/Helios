namespace Helios.Modules.Employee.Application.Employees;

/// <summary>
/// Berechtigungen der Maske «Mitarbeiter» (Altsystem: Context <c>Employee</c>). Sie werden in den
/// Handlern auf dem Server geprüft (im Altsystem setzte nur der Client die Zugriffsliste durch).
/// </summary>
public static class StaffMemberPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «Employee» eingetragen sein.</summary>
    public const string Prefix = "employee.employees";

    public const string View = Prefix + ".view";

    /// <summary>Mitarbeiter anlegen und ändern; Absenzen erfassen, ändern und löschen.</summary>
    public const string Edit = Prefix + ".edit";

    /// <summary>Mitarbeiter löschen.</summary>
    public const string Delete = Prefix + ".delete";

    /// <summary>
    /// Kennzeichen «Administrator» des angemeldeten Benutzers. Derselbe Text wie
    /// <c>SystemAdminPermissions.Administrator</c> im Modul Systemverwaltung, das dieses Modul nicht
    /// referenzieren darf. Nur Administratoren sehen und ändern die heiklen Angaben (Führungszeugnis,
    /// Lohnart, Feriensaldo, Grund einer Absenz) und ändern «Aktiv» und die Personalnummer.
    /// </summary>
    public const string Administrator = "system.administrator";
}
