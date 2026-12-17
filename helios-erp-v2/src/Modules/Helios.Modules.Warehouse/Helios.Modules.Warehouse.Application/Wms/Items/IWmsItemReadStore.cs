using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Items;

/// <summary>
/// Lesesicht der Kundenartikel und ihres Stamms (Paket WS): ohne Verfolgung, je Lagerkunde über die Indizes
/// <c>wms_items (tenant_id, client_id, number)</c> und <c>(tenant_id, client_id, group_id)</c>, Bestand und Reservierung
/// in Blöcken (WR-62). Umsetzung <c>W/Infrastructure/Wms/Items/WmsItemReadStore.cs</c>.
/// </summary>
public interface IWmsItemReadStore
{
    /// <summary>Eine Seite der Ids der Kundenartikel nach Filter und Sortierung, mit der Gesamtzahl.</summary>
    Task<WmsItemIdPage> SearchAsync(WmsItemQuery query, int skip, int take, CancellationToken ct);

    /// <summary>Kundenartikel nach Id (nicht gelöscht), in beliebiger Reihenfolge.</summary>
    Task<IReadOnlyList<WmsItem>> ListByIdsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct);

    /// <summary>Bestand und Reservierung je Kundenartikel (WR-62); fehlende = 0.</summary>
    Task<IReadOnlyDictionary<Guid, WmsItemStock>> StockAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct);

    /// <summary>Der Kundenartikel hat Seriennummern (nicht gelöscht) oder Bestand (WR-13).</summary>
    Task<bool> HasSerialsOrStockAsync(Guid itemId, CancellationToken ct);

    /// <summary>Der Kundenartikel hat Bestand (WR-14).</summary>
    Task<bool> HasStockAsync(Guid itemId, CancellationToken ct);

    /// <summary>Der Kundenartikel hat Seriennummern im Zustand 1, 2 oder 7 (WR-14).</summary>
    Task<bool> HasStoredSerialsAsync(Guid itemId, CancellationToken ct);

    /// <summary>Die nicht gelöschten Bilder je Kundenartikel nach Reihenfolge (höchstens <see cref="WmsItemLimits.MaxPictures"/> je Artikel).</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<WmsItemPicture>>> PicturesAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct);

    /// <summary>Ein Bild (nicht gelöscht).</summary>
    Task<WmsItemPicture?> FindPictureAsync(Guid pictureId, CancellationToken ct);

    /// <summary>Gruppen des Lagerkunden nach Reihenfolge und Name, gefiltert nach Nummer oder Name.</summary>
    Task<IReadOnlyList<WmsItemGroup>> ListGroupsAsync(Guid clientId, string? search, int maxRows, CancellationToken ct);

    /// <summary>Kategorien des Lagerkunden nach Name, gefiltert nach Nummer oder Name.</summary>
    Task<IReadOnlyList<WmsItemCategory>> ListCategoriesAsync(Guid clientId, string? search, int maxRows, CancellationToken ct);

    /// <summary>Hersteller des Lagerkunden nach Firma und Name, gefiltert nach Firma.</summary>
    Task<IReadOnlyList<WmsManufacturer>> ListManufacturersAsync(Guid clientId, string? company, int maxRows, CancellationToken ct);

    /// <summary>Gruppen, Kategorien und Hersteller nach Id (für die Namen einer Seite und die Prüfung WR-10).</summary>
    Task<WmsItemMasterDataSet> MasterDataAsync(
        IReadOnlyCollection<Guid> groupIds,
        IReadOnlyCollection<Guid> categoryIds,
        IReadOnlyCollection<Guid> manufacturerIds,
        CancellationToken ct);

    /// <summary>WR-15: eine andere Gruppe des Lagerkunden mit demselben Typ trägt den Namen.</summary>
    Task<bool> GroupNameInUseAsync(Guid clientId, int typeNumber, string name, Guid? exceptGroupId, CancellationToken ct);

    /// <summary>WR-15: eine andere Kategorie des Lagerkunden trägt den Namen.</summary>
    Task<bool> CategoryNameInUseAsync(Guid clientId, string name, Guid? exceptCategoryId, CancellationToken ct);

    /// <summary>Nicht gelöschte Kundenartikel des Lagerkunden verweisen auf die Gruppe, Kategorie bzw. den Hersteller.</summary>
    Task<bool> IsReferencedAsync(Guid clientId, WmsMasterDataKind kind, Guid id, CancellationToken ct);

    /// <summary>Preise des Preismodells des Lagerkunden verweisen auf die Kategorie.</summary>
    Task<bool> CategoryHasPricesAsync(Guid clientId, Guid categoryId, CancellationToken ct);

    /// <summary>Name des Lagerkunden (nicht gelöscht); <c>null</c>, wenn er fehlt.</summary>
    Task<string?> ClientNameAsync(Guid clientId, CancellationToken ct);
}

/// <summary>Art eines Eintrags des Stamms je Lagerkunde.</summary>
public enum WmsMasterDataKind
{
    /// <summary>Gruppe.</summary>
    Group = 1,

    /// <summary>Kategorie.</summary>
    Category = 2,

    /// <summary>Hersteller.</summary>
    Manufacturer = 3,
}

/// <summary>Filter und Sortierung der Suche der Kundenartikel.</summary>
/// <param name="ClientId">Lagerkunde (Pflicht).</param>
/// <param name="ItemId">Genau dieser Artikel.</param>
/// <param name="NumberPrefix">Artikelnummer als Anfang.</param>
/// <param name="Search">Teiltext in Artikelnummer, Nummern 1 bis 4 und Bezeichnung (Deutsch).</param>
/// <param name="GroupId">Gruppe.</param>
/// <param name="CategoryId">Kategorie.</param>
/// <param name="ManufacturerId">Hersteller.</param>
/// <param name="SerialNumber">Seriennummer genau (nur Artikel mit dieser Nummer).</param>
/// <param name="OnlyActive">Nur aktive.</param>
/// <param name="Availability">Filter nach Verfügbarkeit (WR-62, Teil 4 WR-P30).</param>
/// <param name="Sort">Sortierung.</param>
/// <param name="Descending">Absteigend.</param>
/// <param name="OnlySerialItems">
/// Nur Kundenartikel mit Seriennummern (Gerät «Hinzufügen», Teil 3 S4; vor der Grenze der Treffer, Abgleich T3).
/// </param>
public sealed record WmsItemQuery(
    Guid ClientId,
    Guid? ItemId,
    string? NumberPrefix,
    string? Search,
    Guid? GroupId,
    Guid? CategoryId,
    Guid? ManufacturerId,
    string? SerialNumber,
    bool OnlyActive,
    WmsAvailabilityFilter Availability,
    WmsItemSort Sort,
    bool Descending,
    bool OnlySerialItems = false);

/// <summary>Filter nach Verfügbarkeit.</summary>
public enum WmsAvailabilityFilter
{
    /// <summary>Ohne Filter.</summary>
    None = 0,

    /// <summary>Bestand − reserviert &gt; 0.</summary>
    Available = 1,

    /// <summary>Bestand &gt; 0 und reserviert &gt; 0.</summary>
    Reserved = 2,
}

/// <summary>Ids einer Seite in der Reihenfolge der Sortierung und die Gesamtzahl.</summary>
public sealed record WmsItemIdPage(IReadOnlyList<Guid> ItemIds, int TotalCount);

/// <summary>Bestand und Reservierung eines Kundenartikels (WR-62).</summary>
public readonly record struct WmsItemStock(decimal InStock, decimal Reserved)
{
    /// <summary>Verfügbar = Bestand − reserviert.</summary>
    public decimal Available => InStock - Reserved;
}

/// <summary>Gruppen, Kategorien und Hersteller nach Id (nicht gelöscht).</summary>
public sealed record WmsItemMasterDataSet(
    IReadOnlyDictionary<Guid, WmsItemGroup> Groups,
    IReadOnlyDictionary<Guid, WmsItemCategory> Categories,
    IReadOnlyDictionary<Guid, WmsManufacturer> Manufacturers)
{
    /// <summary>Leer.</summary>
    public static WmsItemMasterDataSet Empty { get; } = new(
        new Dictionary<Guid, WmsItemGroup>(),
        new Dictionary<Guid, WmsItemCategory>(),
        new Dictionary<Guid, WmsManufacturer>());
}
