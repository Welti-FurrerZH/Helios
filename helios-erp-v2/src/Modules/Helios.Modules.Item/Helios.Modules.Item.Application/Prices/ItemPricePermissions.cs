namespace Helios.Modules.Item.Application.Prices;

/// <summary>
/// Berechtigungen der Maske «Artikelpreise» (Altsystem: Context <c>ItemPrice</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class ItemPricePermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «ItemPrice» eingetragen sein.</summary>
    public const string Prefix = "item.prices";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
