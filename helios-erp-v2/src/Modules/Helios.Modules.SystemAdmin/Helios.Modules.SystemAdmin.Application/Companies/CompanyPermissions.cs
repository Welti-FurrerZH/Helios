namespace Helios.Modules.SystemAdmin.Application.Companies;

/// <summary>
/// Berechtigungen der Maske «Firma». Eine Berechtigung zum Löschen gibt es nicht: die Maske
/// zeigt nur die eigene Firma, und eine Firma wird hier weder angelegt noch gelöscht.
/// </summary>
public static class CompanyPermissions
{
    public const string Prefix = "systemadmin.companies";
    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
}
