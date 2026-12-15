using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Common;

/// <summary>Etikettennummern der Seriennummern (WR-25; Umsetzung über <c>WarehouseCounterStore</c>).</summary>
public interface IWmsCounter
{
    /// <summary>
    /// Reserviert <paramref name="count"/> (1 bis 1000) Nummern <c>&lt;Lagerkunde, 8&gt;-&lt;Zähler, 8&gt;</c> lückenlos
    /// unter der Sperre des Zählers; gespeichert mit dem Befehl.
    /// </summary>
    Task<IReadOnlyList<string>> ReserveSerialLabelsAsync(int clientNumber, int count, CancellationToken cancellationToken);
}

/// <summary>Ablage der Dateien des WMS (Bilder, Lieferscheine; 3.5). Speichert nicht: der Befehl speichert.</summary>
public interface IWmsFileStore
{
    /// <summary>Legt eine Datei ab und liefert ihre Id.</summary>
    Task<WmsFileId> PutAsync(byte[] content, string contentType, CancellationToken cancellationToken);

    /// <summary>Inhalt und Art der Datei, sonst <c>null</c>.</summary>
    Task<(byte[] Content, string ContentType)?> GetAsync(WmsFileId id, CancellationToken cancellationToken);
}

/// <summary>
/// Kurzform eines Kundenartikels (für den Katalog-Dekorator, die Buchungen und die vorgeschalteten Schritte von WH).
/// </summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Name">Bezeichnung in der Sprache (sonst Deutsch).</param>
/// <param name="HasSerialNumbers">Mit Seriennummern.</param>
/// <param name="GroupId">WMS-Gruppe.</param>
/// <param name="CategoryId">WMS-Kategorie.</param>
/// <param name="GroupTypeNumber">Typ der WMS-Gruppe (sonst 1).</param>
/// <param name="IsAccessories">Gruppe «Zubehör».</param>
/// <param name="HasAssetNumber">Mit Inventarnummer.</param>
/// <param name="IsWarehouseBox">Lagerbox.</param>
/// <param name="IsActive">Aktiv.</param>
/// <param name="IsDeleted">Gelöscht (der Leser liefert auch gelöschte Kundenartikel, damit alte Namen auflösbar bleiben).</param>
public sealed record WmsItemSummary(
    Guid ItemId,
    Guid ClientId,
    string Number,
    string Name,
    bool HasSerialNumbers,
    Guid? GroupId = null,
    Guid? CategoryId = null,
    int GroupTypeNumber = 1,
    bool IsAccessories = false,
    bool HasAssetNumber = false,
    bool IsWarehouseBox = false,
    bool IsActive = true,
    bool IsDeleted = false);

/// <summary>Liest Kundenartikel (<c>wms_items</c>) nach Id; Artikel des Moduls Artikel fehlen im Ergebnis.</summary>
public interface IWmsItemReader
{
    /// <summary>Die Kundenartikel unter den Ids (höchstens 500 je Aufruf; auch gelöschte, siehe <see cref="WmsItemSummary.IsDeleted"/>).</summary>
    Task<IReadOnlyList<WmsItemSummary>> GetManyAsync(IReadOnlyCollection<Guid> ids, string language, CancellationToken cancellationToken);
}

/// <summary>Aufgelöster Platzcode (WR-33): Fach oder Regelname (<c>wms.location.unknown</c>, <c>wms.location.ambiguous</c>, ...).</summary>
/// <param name="Code">Der Code wie eingegeben (getrimmt).</param>
/// <param name="LocationId">Das Fach, wenn eindeutig aufgelöst.</param>
/// <param name="Rule">Regelname, wenn nicht aufgelöst.</param>
public sealed record WmsBinRef(string Code, StorageLocationId? LocationId, string? Rule)
{
    /// <summary>Eindeutig aufgelöst.</summary>
    public bool IsResolved => LocationId is not null && Rule is null;
}

/// <summary>
/// Löst Platzcodes <c>Lager-Geschoss-Regal-Fach</c> über die Kürzel auf (WR-33), wie das Original ohne Rücksicht auf
/// Gross- und Kleinschreibung.
/// </summary>
public interface IWmsLocationReader
{
    /// <summary>Je Code ein Ergebnis in der Reihenfolge der Eingabe (höchstens 500 Codes je Aufruf).</summary>
    Task<IReadOnlyList<WmsBinRef>> ResolveCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);
}
