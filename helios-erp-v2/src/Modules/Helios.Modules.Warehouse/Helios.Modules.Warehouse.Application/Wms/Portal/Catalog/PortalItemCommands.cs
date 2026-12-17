using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;

// Artikel, Bilder, Gruppen, Kategorien und Hersteller im Portal (Paket WP3; Entwurf «Kundenportal» 4.5, 6.4, 8.4).
// Original: api/Item/EditItem, GetItem, EditItemGroup, GetItemGroup, EditItemCategory, GetItemCategory, EditManufacturer,
// GetManufacturer (IT:29-817). Immer nur der Lagerkunde des angemeldeten Kontos (WR-P23); die Fachregeln gehören Teil 1 (B-2).

/// <summary>
/// Artikelliste des Lagerkunden (WR-P30, WR-P31): nur aktive Kundenartikel wie im Original (<c>usp_WEBAPI_ITEM_GetItem.sql:160</c>),
/// Seiten zu höchstens 200 (Vorgabe 100), Sortierung nur nach <see cref="PortalItemSorts"/> (Vorgabe Artikel-Nr. aufsteigend).
/// </summary>
/// <param name="ItemId">Genau dieser Artikel.</param>
/// <param name="Number">Artikel-Nr. (Anfang, Teil 1).</param>
/// <param name="GroupId">Gruppe.</param>
/// <param name="ManufacturerId">Hersteller.</param>
/// <param name="Search">Teiltext (Nummern und Bezeichnung, Teil 1).</param>
/// <param name="OnlyAvailable">Nur verfügbare (Bestand − reserviert &gt; 0).</param>
/// <param name="OnlyReserved">Nur reservierte (Bestand &gt; 0 und reserviert &gt; 0); geht «verfügbar» vor wie im Original.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Seitengrösse 1 bis 200.</param>
/// <param name="SortBy">Sortierfeld aus <see cref="PortalItemSorts"/>; ohne Angabe die Artikel-Nr.</param>
/// <param name="Descending">Absteigend.</param>
public sealed record PortalItemQuery(
    Guid? ItemId = null,
    string? Number = null,
    Guid? GroupId = null,
    Guid? ManufacturerId = null,
    string? Search = null,
    bool OnlyAvailable = false,
    bool OnlyReserved = false,
    int Page = 1,
    int PageSize = PortalCatalogLimits.DefaultPageSize,
    string? SortBy = null,
    bool Descending = false) : IQuery<PagedResult<PortalItemDto>>;

/// <summary>Ein Artikel mit Bestand, reserviert, verfügbar und Bildern; Preise nur nach WR-P34, sonst <c>null</c>.</summary>
public sealed record PortalItemDto(WmsItemView Item, IReadOnlyList<WmsItemPrice>? Prices);

/// <summary>Ein Artikel des Lagerkunden; fremd, unbekannt oder inaktiv: 404.</summary>
public sealed record GetPortalItem(Guid Id) : IQuery<PortalItemDto>;

/// <summary>
/// Legt einen Artikel an oder ändert ihn (WR-P33): Felder des Originals (<c>API/Models/ItemModel.cs</c>) ohne Bilder und Preise;
/// was das Portal nicht kennt (Nummern 2 bis 4, Preis, Paletten, Anlage-Nr., Lagerbox, aktiv), bleibt unverändert.
/// </summary>
public sealed record SavePortalItem(Guid? Id, uint? Version, WmsItemInput Input) : ICommand<Guid>;

/// <summary>Hängt ein Bild an (WR-P32): nur JPEG oder PNG, an den ersten Bytes erkannt, höchstens <c>MaxUploadMegabytes</c>.</summary>
public sealed record AddPortalItemPicture(Guid ItemId, string FileName, string ContentType, string Description, byte[] Content) : ICommand<Guid>;

/// <summary>Entfernt ein Bild (WR-P32).</summary>
public sealed record RemovePortalItemPicture(Guid ItemId, Guid PictureId) : ICommand;

/// <summary>Inhalt eines Bildes; ohne gespeicherte Vorschau liefert «Vorschau» das Original (Teil 1, B-8).</summary>
public sealed record OpenPortalItemPicture(Guid ItemId, Guid PictureId, WmsPictureSize Size) : IQuery<WmsPictureContent>;

/// <summary>Gruppen des Lagerkunden (WR-P35).</summary>
public sealed record ListPortalItemGroups(string? Search) : IQuery<IReadOnlyList<WmsNamedEntry>>;

/// <summary>Legt eine Gruppe an oder ändert sie (WR-P35); Art, Zubehör und bestellbar bleiben wie in Teil 1 vorgegeben.</summary>
public sealed record SavePortalItemGroup(Guid? Id, WmsNamedEntryInput Input) : ICommand<Guid>;

/// <summary>Kategorien des Lagerkunden (WR-P35).</summary>
public sealed record ListPortalItemCategories(string? Search) : IQuery<IReadOnlyList<WmsNamedEntry>>;

/// <summary>Legt eine Kategorie an oder ändert sie (WR-P35).</summary>
public sealed record SavePortalItemCategory(Guid? Id, WmsNamedEntryInput Input) : ICommand<Guid>;

/// <summary>Hersteller des Lagerkunden (WR-P35); eigene Funktion <c>manufacturers.read</c> (WR-P17).</summary>
public sealed record ListPortalManufacturers(string? Company) : IQuery<IReadOnlyList<WmsManufacturerView>>;

/// <summary>Legt einen Hersteller an oder ändert ihn (WR-P35; die Hersteller pflegt nur das Portal, F-WM-9).</summary>
public sealed record SavePortalManufacturer(Guid? Id, WmsManufacturerInput Input) : ICommand<Guid>;
