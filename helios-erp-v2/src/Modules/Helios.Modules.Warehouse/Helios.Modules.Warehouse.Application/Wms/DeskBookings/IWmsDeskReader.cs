using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Leser der Handbuchung (ohne Verfolgung; jede Abfrage begrenzt und über einen Index; Umsetzung in
/// <c>…Infrastructure/Wms/DeskBookings/</c>). Liest nur, was die Verträge der anderen Pakete nicht in der nötigen Form
/// liefern: Auswahl der Lagerkunden, Kundenartikel mit Bestand, Kürzel der Orte, Seriennummern je Fach und nach Nummer,
/// Etappen mit offenen Kundenartikel-Zeilen. Rechte und Sichtbereich prüft der Aufrufer.
/// </summary>
public interface IWmsDeskReader
{
    /// <summary>
    /// Aktive, nicht gelöschte Lagerkunden nach Nummer (höchstens <see cref="WmsDeskLimits.MaxClients"/>); mit
    /// <paramref name="visibleClientIds"/> nur diese.
    /// </summary>
    Task<IReadOnlyList<WmsDeskClientDto>> ListClientsAsync(IReadOnlySet<Guid>? visibleClientIds, CancellationToken cancellationToken);

    /// <summary>
    /// Nicht gelöschte Gruppen der Kundenartikel des Lagerkunden nach Reihenfolge, Name und Id, höchstens
    /// <paramref name="max"/> (Index <c>wms_item_groups (tenant_id, client_id)</c>).
    /// </summary>
    Task<IReadOnlyList<WmsDeskGroupDto>> ListGroupsAsync(Guid clientId, int max, CancellationToken cancellationToken);

    /// <summary>
    /// Aktive, nicht gelöschte Kundenartikel des Lagerkunden nach Nummer, gesucht in Nummer, Zusatznummern und Name, mit
    /// Bestand über alle Orte; eine Seite und die Gesamtzahl.
    /// </summary>
    Task<WmsDeskItemPage> ListItemsAsync(
        Guid clientId,
        string? search,
        Guid? groupId,
        int skip,
        int take,
        CancellationToken cancellationToken);

    /// <summary>Ein nicht gelöschter Kundenartikel mit Bestand; <c>null</c>, wenn die Id kein Kundenartikel ist.</summary>
    Task<WmsDeskItemRow?> GetItemAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>
    /// Reserviert je Kundenartikel (WR-62): Σ (Menge − gelieferte Menge, ≥ 0) der Zeilen der Richtung «Auslagern» im
    /// Stand &lt; 25 (höchstens 500 Artikel je Aufruf). Fehlende Artikel haben nichts reserviert.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, decimal>> GetReservedAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>Zahl der Seriennummern des Kundenartikels an Lager (Zustand 1, 2) je Fach.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountSerialsInStockAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>Seriennummern des Kundenartikels an Lager (Zustand 1, 2) im Fach, nach Nummer (höchstens <paramref name="take"/>).</summary>
    Task<IReadOnlyList<WmsDeskSerialRow>> ListSerialsInStockAsync(Guid itemId, Guid locationId, int take, CancellationToken cancellationToken);

    /// <summary>Nicht gelöschte Seriennummern (Art 1) des WMS mit diesen Nummern (höchstens 2'000 je Aufruf).</summary>
    Task<IReadOnlyList<WmsDeskSerialRow>> FindSerialsAsync(IReadOnlyCollection<string> numbers, CancellationToken cancellationToken);

    /// <summary>
    /// Etappen des Lagerkunden mit offenen Kundenartikel-Zeilen der Richtung (Stand &lt; 25) nicht gelöschter
    /// WMS-Aufträge, höchstens <paramref name="max"/> (die jüngsten zuerst angelegten).
    /// </summary>
    Task<IReadOnlyList<WmsDeskTaskRow>> ListOpenTasksAsync(Guid clientId, WmsDirection direction, int max, CancellationToken cancellationToken);
}

/// <summary>Ein Kundenartikel mit Bestand über alle Orte.</summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Name">Bezeichnung (Deutsch).</param>
/// <param name="GroupId">Gruppe.</param>
/// <param name="GroupName">Name der Gruppe; leer ohne.</param>
/// <param name="HasSerialNumbers">Mit Seriennummern.</param>
/// <param name="HasAssetNumber">Mit Asset-Nr.</param>
/// <param name="IsActive">Aktiv.</param>
/// <param name="Stock">Bestand über alle Orte.</param>
public sealed record WmsDeskItemRow(
    Guid ItemId,
    Guid ClientId,
    string Number,
    string Name,
    Guid? GroupId,
    string GroupName,
    bool HasSerialNumbers,
    bool HasAssetNumber,
    bool IsActive,
    decimal Stock);

/// <summary>Eine Seite der Kundenartikel.</summary>
public sealed record WmsDeskItemPage(IReadOnlyList<WmsDeskItemRow> Rows, int TotalCount);

/// <summary>Eine Seriennummer.</summary>
/// <param name="SerialId">Zeile in <c>serial_numbers</c>.</param>
/// <param name="Number">Nummer.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="ItemNumber">Artikelnummer (leer, wenn der Artikel kein Kundenartikel ist).</param>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="State">Zustand.</param>
/// <param name="LocationId">Fach (an Lager).</param>
public sealed record WmsDeskSerialRow(
    Guid SerialId,
    string Number,
    Guid ItemId,
    string ItemNumber,
    Guid? ClientId,
    SerialState State,
    Guid? LocationId);

/// <summary>Eine Etappe mit offenen Kundenartikel-Zeilen.</summary>
/// <param name="TaskId">Helios-Etappe.</param>
/// <param name="OpenLineCount">Offene Kundenartikel-Zeilen der Richtung.</param>
public sealed record WmsDeskTaskRow(Guid TaskId, int OpenLineCount);
