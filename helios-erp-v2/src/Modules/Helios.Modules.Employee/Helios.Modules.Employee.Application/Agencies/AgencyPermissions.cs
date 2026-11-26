namespace Helios.Modules.Employee.Application.Agencies;

/// <summary>
/// Berechtigungen der Maske «Agentur Kontakt» (Altsystem: Context <c>TmpResourceGroup</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class AgencyPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «TmpResourceGroup» eingetragen sein.</summary>
    public const string Prefix = "employee.agencies";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
