namespace Helios.Modules.Customer.Application.Groups;

/// <summary>
/// Berechtigungen der Maske «Kundengruppe» (Altsystem: Context <c>CustomerGroup</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class CustomerGroupPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «CustomerGroup» eingetragen sein.</summary>
    public const string Prefix = "customer.groups";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
