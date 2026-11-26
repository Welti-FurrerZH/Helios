namespace Helios.Modules.SystemAdmin.Application.Notices;

/// <summary>
/// Berechtigungen der Maske «Text Dashboard (interne Mitteilungen)». Das Lesen der aktuell
/// gültigen Mitteilungen für die Startseite braucht keine davon: es steht jedem angemeldeten
/// Benutzer offen.
/// </summary>
public static class NoticePermissions
{
    public const string Prefix = "systemadmin.notices";
    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
