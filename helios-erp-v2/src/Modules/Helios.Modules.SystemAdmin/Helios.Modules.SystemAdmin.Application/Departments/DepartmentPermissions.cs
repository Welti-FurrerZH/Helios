namespace Helios.Modules.SystemAdmin.Application.Departments;

/// <summary>Berechtigungen der Maske «Bereich» (Menükatalog: Maske «CompanyDepartment»).</summary>
public static class DepartmentPermissions
{
    public const string Prefix = "systemadmin.departments";
    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
