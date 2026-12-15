using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Domain.Wms;

// Repositories des WMS-Kerns (Entwurf «WMS-Kern» 8.3). Get… und Find… liefern verfolgte Aggregate zum Ändern;
// List… liefern Momentaufnahmen ohne Verfolgung. Kein Repository speichert: der Befehl speichert einmal (GP 1.1).
// Jede Abfrage ist begrenzt und läuft über einen Index (3.13); Listen von Ids werden in Abschnitten gelesen.

/// <summary>Lagerkunden mit Sparten (<c>wms_clients</c>, <c>wms_client_branches</c>).</summary>
public interface IWmsClientRepository
{
    /// <summary>Der Lagerkunde mit seinen Sparten (verfolgt); gelöscht oder unbekannt: <c>null</c>.</summary>
    Task<WmsClient?> GetAsync(WmsClientId id, CancellationToken cancellationToken);

    /// <summary>Die Lagerkunden mit Sparten (verfolgt).</summary>
    Task<IReadOnlyList<WmsClient>> GetManyAsync(IReadOnlyCollection<WmsClientId> ids, CancellationToken cancellationToken);

    /// <summary>Der nicht gelöschte Lagerkunde mit dieser Nummer.</summary>
    Task<WmsClient?> FindByNumberAsync(int number, CancellationToken cancellationToken);

    /// <summary>Der Lagerkunde mit diesem Altschlüssel (auch gelöscht).</summary>
    Task<WmsClient?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken);

    /// <summary>Ein anderer nicht gelöschter Lagerkunde trägt die Nummer (WR-01).</summary>
    Task<bool> NumberExistsAsync(int number, WmsClientId? except, CancellationToken cancellationToken);

    /// <summary>Nicht gelöschte Lagerkunden nach Nummer, ohne Verfolgung und ohne Sparten (höchstens <paramref name="take"/>).</summary>
    Task<IReadOnlyList<WmsClient>> ListAsync(bool onlyActive, int take, CancellationToken cancellationToken);

    void Add(WmsClient client);

    void Update(WmsClient client);

    /// <summary>Löscht weich (mit den Sparten).</summary>
    void Remove(WmsClient client);
}

/// <summary>Kundenartikel und Stamm je Lagerkunde (Gruppen, Kategorien, Hersteller, Bilder).</summary>
public interface IWmsItemRepository
{
    Task<WmsItem?> GetAsync(WmsItemId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<WmsItem>> GetManyAsync(IReadOnlyCollection<WmsItemId> ids, CancellationToken cancellationToken);

    /// <summary>Der erste nicht gelöschte Kundenartikel des Lagerkunden mit dieser Nummer (WR-11; Altdaten können doppelt sein).</summary>
    Task<WmsItem?> FindByNumberAsync(WmsClientId clientId, string number, CancellationToken cancellationToken);

    /// <summary>Ein anderer nicht gelöschter Kundenartikel des Lagerkunden trägt die Nummer (WR-11).</summary>
    Task<bool> NumberExistsAsync(WmsClientId clientId, string number, WmsItemId? except, CancellationToken cancellationToken);

    Task<WmsItem?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken);

    /// <summary>Nicht gelöschte Kundenartikel einer Gruppe bzw. Kategorie bestehen (WR-15).</summary>
    Task<bool> AnyInGroupAsync(WmsItemGroupId groupId, CancellationToken cancellationToken);

    Task<bool> AnyInCategoryAsync(WmsItemCategoryId categoryId, CancellationToken cancellationToken);

    void Add(WmsItem item);

    void Update(WmsItem item);

    void Remove(WmsItem item);

    Task<WmsItemGroup?> GetGroupAsync(WmsItemGroupId id, CancellationToken cancellationToken);

    /// <summary>Gruppen des Lagerkunden nach Reihenfolge und Name (ohne Verfolgung).</summary>
    Task<IReadOnlyList<WmsItemGroup>> ListGroupsAsync(WmsClientId clientId, CancellationToken cancellationToken);

    void AddGroup(WmsItemGroup group);

    void RemoveGroup(WmsItemGroup group);

    Task<WmsItemCategory?> GetCategoryAsync(WmsItemCategoryId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<WmsItemCategory>> ListCategoriesAsync(WmsClientId clientId, CancellationToken cancellationToken);

    void AddCategory(WmsItemCategory category);

    void RemoveCategory(WmsItemCategory category);

    Task<WmsManufacturer?> GetManufacturerAsync(WmsManufacturerId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<WmsManufacturer>> ListManufacturersAsync(WmsClientId clientId, CancellationToken cancellationToken);

    void AddManufacturer(WmsManufacturer manufacturer);

    void RemoveManufacturer(WmsManufacturer manufacturer);

    Task<WmsItemPicture?> GetPictureAsync(WmsItemPictureId id, CancellationToken cancellationToken);

    /// <summary>Bilder eines Kundenartikels nach Reihenfolge (ohne Verfolgung, ohne Inhalt).</summary>
    Task<IReadOnlyList<WmsItemPicture>> ListPicturesAsync(WmsItemId itemId, CancellationToken cancellationToken);

    void AddPicture(WmsItemPicture picture);

    void RemovePicture(WmsItemPicture picture);
}

/// <summary>Seriennummern und ihr Journal (<c>serial_numbers</c>, <c>serial_number_journal</c>).</summary>
public interface ISerialNumberRepository
{
    Task<SerialNumber?> GetAsync(SerialNumberId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<SerialNumber>> GetManyAsync(IReadOnlyCollection<SerialNumberId> ids, CancellationToken cancellationToken);

    /// <summary>Nicht gelöschte Seriennummern und Artikelcodes einer Herkunft mit diesen Nummern (verfolgt).</summary>
    Task<IReadOnlyList<SerialNumber>> FindByNumbersAsync(DataOrigin origin, IReadOnlyCollection<string> numbers, CancellationToken cancellationToken);

    /// <summary>Der Artikelcode eines Mengenartikels (WR-24), sonst <c>null</c>.</summary>
    Task<SerialNumber?> FindItemCodeAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>Seriennummern an Lager in diesen Fächern (verfolgt; höchstens <paramref name="take"/>).</summary>
    Task<IReadOnlyList<SerialNumber>> ListAtLocationsAsync(IReadOnlyCollection<StorageLocationId> locationIds, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Journalzeilen auf diesen Zeilen des Mietkontos nach Seriennummer und Zeit (ohne Verfolgung), immer vollständig:
    /// über der Grenze der Umsetzung <see cref="WmsRuleNames.SerialJournalTooLarge"/> statt einer Teilmenge.
    /// </summary>
    Task<IReadOnlyList<SerialJournalEntry>> ListByRentLinesAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken);

    /// <summary>Das Journal einer Seriennummer, neueste zuerst (ohne Verfolgung; höchstens <paramref name="take"/>).</summary>
    Task<IReadOnlyList<SerialJournalEntry>> ListJournalAsync(SerialNumberId id, int take, CancellationToken cancellationToken);

    /// <summary>Es gibt nicht gelöschte Seriennummern des Artikels (WR-13).</summary>
    Task<bool> AnyForItemAsync(Guid itemId, CancellationToken cancellationToken);

    void Add(SerialNumber serialNumber);

    void Update(SerialNumber serialNumber);

    /// <summary>Hängt eine übernommene Journalzeile an (WU); neue Zeilen aus <see cref="SerialNumber.Apply"/> speichert die Seriennummer mit.</summary>
    void AddJournal(SerialJournalEntry entry);
}

/// <summary>Buchungsvorgänge (<c>wms_bookings</c>).</summary>
public interface IWmsBookingRepository
{
    /// <summary>Der Vorgang mit diesem Vorgangsschlüssel (WR-40), sonst <c>null</c>.</summary>
    Task<WmsBooking?> FindAsync(Guid bookingId, CancellationToken cancellationToken);

    void Add(WmsBooking booking);
}

/// <summary>Umlagerungen (<c>wms_relocations</c>).</summary>
public interface IWmsRelocationRepository
{
    /// <summary>Offene Umlagerungen eines Artikels, älteste zuerst (verfolgt; WR-46).</summary>
    Task<IReadOnlyList<WmsRelocation>> ListOpenAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>Die offene Umlagerung einer Seriennummer, sonst <c>null</c>.</summary>
    Task<WmsRelocation?> FindOpenBySerialAsync(SerialNumberId serialNumberId, CancellationToken cancellationToken);

    void Add(WmsRelocation relocation);
}

/// <summary>WMS-Teil der Aufträge (<c>wms_orders</c>, <c>wms_tasks</c>, <c>wms_order_lines</c>), Auftragsarten, Dokumente.</summary>
public interface IWmsOrderRepository
{
    /// <summary>Der Lagerauftrag mit allen Etappen und Zeilen (verfolgt).</summary>
    Task<WmsOrder?> GetAsync(WmsOrderId id, CancellationToken cancellationToken);

    /// <summary>Der Lagerauftrag zum Helios-Auftrag mit allen Etappen und Zeilen (verfolgt).</summary>
    Task<WmsOrder?> GetByOrderAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Der Lagerauftrag zur Helios-Etappe mit allen Etappen und nur den Zeilen dieser Etappe (verfolgt).</summary>
    Task<WmsOrder?> GetByTaskAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Der Lagerauftrag zum Vorgangsschlüssel der Anlage (WR-56), ohne Zeilen.</summary>
    Task<WmsOrder?> FindByRequestAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>Etappen, die der Benutzer gesperrt hat (ohne Verfolgung; WR-52).</summary>
    Task<IReadOnlyList<WmsTask>> ListLockedByAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Etappen mit offener Nachmeldung (<c>TaskStatusSync = 1</c>), älteste zuerst (ohne Verfolgung; WR-61).</summary>
    Task<IReadOnlyList<WmsTask>> ListPendingStatusSyncAsync(int take, CancellationToken cancellationToken);

    void Add(WmsOrder order);

    void Update(WmsOrder order);

    /// <summary>Löscht weich mit den geladenen Etappen und Zeilen (WR-58).</summary>
    void Remove(WmsOrder order);

    /// <summary>Die Auftragsarten nach Nummer (ohne Verfolgung).</summary>
    Task<IReadOnlyList<WmsLineType>> ListLineTypesAsync(CancellationToken cancellationToken);

    Task<WmsLineType?> GetLineTypeAsync(int number, CancellationToken cancellationToken);

    void AddLineType(WmsLineType lineType);

    Task<WmsTaskDocument?> GetDocumentAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Die Dokumente eines Auftrags, neueste zuerst (ohne Verfolgung).</summary>
    Task<IReadOnlyList<WmsTaskDocument>> ListDocumentsAsync(Guid orderId, CancellationToken cancellationToken);

    void AddDocument(WmsTaskDocument document);
}

/// <summary>Preismodelle und Distanzen je Lagerkunde.</summary>
public interface IWmsPriceModelRepository
{
    Task<WmsPriceModel?> GetAsync(WmsPriceModelId id, CancellationToken cancellationToken);

    /// <summary>Das Preismodell des Lagerkunden mit allen Teilen (verfolgt).</summary>
    Task<WmsPriceModel?> GetByClientAsync(WmsClientId clientId, CancellationToken cancellationToken);

    void Add(WmsPriceModel model);

    void Update(WmsPriceModel model);

    Task<WmsPriceDistance?> GetDistanceAsync(WmsPriceDistanceId id, CancellationToken cancellationToken);

    /// <summary>Die Distanzen des Lagerkunden nach «km von» (ohne Verfolgung).</summary>
    Task<IReadOnlyList<WmsPriceDistance>> ListDistancesAsync(WmsClientId clientId, CancellationToken cancellationToken);

    void AddDistance(WmsPriceDistance distance);

    void RemoveDistance(WmsPriceDistance distance);
}

/// <summary>Läufe der Bestandshistorie.</summary>
public interface IWmsHistoryRepository
{
    /// <summary>Der Lauf des Lagerkunden an diesem Tag mit Detailzeilen (verfolgt), sonst <c>null</c>.</summary>
    Task<WmsStockHistoryRun?> FindRunAsync(WmsClientId clientId, DateOnly runDate, CancellationToken cancellationToken);

    /// <summary>Läufe des Lagerkunden im Zeitraum nach Datum, ohne Detailzeilen und ohne Verfolgung (höchstens 366).</summary>
    Task<IReadOnlyList<WmsStockHistoryRun>> ListRunsAsync(WmsClientId clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    void Add(WmsStockHistoryRun run);
}

/// <summary>WMS-Einstellungen der Benutzer.</summary>
public interface IWmsUserSettingRepository
{
    /// <summary>Die Einstellung des Benutzers (verfolgt), sonst <c>null</c>.</summary>
    Task<WmsUserSetting?> FindAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Alle Einstellungen (ohne Verfolgung; höchstens <paramref name="take"/>).</summary>
    Task<IReadOnlyList<WmsUserSetting>> ListAsync(int take, CancellationToken cancellationToken);

    void Add(WmsUserSetting setting);
}

/// <summary>Altschlüssel des WMS (<c>wms_legacy_keys</c>; nur die Übernahme schreibt).</summary>
public interface IWmsLegacyKeyStore
{
    /// <summary>Das Ziel eines Altschlüssels, sonst <c>null</c>.</summary>
    Task<Guid?> FindAsync(string entity, int legacyId, CancellationToken cancellationToken);

    /// <summary>Die Ziele zu den Altschlüsseln (fehlende fehlen im Ergebnis).</summary>
    Task<IReadOnlyDictionary<int, Guid>> GetManyAsync(string entity, IReadOnlyCollection<int> legacyIds, CancellationToken cancellationToken);

    /// <summary>Legt die Zuordnung an oder ändert ihr Ziel (verfolgt; speichert nicht).</summary>
    Task SetAsync(string entity, int legacyId, Guid targetId, CancellationToken cancellationToken);
}
