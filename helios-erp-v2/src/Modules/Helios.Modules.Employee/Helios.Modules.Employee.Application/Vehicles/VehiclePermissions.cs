namespace Helios.Modules.Employee.Application.Vehicles;

/// <summary>
/// Berechtigungen der Maske «Fahrzeug» (Altsystem: Context <c>Vehicle</c>). Sie werden in den
/// Handlern auf dem Server geprüft (im Altsystem setzte nur der Client die Zugriffsliste durch).
/// </summary>
public static class VehiclePermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «Vehicle» eingetragen sein.</summary>
    public const string Prefix = "employee.vehicles";

    public const string View = Prefix + ".view";

    /// <summary>Fahrzeuge anlegen und ändern; Ausfälle erfassen, ändern und löschen.</summary>
    public const string Edit = Prefix + ".edit";

    /// <summary>Fahrzeuge löschen.</summary>
    public const string Delete = Prefix + ".delete";
}
