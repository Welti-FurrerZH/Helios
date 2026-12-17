namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>Eintrag des Funktionskatalogs (Entwurf «Kundenportal» 3.5).</summary>
/// <param name="Key">Schlüssel, z. B. <c>orders.edit</c>; gespeichert in <c>wms_portal_permissions.function</c>.</param>
/// <param name="LegacyMethod">Methode des Originals (<c>xst_WMSContext.strMethod</c>); <c>null</c> für neue Funktionen.</param>
/// <param name="Label">Bezeichnung in der Maske «Zugriffsberechtigung Web».</param>
/// <param name="SortOrder">Reihenfolge in der Maske.</param>
public sealed record PortalFunctionInfo(string Key, string? LegacyMethod, string Label, int SortOrder);

/// <summary>
/// Funktionskatalog des Portals, fest im Code (E-P4, 3.5). Jeder Portalendpunkt mit Funktion prüft genau einen dieser
/// Schlüssel (WR-P14); die 21 Einträge decken die 20 benutzten Methoden des Originals und «Hersteller lesen» (WR-P17).
/// </summary>
public static class PortalFunctions
{
    public const string UsersCreate = "users.create";
    public const string UsersEdit = "users.edit";
    public const string UsersRead = "users.read";
    public const string UsersList = "users.list";
    public const string RolesRead = "roles.read";
    public const string AddressesEdit = "addresses.edit";
    public const string AddressesRead = "addresses.read";
    public const string TypesRead = "types.read";
    public const string ItemsEdit = "items.edit";
    public const string ItemsRead = "items.read";
    public const string ItemGroupsEdit = "itemgroups.edit";
    public const string ItemGroupsRead = "itemgroups.read";
    public const string ItemCategoriesEdit = "itemcategories.edit";
    public const string ItemCategoriesRead = "itemcategories.read";
    public const string ManufacturersEdit = "manufacturers.edit";
    public const string ManufacturersRead = "manufacturers.read";
    public const string PricesCalculate = "prices.calculate";
    public const string OrdersEdit = "orders.edit";
    public const string OrdersRead = "orders.read";
    public const string OrdersDelete = "orders.delete";
    public const string CostCentersRead = "costcenters.read";

    private static readonly Dictionary<string, PortalFunctionInfo> _byKey;
    private static readonly Dictionary<string, PortalFunctionInfo> _byLegacyMethod;

    static PortalFunctions()
    {
        All =
        [
            new(UsersCreate, "Register", "Benutzer anlegen", 10),
            new(UsersEdit, "UpdateUser", "Benutzer ändern", 20),
            new(UsersRead, "GetUser", "Benutzer lesen", 30),
            new(UsersList, "GetUserList", "Benutzerliste", 40),
            new(RolesRead, "GetRole", "Rollen lesen", 50),
            new(AddressesEdit, "EditAddress", "Adresse bearbeiten", 60),
            new(AddressesRead, "GetAddress", "Adressen lesen", 70),
            new(TypesRead, "GetType", "Typen lesen", 80),
            new(ItemsEdit, "EditItem", "Artikel bearbeiten", 90),
            new(ItemsRead, "GetItem", "Artikel lesen", 100),
            new(ItemGroupsEdit, "EditItemGroup", "Artikelgruppe bearbeiten", 110),
            new(ItemGroupsRead, "GetItemGroup", "Artikelgruppen lesen", 120),
            new(ItemCategoriesEdit, "EditItemCategory", "Kategorie bearbeiten", 130),
            new(ItemCategoriesRead, "GetItemCategory", "Kategorien lesen", 140),
            new(ManufacturersEdit, "EditManufacturer", "Hersteller bearbeiten", 150),
            new(ManufacturersRead, null, "Hersteller lesen", 160),
            new(PricesCalculate, "GetItemPrice", "Preis berechnen", 170),
            new(OrdersEdit, "EditOrder", "Auftrag erfassen und ändern", 180),
            new(OrdersRead, "GetOrder", "Aufträge lesen", 190),
            new(OrdersDelete, "DeleteOrder", "Auftrag löschen", 200),
            new(CostCentersRead, "GetCostcenter", "Kostenstellen lesen", 210),
        ];

        _byKey = All.ToDictionary(info => info.Key, StringComparer.Ordinal);
        _byLegacyMethod = All
            .Where(info => info.LegacyMethod is not null)
            .ToDictionary(info => info.LegacyMethod!, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Alle Funktionen in der Reihenfolge der Maske.</summary>
    public static IReadOnlyList<PortalFunctionInfo> All { get; }

    /// <summary>
    /// Schlüssel zur Methode des Originals, ohne Rücksicht auf Gross- und Kleinschreibung (7.3); <c>null</c>: unbekannt
    /// (die Übernahme nennt solche Zeilen im Bericht).
    /// </summary>
    public static string? FromLegacyMethod(string? method)
    {
        var text = (method ?? string.Empty).Trim();
        return text.Length > 0 && _byLegacyMethod.TryGetValue(text, out var info) ? info.Key : null;
    }

    /// <summary><c>true</c>, wenn der Schlüssel im Katalog steht (genau, Kleinschreibung).</summary>
    public static bool IsKnown(string? key) => key is not null && _byKey.ContainsKey(key);

    /// <summary>Der Eintrag zum Schlüssel; <c>null</c>: unbekannt.</summary>
    public static PortalFunctionInfo? Find(string? key) => key is not null && _byKey.TryGetValue(key, out var info) ? info : null;
}
