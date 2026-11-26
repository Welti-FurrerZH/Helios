namespace Helios.Modules.Address.Application.Salutations;

/// <summary>
/// Berechtigungen der Maske «Anrede» (Altsystem: Context <c>AddressSalutation</c>). Sie werden
/// in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client die Zugriffsliste durch).
/// </summary>
public static class SalutationPermissions
{
    /// <summary>Präfix für den Eintrag der Maske im Menükatalog.</summary>
    public const string Prefix = "address.salutations";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
