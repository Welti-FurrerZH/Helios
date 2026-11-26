namespace Helios.Modules.Customer.Application.Customers;

/// <summary>
/// Berechtigungen der Maske «Kunde» (Altsystem: Context <c>Customer</c>). Sie werden in den
/// Handlern auf dem Server geprüft (im Altsystem setzte nur der Client die Zugriffsliste durch).
/// </summary>
public static class CustomerPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «Customer» eingetragen sein.</summary>
    public const string Prefix = "customer.customers";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";

    /// <summary>
    /// Kennzeichen «Administrator» der Systemverwaltung (dort <c>SystemAdminPermissions.Administrator</c>).
    /// Das Modul Kunden kennt die Systemverwaltung nicht und führt deshalb den Text selbst. Nur
    /// ein Administrator ändert das Kennzeichen «Aktiv» eines Kunden (Altsystem:
    /// <c>Customer.resolved.xml</c>, Aktion <c>Init</c>, <c>%ISADMINISTRATOR%</c>).
    /// </summary>
    public const string Administrator = "system.administrator";
}
