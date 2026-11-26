namespace Helios.Modules.Employee.Application.Functions;

/// <summary>
/// Berechtigungen der Maske «Funktion» (Altsystem: Context <c>ResourceFunction</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class ResourceFunctionPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «ResourceFunction» eingetragen sein.</summary>
    public const string Prefix = "employee.functions";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
