namespace Helios.Modules.Item.Application.Categories;

/// <summary>
/// Berechtigungen der Maske «Artikelkategorie» (Altsystem: Context <c>ItemCategory</c>).
/// Sie werden in den Handlern auf dem Server geprüft (im Altsystem setzte nur der Client
/// die Zugriffsliste durch).
/// </summary>
public static class ItemCategoryPermissions
{
    /// <summary>Präfix für den Menükatalog; muss dort zum Schlüssel «ItemCategory» eingetragen sein.</summary>
    public const string Prefix = "item.categories";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
