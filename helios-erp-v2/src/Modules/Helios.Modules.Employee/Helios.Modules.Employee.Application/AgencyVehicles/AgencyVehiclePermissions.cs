namespace Helios.Modules.Employee.Application.AgencyVehicles;

/// <summary>
/// Berechtigungen der Maske «Agenturfahrzeug» (Altsystem: Context <c>TmpVehicle</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class AgencyVehiclePermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «TmpVehicle» eingetragen sein.</summary>
    public const string Prefix = "employee.agencyvehicles";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
