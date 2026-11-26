namespace Helios.Modules.Finance.Application.Vat;

/// <summary>
/// Berechtigungen der Maske «MwSt.» (Altsystem: Context <c>VAT</c>). Sie werden in den
/// Handlern auf dem Server geprüft (im Altsystem setzte nur der Client die Zugriffsliste durch).
/// </summary>
public static class VatPermissions
{
    /// <summary>Präfix für den Menükatalog (Maskenschlüssel «VAT»).</summary>
    public const string Prefix = "finance.vat";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
