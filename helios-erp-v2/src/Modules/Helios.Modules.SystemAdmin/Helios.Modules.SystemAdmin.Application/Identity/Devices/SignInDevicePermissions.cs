namespace Helios.Modules.SystemAdmin.Application.Identity.Devices;

/// <summary>
/// Rechte der Maske «Handgeräte» (Bildschirm <c>SignInDevices</c>): «Ansehen» zeigt die Liste,
/// «Ändern» legt Geräte an, ändert sie und erzeugt Einmalcodes, «Löschen» sperrt und entsperrt.
/// </summary>
public static class SignInDevicePermissions
{
    /// <summary>Schlüssel der Maske im Menükatalog.</summary>
    public const string ScreenKey = "SignInDevices";

    public const string Prefix = "systemadmin.devices";
    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
