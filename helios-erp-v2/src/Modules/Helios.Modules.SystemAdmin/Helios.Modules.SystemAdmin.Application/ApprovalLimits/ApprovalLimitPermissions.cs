namespace Helios.Modules.SystemAdmin.Application.ApprovalLimits;

/// <summary>
/// Berechtigungen der Maske «Benutzerautorisierung» (Maskenschlüssel <c>UserAuditRole</c>).
/// Die Schreibweise muss mit dem Eintrag in <c>MenuCatalog</c> übereinstimmen.
/// </summary>
/// <remarks>
/// Anlegen, Ändern und Löschen verlangen zusätzlich
/// <see cref="SystemAdminPermissions.Administrator"/>, und niemand ändert seine eigene Grenze.
/// </remarks>
public static class ApprovalLimitPermissions
{
    /// <summary>Schlüssel der Maske im Menükatalog.</summary>
    public const string ScreenKey = "UserAuditRole";

    public const string Prefix = "systemadmin.approvallimits";
    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
