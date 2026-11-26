namespace Helios.Modules.Item.Application.Groups;

/// <summary>
/// Berechtigungen der Maske «Artikelgruppe» (Altsystem: Context <c>ItemGroup</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class ItemGroupPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «ItemGroup» eingetragen sein.</summary>
    public const string Prefix = "item.groups";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
