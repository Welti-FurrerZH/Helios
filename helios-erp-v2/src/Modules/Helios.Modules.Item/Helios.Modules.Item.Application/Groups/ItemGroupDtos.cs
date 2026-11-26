using Helios.Modules.Item.Domain.Groups;

namespace Helios.Modules.Item.Application.Groups;

/// <summary>Artikelgruppe, wie die Maske «Artikelgruppe» sie zeigt.</summary>
/// <param name="TypeNumber">Nummer des Werts im Typ «Artikelgruppentyp» (Gruppenschlüssel 1078); 0 = kein Typ.</param>
/// <param name="Number">Nummer (Feld «Nr.»); darf leer sein.</param>
/// <param name="Name">Beschreibung.</param>
/// <param name="SortOrder">Reihenfolge in Listen (Feld «Sortierung»).</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record ItemGroupDto(
    Guid Id,
    int TypeNumber,
    string Number,
    string Name,
    int SortOrder,
    bool IsOrderable,
    bool IsAccessories,
    bool IsWarehouseRent,
    uint Version);

/// <summary>Artikelgruppe für die Auswahllisten anderer Masken (Artikel, Preise, Lager).</summary>
/// <param name="TypeNumber">Nummer des Werts im Typ «Artikelgruppentyp» (Gruppenschlüssel 1078); 0 = kein Typ.</param>
public sealed record ItemGroupOptionDto(
    Guid Id,
    int TypeNumber,
    string Number,
    string Name,
    int SortOrder,
    bool IsOrderable,
    bool IsAccessories,
    bool IsWarehouseRent);

internal static class ItemGroupMapping
{
    public static ItemGroupDto ToDto(this ItemGroup group) =>
        new(
            group.Id.Value,
            group.TypeNumber,
            group.Number,
            group.Name,
            group.SortOrder,
            group.IsOrderable,
            group.IsAccessories,
            group.IsWarehouseRent,
            group.Version);

    public static ItemGroupOptionDto ToOption(this ItemGroup group) =>
        new(
            group.Id.Value,
            group.TypeNumber,
            group.Number,
            group.Name,
            group.SortOrder,
            group.IsOrderable,
            group.IsAccessories,
            group.IsWarehouseRent);

    /// <summary>Reihenfolge wie im Altsystem: Sortierung, dann Beschreibung (<c>usp_ITEM_GetItemGroup</c>).</summary>
    public static IOrderedEnumerable<ItemGroup> InListOrder(this IEnumerable<ItemGroup> groups) =>
        groups
            .OrderBy(group => group.SortOrder)
            .ThenBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => group.Number, StringComparer.Ordinal)
            .ThenBy(group => group.Id.Value);
}
