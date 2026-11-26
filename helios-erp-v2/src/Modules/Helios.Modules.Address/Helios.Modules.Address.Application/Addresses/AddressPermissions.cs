namespace Helios.Modules.Address.Application.Addresses;

/// <summary>
/// Berechtigungen der Maske «Adresse» (Altsystem: Context <c>Address</c>). Sie werden in den
/// Handlern auf dem Server geprüft.
/// </summary>
public static class AddressPermissions
{
    /// <summary>Präfix für den Eintrag der Maske im Menükatalog.</summary>
    public const string Prefix = "address.addresses";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";

    /// <summary>
    /// Kennzeichen «Administrator» der Systemverwaltung (dort <c>SystemAdminPermissions.Administrator</c>).
    /// Das Modul Adressen kennt die Systemverwaltung nicht und führt deshalb den Text selbst. Nur
    /// ein Administrator ändert das Kennzeichen «Aktiv» einer Adresse und einer Kontaktperson
    /// (Altsystem: <c>Address.resolved.xml</c>, Aktion <c>Init</c>, <c>%ISADMINISTRATOR%</c> für
    /// <c>grdAddress.chxIsActive</c> und <c>grdContact.chxIsActive</c>).
    /// </summary>
    public const string Administrator = "system.administrator";
}
