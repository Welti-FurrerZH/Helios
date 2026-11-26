using Helios.Modules.Item.Domain.Categories;

namespace Helios.Modules.Item.Application.Categories;

/// <summary>Artikelkategorie.</summary>
/// <param name="Number">Nummer (Feld «Nr.»); darf leer sein.</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record ItemCategoryDto(Guid Id, string Number, string Name, uint Version);

internal static class ItemCategoryMapping
{
    public static ItemCategoryDto ToDto(this ItemCategory category) =>
        new(category.Id.Value, category.Number, category.Name, category.Version);
}
