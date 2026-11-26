namespace Helios.Modules.Item.Application.Items;

/// <summary>
/// Berechtigungen der Maske «Artikel» (Altsystem: Context <c>Item</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class ItemPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «Item» eingetragen sein.</summary>
    public const string Prefix = "item.items";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
