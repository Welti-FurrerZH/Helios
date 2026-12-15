using FluentResults;

namespace Helios.Modules.Warehouse.Application.Wms.Items;

/// <summary>
/// Modulinterner Vertrag der Kundenartikel (Entwurf «WMS-Kern» 6.6; Teil 4 B-2, Teil 3 6.1): Suche, Lesen, Speichern,
/// Bilder, Gruppen, Kategorien und Hersteller je Lagerkunde, dazu die Auswahllisten des Geräts. Liest ohne Verfolgung
/// bzw. ändert verfolgte Entitäten und speichert <b>nicht</b>; der Befehl des aufrufenden Teils speichert einmal. Die
/// Rechte prüft der Aufrufer; geprüft wird hier, dass Artikel, Bild, Gruppe, Kategorie und Hersteller zum übergebenen
/// Lagerkunden gehören (Teil 4 WR-P24).
/// </summary>
public interface IWmsItemCatalog
{
    /// <summary>Kundenartikel des Lagerkunden mit Bestand, reserviert und verfügbar (WR-62, Teil 4 WR-P30, WR-P31).</summary>
    Task<WmsItemPage> SearchAsync(
        Guid clientId,
        WmsItemFilter filter,
        int page,
        int pageSize,
        WmsItemSort sort,
        bool descending,
        CancellationToken cancellationToken);

    /// <summary>Ein Kundenartikel; <c>null</c>, wenn er fehlt, gelöscht ist oder einem anderen Lagerkunden gehört.</summary>
    Task<WmsItemView?> GetAsync(Guid clientId, Guid itemId, CancellationToken cancellationToken);

    /// <summary>Legt an (<paramref name="itemId"/> leer) oder ändert (WR-10 bis WR-13); die Bilder bleiben unberührt (WR-P32).</summary>
    Task<Result<Guid>> SaveAsync(Guid clientId, Guid? itemId, uint? expectedVersion, WmsItemInput input, CancellationToken cancellationToken);

    /// <summary>Hängt ein Bild an (WR-16).</summary>
    Task<Result<Guid>> AddPictureAsync(Guid clientId, Guid itemId, WmsPictureUpload picture, CancellationToken cancellationToken);

    /// <summary>Entfernt ein Bild (weich).</summary>
    Task<Result> RemovePictureAsync(Guid clientId, Guid itemId, Guid pictureId, CancellationToken cancellationToken);

    /// <summary>Inhalt eines Bildes; ohne gespeicherte Vorschau liefert <see cref="WmsPictureSize.Preview"/> das Original (B-8).</summary>
    Task<WmsPictureContent?> OpenPictureAsync(Guid clientId, Guid itemId, Guid pictureId, WmsPictureSize size, CancellationToken cancellationToken);

    /// <summary>Gruppen des Lagerkunden, gefiltert nach Nummer oder Name.</summary>
    Task<IReadOnlyList<WmsNamedEntry>> ListGroupsAsync(Guid clientId, string? search, CancellationToken cancellationToken);

    /// <summary>Legt eine Gruppe an oder ändert sie (WR-15).</summary>
    Task<Result<Guid>> SaveGroupAsync(Guid clientId, Guid? groupId, WmsNamedEntryInput input, CancellationToken cancellationToken);

    /// <summary>Kategorien des Lagerkunden, gefiltert nach Nummer oder Name.</summary>
    Task<IReadOnlyList<WmsNamedEntry>> ListCategoriesAsync(Guid clientId, string? search, CancellationToken cancellationToken);

    /// <summary>Legt eine Kategorie an oder ändert sie (WR-15).</summary>
    Task<Result<Guid>> SaveCategoryAsync(Guid clientId, Guid? categoryId, WmsNamedEntryInput input, CancellationToken cancellationToken);

    /// <summary>Hersteller des Lagerkunden, gefiltert nach Firma.</summary>
    Task<IReadOnlyList<WmsManufacturerView>> ListManufacturersAsync(Guid clientId, string? company, CancellationToken cancellationToken);

    /// <summary>Legt einen Hersteller an oder ändert ihn.</summary>
    Task<Result<Guid>> SaveManufacturerAsync(Guid clientId, Guid? manufacturerId, WmsManufacturerInput input, CancellationToken cancellationToken);

    /// <summary>
    /// Gerät: Gruppen des Lagerkunden mit Namen in der Sprache. Heisst im Entwurf <c>ListGroupsAsync(clientId, language)</c>;
    /// umbenannt, weil die gleichnamige Methode von Teil 4 dieselben Parametertypen hat.
    /// </summary>
    Task<IReadOnlyList<WmsGroupOption>> ListGroupOptionsAsync(Guid clientId, string language, CancellationToken cancellationToken);

    /// <summary>Gerät: aktive Kundenartikel einer Gruppe, gesucht in Nummer und Name (höchstens <see cref="WmsItemLimits.MaxDeviceOptions"/>).</summary>
    Task<IReadOnlyList<WmsItemOption>> ListItemsAsync(Guid groupId, string? search, string language, CancellationToken cancellationToken);

    /// <summary>Gerät: aktive Kundenartikel des Lagerkunden mit genau dieser Artikelnummer (WR-11; übernommene Doppel möglich).</summary>
    Task<IReadOnlyList<WmsItemOption>> FindByItemNumberAsync(Guid clientId, string number, string language, CancellationToken cancellationToken);

    /// <summary>Gerät: Karte eines Kundenartikels.</summary>
    Task<WmsItemCard?> GetItemCardAsync(Guid itemId, string language, CancellationToken cancellationToken);

    /// <summary>Gerät: erstes Bild (nach Reihenfolge) als Original.</summary>
    Task<WmsPicture?> OpenFirstPictureAsync(Guid itemId, CancellationToken cancellationToken);
}

/// <summary>Filter der Suche (Teil 4 WR-P30).</summary>
/// <param name="ItemId">Genau dieser Kundenartikel.</param>
/// <param name="Number">Artikelnummer als Anfang.</param>
/// <param name="GroupId">Gruppe.</param>
/// <param name="ManufacturerId">Hersteller.</param>
/// <param name="Search">Teiltext in Artikelnummer, Nummern 1 bis 4 und deutschem Namen (Übersetzungen in <c>jsonb</c> ohne Suche, Abweichung).</param>
/// <param name="OnlyAvailable">Nur Bestand − reserviert &gt; 0.</param>
/// <param name="OnlyReserved">Nur Bestand &gt; 0 und reserviert &gt; 0.</param>
public sealed record WmsItemFilter(
    Guid? ItemId,
    string? Number,
    Guid? GroupId,
    Guid? ManufacturerId,
    string? Search,
    bool OnlyAvailable,
    bool OnlyReserved);

/// <summary>Sortierung der Suche (feste Liste, Teil 4 WR-P31).</summary>
public enum WmsItemSort
{
    /// <summary>Artikelnummer.</summary>
    Number = 1,

    /// <summary>Name (Deutsch).</summary>
    Name = 2,

    /// <summary>Name der Gruppe.</summary>
    Group = 3,

    /// <summary>Verfügbar (Bestand − reserviert).</summary>
    Available = 4,
}

/// <summary>Eine Seite der Suche.</summary>
public sealed record WmsItemPage(IReadOnlyList<WmsItemView> Items, int TotalCount);

/// <summary>Kundenartikel (Teil 4 B-2); <c>QuantityPerBox</c> = <c>QuantityInBox</c>.</summary>
public sealed record WmsItemView(
    Guid Id,
    uint Version,
    string Number,
    string Number1,
    WmsTexts Name,
    WmsTexts Description,
    Guid? GroupId,
    Guid? CategoryId,
    Guid? ManufacturerId,
    decimal Volume,
    decimal Width,
    decimal Length,
    decimal Height,
    decimal Weight,
    string Color,
    string Material,
    string Owner,
    int UnitNumber,
    bool IsFifo,
    bool IsLot,
    bool HasSerialNumbers,
    decimal QuantityPerBox,
    decimal MinQuantity,
    decimal MaxQuantity,
    decimal InStock,
    decimal Reserved,
    decimal Available,
    IReadOnlyList<WmsPictureInfo> Pictures);

/// <summary>
/// Texte je Sprache (Teil 4 B-2: Deutsch, Englisch, Französisch). <paramref name="It"/> ergänzt Italienisch für die Maske
/// (Übersetzungen fr/it/en, Kern 3.4); <c>null</c> = beim Speichern unverändert lassen.
/// </summary>
public sealed record WmsTexts(string De, string En, string Fr, string? It = null);

/// <summary>Bild eines Kundenartikels; <c>HasPreview</c> ist immer <c>false</c> (B-8: keine gespeicherte Vorschau).</summary>
public sealed record WmsPictureInfo(Guid Id, string FileName, string Description, string ContentType, bool HasPreview);

/// <summary>Neues Bild (WR-16).</summary>
public sealed record WmsPictureUpload(string FileName, string ContentType, string Description, byte[] Content);

/// <summary>Inhalt eines Bildes.</summary>
public sealed record WmsPictureContent(string FileName, string ContentType, Stream Content);

/// <summary>Grösse beim Abruf eines Bildes.</summary>
public enum WmsPictureSize
{
    /// <summary>Vorschau (ohne gespeicherte Vorschau das Original, B-8).</summary>
    Preview = 1,

    /// <summary>Original.</summary>
    Original = 2,
}

/// <summary>
/// Eingabe eines Kundenartikels (Teil 4 B-2). Die Felder nach <paramref name="MaxQuantity"/> braucht nur die Maske
/// (Teil 2); <c>null</c> heisst «unverändert», bei einem neuen Artikel die Vorgabe (leer, 0, aktiv). So überschreibt das
/// Portal keine Felder, die es nicht kennt.
/// </summary>
public sealed record WmsItemInput(
    string Number,
    string Number1,
    WmsTexts Name,
    WmsTexts Description,
    Guid? GroupId,
    Guid? CategoryId,
    Guid? ManufacturerId,
    decimal Volume,
    decimal Width,
    decimal Length,
    decimal Height,
    decimal Weight,
    string Color,
    string Material,
    string Owner,
    int UnitNumber,
    bool IsFifo,
    bool IsLot,
    bool HasSerialNumbers,
    decimal QuantityPerBox,
    decimal MinQuantity,
    decimal MaxQuantity,
    string? Number2 = null,
    string? Number3 = null,
    string? Number4 = null,
    decimal? Price = null,
    decimal? QuantityOnPallet = null,
    bool? HasAssetNumber = null,
    bool? IsWarehouseBox = null,
    bool? IsActive = null);

/// <summary>Gruppe oder Kategorie (Teil 4 B-2).</summary>
public sealed record WmsNamedEntry(Guid Id, string Number, int SortOrder, WmsTexts Name);

/// <summary>
/// Eingabe einer Gruppe oder Kategorie (Teil 4 B-2). Die Felder nach <paramref name="Name"/> gelten nur für Gruppen und
/// braucht nur die Maske; <c>null</c> = unverändert, bei einer neuen Gruppe Typ 1 «Kundenartikel», kein Zubehör,
/// bestellbar.
/// </summary>
public sealed record WmsNamedEntryInput(
    string Number,
    int SortOrder,
    WmsTexts Name,
    int? TypeNumber = null,
    bool? IsAccessories = null,
    bool? IsOrderable = null);

/// <summary>Hersteller (Teil 4 B-2); <c>State</c> bleibt leer (Kern 3.4: nicht geführt).</summary>
public sealed record WmsManufacturerView(
    Guid Id,
    string Company,
    string Name,
    string Street,
    string Street2,
    string Zip,
    string City,
    string State,
    Guid? CountryId,
    string Phone,
    string Email,
    string Web);

/// <summary>Eingabe eines Herstellers (Teil 4 B-2); <c>State</c> wird nicht gespeichert, <c>Fax</c> nur von der Maske (<c>null</c> = unverändert).</summary>
public sealed record WmsManufacturerInput(
    string Company,
    string Name,
    string Street,
    string Street2,
    string Zip,
    string City,
    string State,
    Guid? CountryId,
    string Phone,
    string Email,
    string Web,
    string? Fax = null);

/// <summary>Gerät: Gruppe zur Auswahl (Teil 3 6.1).</summary>
public sealed record WmsGroupOption(Guid Id, string Name);

/// <summary>Gerät: Kundenartikel zur Auswahl (Teil 3 6.1); <c>GroupId</c> leer ohne Gruppe.</summary>
public sealed record WmsItemOption(Guid Id, Guid GroupId, string Number, string Name, bool IsSerialItem);

/// <summary>Gerät: Karte eines Kundenartikels (Teil 3 6.1).</summary>
public sealed record WmsItemCard(
    Guid ItemId,
    string Number,
    string Name,
    string ClientName,
    decimal? Width,
    decimal? Length,
    decimal? Height,
    string Color,
    string Material,
    bool HasPicture);

/// <summary>Gerät: Bild (Teil 3 6.1).</summary>
public sealed record WmsPicture(Stream Content, string ContentType);
