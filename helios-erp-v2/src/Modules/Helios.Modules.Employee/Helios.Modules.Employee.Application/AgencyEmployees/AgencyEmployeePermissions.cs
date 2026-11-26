namespace Helios.Modules.Employee.Application.AgencyEmployees;

/// <summary>
/// Berechtigungen der Maske «Agenturmitarbeiter» (Altsystem: Context <c>TmpEmployee</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class AgencyEmployeePermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «TmpEmployee» eingetragen sein.</summary>
    public const string Prefix = "employee.agencyemployees";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
