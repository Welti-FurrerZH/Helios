using Helios.Modules.Warehouse.Application.Rental.Printing;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Rental.Accounts;

// Verträge der Maske «Mietkonto» (Entwurf Mietkonto 8.5 «M2»; Routen unter api/v1/warehouse/rent-accounts).

/// <summary>Kriterien der Suche (R-20 bis R-23); leere Angaben schränken nicht ein.</summary>
/// <param name="DepartmentId">Bereich; für Nicht-Administratoren setzt der Server den eigenen (R-21).</param>
/// <param name="BranchId">Sparte des Auftrags.</param>
/// <param name="CustomerId">Kunde des Kontos (R-22).</param>
/// <param name="DossierNumber">Dossier-Nr., genau.</param>
/// <param name="OrderNumber">Auftr.-Nr., genau.</param>
/// <param name="ItemId">Artikel, genau.</param>
/// <param name="Balance">Saldo-Status je Position (Pflicht, Vorgabe 1, F-01).</param>
public sealed record RentSearchCriteria(
    Guid? DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    long? DossierNumber,
    int? OrderNumber,
    Guid? ItemId,
    RentBalanceFilter Balance);

/// <summary>Suche nach Mietkonten (R-20 bis R-24): je Konto, Auftrag und Artikel eine Zeile; <c>GET search</c>.</summary>
public sealed record SearchRentAccounts(RentSearchCriteria Criteria, int Page, int PageSize) : IQuery<RentSearchResultDto>
{
    /// <summary>Seitengrösse der Maske (R-24).</summary>
    public const int DefaultPageSize = 50;

    /// <summary>Grösste Seite.</summary>
    public const int MaxPageSize = 200;
}

/// <summary>Trefferzeile der Suche mit den Summen der gefilterten Positionen.</summary>
public sealed record RentSearchRowDto(
    Guid AccountId,
    Guid OrderId,
    int OrderNumber,
    DateOnly OrderDate,
    long? DossierNumber,
    Guid CustomerId,
    int CustomerNumber,
    string CustomerName,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal Balance);

/// <summary>Eine Seite der Treffer und der Saldo aller Treffer (Feld «Saldo» des Dialogs).</summary>
public sealed record RentSearchResultDto(PagedResult<RentSearchRowDto> Rows, decimal TotalBalance);

/// <summary>Eine angehakte Trefferzeile.</summary>
public sealed record RentSelectionKey(Guid AccountId, Guid OrderId, Guid ItemId);

/// <summary>«Ok» des Dialogs: lädt die gewählten Zeilen (höchstens <c>MaxSelection</c>, R-25); <c>POST load</c>.</summary>
public sealed record LoadRentAccounts(IReadOnlyList<RentSelectionKey> Selection) : IQuery<IReadOnlyList<RentAccountViewDto>>;

/// <summary>Ein geladenes Kundenkonto mit Übersicht und Positionen (R-25, R-26).</summary>
public sealed record RentAccountViewDto(
    Guid AccountId,
    Guid CustomerId,
    int CustomerNumber,
    string CustomerName,
    IReadOnlyList<RentOverviewRowDto> Overview,
    IReadOnlyList<RentLineDto> Lines);

/// <summary>Übersicht je Auftrag und Artikel des Kontos.</summary>
public sealed record RentOverviewRowDto(
    Guid OrderId,
    long? DossierNumber,
    int OrderNumber,
    DateOnly OrderDate,
    Guid ItemId,
    string ItemName,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal Balance);

/// <summary>Eine Position des Kontos mit den Aktionen, die der Benutzer auf ihr ausführen darf.</summary>
/// <param name="IsWarehouseRent">Lagermiete: Periode ist der Monat (sonst der Halbmonat, C-078).</param>
/// <param name="FixedPricePerPeriod">«Festpreis je Periode» in CHF (Reg. C-091); <c>null</c> = Menge × Preis.</param>
/// <param name="CanSetFixedPrice">Recht <c>manage</c> und offene Position: Festpreis setzen oder entfernen.</param>
public sealed record RentLineDto(
    Guid Id,
    uint Version,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal Balance,
    DateTimeOffset EnteredAt,
    bool IsClosed,
    RentCloseReason? ClosedReason,
    DateOnly? InvoicedThrough,
    string CreatedBy,
    string? ModifiedBy,
    bool CanClose,
    bool CanOpen,
    bool CanSell,
    bool CanBook,
    bool IsWarehouseRent,
    decimal? FixedPricePerPeriod,
    bool CanSetFixedPrice);

/// <summary>Journal einer Position (R-25, alle Buchungen, F-02); <c>GET lines/{id}/journal</c>.</summary>
public sealed record ListRentJournal(Guid LineId) : IQuery<IReadOnlyList<RentJournalEntryDto>>;

/// <summary>Eine Journalzeile.</summary>
public sealed record RentJournalEntryDto(
    Guid Id,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    RentMoveType MoveType,
    RentEntryKind Kind,
    decimal Quantity,
    string Text,
    DateOnly ValueDate,
    DateTimeOffset MovedAt,
    string CreatedBy);

/// <summary>«Buchung» (Dialog «Güter», R-07 bis R-10); <c>POST lines/{id}/bookings</c>.</summary>
public sealed record BookRentMovement(Guid LineId, uint ExpectedVersion, RentMoveType MoveType, decimal Quantity, DateOnly ValueDate, string? Text) : ICommand;

/// <summary>«Konto schliessen» (R-11, R-13); <c>POST lines/{id}/close</c>.</summary>
public sealed record CloseRentLine(Guid LineId, uint ExpectedVersion) : ICommand;

/// <summary>«Konto öffnen» (R-12, R-13); <c>POST lines/{id}/open</c>.</summary>
public sealed record ReopenRentLine(Guid LineId, uint ExpectedVersion) : ICommand;

/// <summary>
/// «Festpreis je Periode» setzen oder mit <c>null</c> entfernen (Reg. C-091); <c>PUT lines/{id}/fixed-price</c>.
/// </summary>
/// <param name="FixedPricePerPeriod">CHF je Periode (Lagermiete Monat = 1, Mietartikel Halbmonat = 0.5); <c>null</c> = entfernen.</param>
public sealed record SetRentLineFixedPrice(Guid LineId, uint ExpectedVersion, decimal? FixedPricePerPeriod) : ICommand;

/// <summary>«Offener Saldo Verkauf» (R-14 bis R-19); liefert die Id der Verkaufsposition; <c>POST lines/{id}/sale</c>.</summary>
public sealed record SellRentBalance(Guid LineId, uint ExpectedVersion) : ICommand<Guid>;

/// <summary>«Drucken» der geladenen Auswahl (R-70 bis R-73); <c>POST print</c>.</summary>
/// <param name="Selection">Die geladenen Zeilen (höchstens <c>MaxSelection</c>).</param>
/// <param name="ShowSerialNumbers">«Mit Seriennummern» (R-72); wirkt nur, wenn das Lager Seriennummern führt.</param>
public sealed record GetRentAccountPdf(IReadOnlyList<RentSelectionKey> Selection, bool ShowSerialNumbers) : IQuery<RentalPdf>;

/// <summary>Was die Maske anbieten kann; <c>GET capabilities</c>.</summary>
public sealed record GetRentalCapabilities : IQuery<RentalCapabilitiesDto>;

/// <summary>Angeschlossene Teile, Rechte und Vorgabe des Bereichs.</summary>
/// <param name="Orders">Auftrag angeschlossen (Verkauf, R-16).</param>
/// <param name="Items">Artikelstamm angeschlossen (Nummern und Texte).</param>
/// <param name="Customers">Kundennamen angeschlossen.</param>
/// <param name="Dossiers">Dossiers angeschlossen.</param>
/// <param name="Invoices">Rechnung angeschlossen («fakturiert bis»).</param>
/// <param name="SerialNumbers">Seriennummern im Lager (R-72).</param>
/// <param name="CanEdit">Recht <c>warehouse.rentaccounts.edit</c> (Verkauf).</param>
/// <param name="CanManage">Recht <c>warehouse.rentaccounts.manage</c> (Buchung, schliessen, öffnen, Festpreis je Periode).</param>
/// <param name="IsAdministrator">Bereich der Suche frei wählbar.</param>
/// <param name="DefaultDepartmentId">Bereich des Benutzers (Vorgabe der Suche).</param>
/// <param name="MaxSelection">Höchstens so viele Zeilen laden «Ok» und der Druck (Einstellung <c>MaxSelection</c>, R-25).</param>
public sealed record RentalCapabilitiesDto(
    bool Orders,
    bool Items,
    bool Customers,
    bool Dossiers,
    bool Invoices,
    bool SerialNumbers,
    bool CanEdit,
    bool CanManage,
    bool IsAdministrator,
    Guid? DefaultDepartmentId,
    int MaxSelection);
