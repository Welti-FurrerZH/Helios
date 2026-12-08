using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Storage;

// Verträge der Maske «Kundenlager» (Entwurf Kundenlager 8.4 «K3»; Routen unter api/v1/warehouse/customer-storage).

/// <summary>
/// Kriterien der Suche «Kundenlager» (Entwurf Kundenlager 5.1, A-KL-10); leere Angaben schränken nicht ein.
/// </summary>
/// <param name="DepartmentId">Bereich des Auftrags; für Nicht-Administratoren setzt der Server den eigenen (A-KL-12).</param>
/// <param name="BranchId">Sparte des Auftrags.</param>
/// <param name="OrderNumberFrom">Auftr.-Nr. von; ohne «bis» genau diese Nummer.</param>
/// <param name="OrderNumberTo">Auftr.-Nr. bis.</param>
/// <param name="TaskDateFrom">«Etappendatum» von (F-KL-18).</param>
/// <param name="TaskDateTo">«Etappendatum» bis.</param>
/// <param name="Title">Auftragstitel (Teilwort).</param>
/// <param name="InvoiceNumberFrom">Re.-Nr. von (P-W4).</param>
/// <param name="InvoiceNumberTo">Re.-Nr. bis.</param>
/// <param name="DossierId">Dossier (ein Auswahlfeld für Nummer und Bezeichnung, A-KL-10).</param>
/// <param name="ResponsibleUserId">Sachbearbeiter des Auftrags.</param>
/// <param name="ExternalUserId">Berater/Vermittler des Auftrags.</param>
/// <param name="Owner">Eigentümer eines Guts der Lagermiete-Zeilen (Teilwort).</param>
/// <param name="GoodNumber">«Objekt-Nr.» = Nr. eines Guts der Lagermiete-Zeilen.</param>
/// <param name="CustomerIds">Kunden (Mehrfachwahl); leer schränkt nicht ein.</param>
public sealed record StorageOrderSearch(
    Guid? DepartmentId,
    Guid? BranchId,
    int? OrderNumberFrom,
    int? OrderNumberTo,
    DateOnly? TaskDateFrom,
    DateOnly? TaskDateTo,
    string? Title,
    long? InvoiceNumberFrom,
    long? InvoiceNumberTo,
    Guid? DossierId,
    Guid? ResponsibleUserId,
    Guid? ExternalUserId,
    string? Owner,
    int? GoodNumber,
    IReadOnlyList<Guid>? CustomerIds);

/// <summary>Suche der Kundenlager-Aufträge (5.1), geblättert; <c>GET orders</c>.</summary>
public sealed record SearchStorageOrders(StorageOrderSearch Criteria, int Page, int PageSize) : IQuery<PagedResult<StorageOrderRowDto>>;

/// <summary>Trefferzeile der Suche; <paramref name="IsDossierInactive"/> kennzeichnet inaktive Dossiers (A-KL-23).</summary>
public sealed record StorageOrderRowDto(
    Guid OrderId,
    int Number,
    DateOnly OrderDate,
    Guid? CustomerId,
    string CustomerName,
    long? DossierNumber,
    bool IsDossierInactive);

/// <summary>Öffnen eines Auftrags (schreibt nie, F-KL-01); <c>GET orders/{orderId}</c>.</summary>
public sealed record GetStorageOrder(Guid OrderId) : IQuery<StorageOrderDto>;

/// <summary>
/// Der geladene Auftrag: Kopf, Lagermiete-Zeilen (Art 2), Güter der Zeilen nach Etiketten-Nr. (<c>XW:494</c>), Anzahl
/// Lagermiete-Positionen ohne Zeile (dann ruft die Oberfläche mit <c>.edit</c> <see cref="OpenStorageAccount"/>) und
/// ob der Benutzer ändern darf.
/// </summary>
public sealed record StorageOrderDto(
    StorageOrderHeaderDto Header,
    IReadOnlyList<StorageRentLineDto> Lines,
    IReadOnlyList<StoredGoodDto> Goods,
    int MissingLineCount,
    bool CanEdit);

/// <summary>Gruppe «Auftrag» der Maske.</summary>
public sealed record StorageOrderHeaderDto(
    Guid OrderId,
    int Number,
    Guid? DossierId,
    long? DossierNumber,
    Guid? CustomerId,
    string CustomerName,
    string Address,
    Guid DepartmentId,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string? ModifiedBy,
    DateTimeOffset? ModifiedAt);

/// <summary>Reiter «Artikel»: eine Lagermiete-Zeile; <paramref name="EnteredOn"/> leer bis zur ersten Buchung (VK-1).</summary>
public sealed record StorageRentLineDto(
    Guid Id,
    string ItemNumber,
    string ItemName,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal Balance,
    DateOnly? EnteredOn,
    bool IsClosed,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string? ModifiedBy,
    DateTimeOffset? ModifiedAt,
    uint Version);

/// <summary>Oberes Journal der Lagermiete-Zeilen, geblättert, nach Valuta absteigend; <c>GET orders/{orderId}/rent-journal</c>.</summary>
public sealed record ListStorageRentJournal(Guid OrderId, int Page, int PageSize) : IQuery<PagedResult<RentJournalRowDto>>;

/// <summary>Zeile des oberen Journals.</summary>
public sealed record RentJournalRowDto(
    Guid Id,
    string ItemNumber,
    string ItemName,
    RentMoveType MoveType,
    decimal Quantity,
    string Text,
    DateOnly ValueDate,
    DateTimeOffset MovedAt);

/// <summary>Reiter «Güter»: ein Gut einer Lagermiete-Zeile des Auftrags.</summary>
public sealed record StoredGoodDto(
    Guid Id,
    int UniqueNumber,
    int? LabelNumber,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal Balance,
    Guid? LocationId,
    string LocationPath,
    decimal NetWeight,
    string Owner,
    string Description,
    string Remarks,
    DateOnly? StoredSince,
    Guid? RentAccountLineId,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string? ModifiedBy,
    DateTimeOffset? ModifiedAt,
    uint Version);

/// <summary>
/// Unteres Journal: alle Buchungen der Güter, die einer Lagermiete-Zeile des Auftrags zugeordnet sind (A-KL-14),
/// geblättert, nach Etiketten-Nr. und Zeitpunkt absteigend; <c>GET orders/{orderId}/goods-journal</c>.
/// </summary>
public sealed record ListStorageGoodsJournal(Guid OrderId, int Page, int PageSize) : IQuery<PagedResult<GoodsJournalRowDto>>;

/// <summary>Zeile des unteren Journals; <paramref name="Movement"/> 1 Einlagerung, 2 Auslagerung, 3 Umlagerung.</summary>
public sealed record GoodsJournalRowDto(
    Guid Id,
    Guid GoodId,
    string GoodDescription,
    int UniqueNumber,
    int? LabelNumber,
    int Movement,
    decimal Quantity,
    string Text,
    string FromPath,
    string ToPath,
    DateOnly ValueDate,
    DateTimeOffset MovedAt,
    int? OrderNumber);

/// <summary>«Auswahl» (R-KL-20): Güter des Kunden des Auftrags, nicht an Lager, mit Menge; <c>GET orders/{orderId}/selectable-goods</c>.</summary>
public sealed record ListSelectableGoods(Guid OrderId, string? Search, int Page, int PageSize) : IQuery<PagedResult<SelectableGoodDto>>;

/// <summary>Zeile der Auswahl.</summary>
public sealed record SelectableGoodDto(
    Guid Id,
    int UniqueNumber,
    int? LabelNumber,
    string Description,
    string Owner,
    decimal Quantity,
    decimal NetWeight,
    uint Version);

/// <summary>Konto eröffnen (R-KL-11, R-KL-12): wiederholbar, legt nur Fehlendes an; <c>POST orders/{orderId}/account</c>.</summary>
public sealed record OpenStorageAccount(Guid OrderId) : ICommand<StorageAccountOpened>;

/// <summary>Das Lagermiete-Konto des Kunden (leer, wenn keines besteht) und die Anzahl neu angelegter Zeilen.</summary>
public sealed record StorageAccountOpened(Guid AccountId, int CreatedLines);

/// <summary>Dialog «Buchung» (Artikel, R-KL-13 bis R-KL-17); <c>POST lines/{lineId}/bookings</c>.</summary>
public sealed record BookRentLine(
    Guid LineId,
    uint ExpectedVersion,
    RentMoveType MoveType,
    decimal Quantity,
    DateOnly ValueDate,
    string? BookingText) : ICommand;

/// <summary>«Konto schliessen» bzw. «Konto öffnen» (R-KL-18); <c>PUT lines/{lineId}/closed</c>.</summary>
public sealed record SetRentLineClosed(Guid LineId, uint ExpectedVersion, bool IsClosed) : ICommand;

/// <summary>
/// «Speichern» der Gütertabelle (R-KL-19 bis R-KL-26): die geänderten und neuen Zeilen mit Lagerort und Nettogewicht,
/// Valuta einmal; alles oder nichts; <c>POST orders/{orderId}/goods/store</c>.
/// </summary>
public sealed record StoreGoods(Guid OrderId, Guid RentAccountLineId, DateOnly ValueDate, IReadOnlyList<GoodPlacement> Goods)
    : ICommand<StoreGoodsResult>;

/// <summary>Eine Zeile der Gütertabelle zum Speichern.</summary>
public sealed record GoodPlacement(Guid GoodId, uint ExpectedVersion, Guid? LocationId, decimal NetWeight);

/// <summary>Anzahl Einlagerungen, Umlagerungen und Zeilen ohne Bewegung.</summary>
public sealed record StoreGoodsResult(int StoredIn, int Relocated, int Unchanged);

/// <summary>Dialog «Buchung» am Gut (R-KL-27, R-KL-28); <c>POST goods/{goodId}/bookings</c>.</summary>
public sealed record BookGood(
    Guid GoodId,
    uint ExpectedVersion,
    GoodsBookingKind Kind,
    decimal Quantity,
    DateOnly ValueDate,
    string? BookingText) : ICommand;

/// <summary>«Teilauslagerung» (R-KL-29); liefert die Anzahl ausgelagerter Güter; <c>POST orders/{orderId}/goods/remove</c>.</summary>
public sealed record RemoveGoods(Guid OrderId, IReadOnlyList<GoodVersion> Goods) : ICommand<int>;

/// <summary>Listen 1 bis 3 der Firma 1 (5.7).</summary>
public enum CustomerStorageListKind
{
    /// <summary>Liste 1 «Inventarliste ohne Lagerort».</summary>
    InventoryWithoutLocation = 1,

    /// <summary>Liste 2 «Inventarliste mit Lagerort».</summary>
    InventoryWithLocation = 2,

    /// <summary>Liste 3 «Kundenlager Lagerjournal und Inventar» (ohne Stichtag).</summary>
    JournalAndInventory = 3,
}

/// <summary>Druck der Listen 1 bis 3 eines Auftrags als PDF; <c>GET orders/{orderId}/print?kind=&amp;cutoff=</c>.</summary>
public sealed record BuildCustomerStorageList(Guid OrderId, CustomerStorageListKind Kind, DateOnly? CutoffDate) : IQuery<CustomerStoragePdf>;

/// <summary>Liste 12 «Kundenlager Lagerliste» (A-KL-24); <c>GET print/occupancy</c>.</summary>
public sealed record BuildStorageOccupancyList(Guid? DepartmentId, Guid? WarehouseId) : IQuery<CustomerStoragePdf>;

/// <summary>Was die Maske anbieten kann (nur Anmeldung); <c>GET capabilities</c>.</summary>
public sealed record GetCustomerStorageCapabilities : IQuery<CustomerStorageCapabilitiesDto>;

/// <summary>
/// Angeschlossene Teile: Aufträge (P-W1; ohne sie ist die Maske nicht benutzbar), Namen (P-W2), Suche über Re.-Nr.
/// (P-W4, sonst ausgeblendet), Drucklayout (P-W5, sonst ohne Briefkopf).
/// </summary>
public sealed record CustomerStorageCapabilitiesDto(bool Orders, bool Names, bool InvoiceSearch, bool PrintLayout);
