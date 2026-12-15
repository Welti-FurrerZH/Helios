using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Items;

/// <summary>Grenzen der Kundenartikel und ihres Stamms (Paket WS).</summary>
public static class WmsItemLimits
{
    /// <summary>Vorgabe der Seitengrösse der Masken-Liste.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>Vorgabe der Seitengrösse des Portals (Teil 4 WR-P31).</summary>
    public const int DefaultPortalPageSize = 100;

    /// <summary>Höchste Seitengrösse.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchste Seite (schützt vor Überlauf beim Überspringen).</summary>
    public const int MaxPage = 100_000;

    /// <summary>Höchste Länge eines Suchtexts.</summary>
    public const int MaxSearchLength = 200;

    /// <summary>Höchstens so viele Einträge liefern die Listen der Gruppen, Kategorien und Hersteller.</summary>
    public const int MaxMasterDataRows = 2_000;

    /// <summary>Höchstens so viele Artikel liefern die Auswahllisten des Geräts.</summary>
    public const int MaxDeviceOptions = 500;

    /// <summary>Höchstens so viele Bilder je Kundenartikel in der Ansicht.</summary>
    public const int MaxPictures = 100;

    /// <summary>Höchste Länge der Beschreibung eines Bildes.</summary>
    public const int MaxPictureDescriptionLength = 2_000;

    /// <summary>Höchste Länge eines langen Textes (Beschreibung des Artikels).</summary>
    public const int MaxLongTextLength = 20_000;

    /// <summary>Höchstens so viele Ids je Abruf (Blöcke).</summary>
    public const int Chunk = 200;
}

/// <summary>
/// Liste der Kundenartikel eines Lagerkunden (Maske «Kundenartikel») mit Bestand, reserviert und verfügbar (WR-62):
/// Suche in Nummern und Name, Filter Gruppe, Kategorie, Seriennummer (genau), nur aktive; nach Nummer, geblättert.
/// Recht <c>warehouse.wms.items.view</c>.
/// </summary>
public sealed record SearchWmsItems(
    Guid ClientId,
    string? Search,
    Guid? GroupId,
    Guid? CategoryId,
    string? SerialNumber,
    bool OnlyActive,
    int Page,
    int PageSize) : IQuery<PagedResult<WmsItemRowDto>>;

/// <summary>Ein Kundenartikel mit Bildern, Bestand und Reservierung. Recht <c>warehouse.wms.items.view</c>.</summary>
public sealed record GetWmsItem(Guid Id) : IQuery<WmsItemDto>;

/// <summary>
/// Legt einen Kundenartikel an (<paramref name="Id"/> leer) oder ändert ihn (WR-10 bis WR-13). Recht
/// <c>warehouse.wms.items.edit</c>. <paramref name="ClientId"/> ergänzt die Signatur 8.4: ein neuer Artikel braucht
/// den Lagerkunden, und <see cref="WmsItemInput"/> (Teil 4 B-2) führt ihn nicht; beim Ändern muss er stimmen.
/// </summary>
public sealed record SaveWmsItem(Guid ClientId, Guid? Id, uint? ExpectedVersion, WmsItemInput Input) : ICommand<Guid>;

/// <summary>Löscht einen Kundenartikel weich (WR-14). Recht <c>warehouse.wms.items.delete</c>.</summary>
public sealed record DeleteWmsItem(Guid Id, uint ExpectedVersion) : ICommand;

/// <summary>Gruppen des Lagerkunden. Recht <c>warehouse.wms.itemgroups.view</c> oder <c>warehouse.wms.items.view</c>.</summary>
public sealed record ListWmsItemGroups(Guid ClientId) : IQuery<IReadOnlyList<WmsItemGroupDto>>;

/// <summary>Legt eine Gruppe an oder ändert sie (WR-15). Recht <c>warehouse.wms.itemgroups.edit</c>.</summary>
public sealed record SaveWmsItemGroup(Guid ClientId, Guid? Id, WmsNamedEntryInput Input) : ICommand<Guid>;

/// <summary>Löscht eine Gruppe weich, nur ohne Kundenartikel (WR-15). Recht <c>warehouse.wms.itemgroups.delete</c>.</summary>
public sealed record DeleteWmsItemGroup(Guid ClientId, Guid Id) : ICommand;

/// <summary>Kategorien des Lagerkunden. Recht <c>warehouse.wms.itemcategories.view</c> oder <c>warehouse.wms.items.view</c>.</summary>
public sealed record ListWmsItemCategories(Guid ClientId) : IQuery<IReadOnlyList<WmsItemCategoryDto>>;

/// <summary>Legt eine Kategorie an oder ändert sie (WR-15). Recht <c>warehouse.wms.itemcategories.edit</c>.</summary>
public sealed record SaveWmsItemCategory(Guid ClientId, Guid? Id, WmsNamedEntryInput Input) : ICommand<Guid>;

/// <summary>Löscht eine Kategorie weich, nur ohne Kundenartikel und Preise (WR-15). Recht <c>warehouse.wms.itemcategories.delete</c>.</summary>
public sealed record DeleteWmsItemCategory(Guid ClientId, Guid Id) : ICommand;

/// <summary>Hersteller des Lagerkunden. Recht <c>warehouse.wms.manufacturers.view</c> oder <c>warehouse.wms.items.view</c>.</summary>
public sealed record ListWmsManufacturers(Guid ClientId) : IQuery<IReadOnlyList<WmsManufacturerDto>>;

/// <summary>Legt einen Hersteller an oder ändert ihn. Recht <c>warehouse.wms.manufacturers.edit</c>.</summary>
public sealed record SaveWmsManufacturer(Guid ClientId, Guid? Id, WmsManufacturerInput Input) : ICommand<Guid>;

/// <summary>Löscht einen Hersteller weich, nur ohne Kundenartikel. Recht <c>warehouse.wms.manufacturers.delete</c>.</summary>
public sealed record DeleteWmsManufacturer(Guid ClientId, Guid Id) : ICommand;

/// <summary>Hängt ein Bild an einen Kundenartikel (WR-16). Recht <c>warehouse.wms.items.edit</c>.</summary>
public sealed record UploadWmsItemPicture(Guid ItemId, string FileName, string ContentType, string Description, byte[] Content) : ICommand<Guid>;

/// <summary>
/// Inhalt eines Bildes des Kundenartikels. Recht <c>warehouse.wms.items.view</c>. <paramref name="ItemId"/> ergänzt die
/// Signatur 8.4 (Route <c>items/{id}/pictures/{pictureId}/content</c>): ein Bild eines anderen Kundenartikels ist nicht gefunden.
/// </summary>
public sealed record GetWmsItemPictureContent(Guid ItemId, Guid PictureId) : IQuery<WmsFileDto>;

/// <summary>
/// Entfernt ein Bild des Kundenartikels (weich). Recht <c>warehouse.wms.items.edit</c>. <paramref name="ItemId"/> ergänzt
/// die Signatur 8.4 (Route <c>items/{id}/pictures/{pictureId}</c>): ein Bild eines anderen Kundenartikels ist nicht gefunden.
/// </summary>
public sealed record DeleteWmsItemPicture(Guid ItemId, Guid PictureId) : ICommand;

/// <summary>Zeile der Liste der Kundenartikel (WR-62: verfügbar = Bestand − reserviert).</summary>
public sealed record WmsItemRowDto(
    Guid Id,
    uint Version,
    string Number,
    string Name,
    Guid? GroupId,
    string GroupName,
    Guid? CategoryId,
    string CategoryName,
    bool HasSerialNumbers,
    bool IsActive,
    decimal InStock,
    decimal Reserved,
    decimal Available);

/// <summary>
/// Kundenartikel mit allen Feldern (Kern 3.4). <paramref name="SerialFlagLocked"/>: «mit Seriennummern» lässt sich nicht
/// mehr ändern (WR-13).
/// </summary>
public sealed record WmsItemDto(
    Guid Id,
    uint Version,
    Guid ClientId,
    string Number,
    string Number1,
    string Number2,
    string Number3,
    string Number4,
    WmsTexts Name,
    WmsTexts Description,
    Guid? GroupId,
    Guid? CategoryId,
    Guid? ManufacturerId,
    int UnitNumber,
    decimal Price,
    decimal Volume,
    decimal Weight,
    decimal Length,
    decimal Width,
    decimal Height,
    decimal MinQuantity,
    decimal MaxQuantity,
    decimal QuantityInBox,
    decimal QuantityOnPallet,
    string Color,
    string Material,
    string Owner,
    bool IsFifo,
    bool IsLot,
    bool HasAssetNumber,
    bool HasSerialNumbers,
    bool IsWarehouseBox,
    bool IsActive,
    int? LegacyId,
    decimal InStock,
    decimal Reserved,
    decimal Available,
    bool SerialFlagLocked,
    IReadOnlyList<WmsPictureInfo> Pictures);

/// <summary>Gruppe eines Lagerkunden (Kern 3.4).</summary>
public sealed record WmsItemGroupDto(
    Guid Id,
    string Number,
    WmsTexts Name,
    int TypeNumber,
    bool IsAccessories,
    bool IsOrderable,
    int SortOrder);

/// <summary>Kategorie eines Lagerkunden (Kern 3.4).</summary>
public sealed record WmsItemCategoryDto(Guid Id, string Number, WmsTexts Name);

/// <summary>Hersteller eines Lagerkunden (Kern 3.4).</summary>
public sealed record WmsManufacturerDto(
    Guid Id,
    string Company,
    string Name,
    string Street,
    string Street2,
    string Zip,
    string City,
    Guid? CountryId,
    string Phone,
    string Fax,
    string Email,
    string Web);

/// <summary>Inhalt einer Datei.</summary>
public sealed record WmsFileDto(string FileName, string ContentType, byte[] Content);
