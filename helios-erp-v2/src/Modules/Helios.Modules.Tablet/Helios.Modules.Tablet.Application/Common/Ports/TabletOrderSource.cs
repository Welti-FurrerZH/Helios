using FluentResults;
using Helios.Modules.Tablet.Domain.Returns;

namespace Helios.Modules.Tablet.Application.Common.Ports;

// Port Tablet -> Auftrag, Lesen (Entwurf 6.1, 8.2). Der Adapter im Host ruft die Zulieferungen aus
// Paket X2 (…Order.Application/Integration/Tablet/) und löst Namen gebündelt über gebaute Abfragen auf
// (Kunde, Adresse, Benutzer, Dossier, Bereich, Artikel, Ressourcen). Höchstens 200 Ids je Aufruf der
// Zulieferung; der Adapter teilt grössere Listen auf. Gelöschte Etappen kommen nicht zurück.
// Die Liste «Auf dem Tablet zurückziehen» (XR-41) entfällt nach Reg. C-074; darum gibt es keine
// Abfrage dafür.

/// <summary>Daten einer Etappe für die Auftragsdatei (Zulieferung <c>GetTabletTaskExports</c>).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="OrderNumber">Auftragsnummer (<c>OrderEntry.Number</c>).</param>
/// <param name="TaskNumber">Etappennummer.</param>
/// <param name="TaskStatus">Status der Etappe (XR-01: 25 bis 99).</param>
/// <param name="TransferStatus">Übertragungsstatus (XR-01: 1; XR-03: ab 54 nie mehr).</param>
/// <param name="ShowInScheduling">«In Disposition anzeigen» (XR-01).</param>
/// <param name="AssignmentCount">Zahl der nicht gelöschten Zuteilungen (XR-01: mindestens 1).</param>
/// <param name="IsDossierActive">Dossier aktiv (XR-01); <c>true</c> ohne Dossier.</param>
/// <param name="IsOpportunitySlip">Gelegenheitsschein (Vorsatz «nicht Fix, »).</param>
/// <param name="DateFrom">Datum von (<c>ORDERDATE</c>, Ausführungsdatum).</param>
/// <param name="DateTo">Datum bis; leer bei eintägigen.</param>
/// <param name="DepotTimeFrom">Depot-Zeit von.</param>
/// <param name="DepotTimeTo">Depot-Zeit bis.</param>
/// <param name="CustomerTimeFrom">Kunden-Zeit von (<c>PRINCIPAL_NAME2</c>).</param>
/// <param name="BreakHours">Pause der Etappe (Dauer im Auftragstext).</param>
/// <param name="DepartmentNumber">Nummer des Dispositionsbereichs (<c>COMMISSION_ID</c>); leer ohne.</param>
/// <param name="DossierNumber">Dossier-Nr. so, wie sie im Auftragstext und in <c>PRINCIPAL_NAME2</c> erscheint; leer ohne.</param>
/// <param name="Customer">Auftraggeber (Name, Vorname, Debitor-Nr. der Auftragsadresse).</param>
/// <param name="CaseWorker">Sachbearbeiter (Name, Telefon; Name auch für <c>EXTERNALORDER_ID</c>).</param>
/// <param name="Advisor">Berater.</param>
/// <param name="Contact">Kontakt des Auftrags.</param>
/// <param name="ContactMail">E-Mail des Auftragskontakts (<c>MAIL</c>); leer ohne.</param>
/// <param name="Reference">Bestellnummer des Kunden («Referenz»).</param>
/// <param name="Volume">«Transportgut» (Volumen).</param>
/// <param name="DispoRemarks">Bemerkung der Disposition (<c>PICKUP_NOTES</c>, Annahme).</param>
/// <param name="AuxiliaryMaterial">«Hilfsmaterial» als reiner Text.</param>
/// <param name="Instructions">«Instruktionen» als reiner Text.</param>
/// <param name="HeavyItems">«Schwercolis» als reiner Text.</param>
/// <param name="Assembly">«Montage» als reiner Text.</param>
/// <param name="Packing">«Verpacken» als reiner Text.</param>
/// <param name="VehicleDemand">Bedarf an Fahrzeugen als Text («Fahrzeuge: …»).</param>
/// <param name="StaffDemand">Bedarf an Mitarbeitern als Text («Mitarbeiter: …»).</param>
/// <param name="Addresses">Adressen in der Reihenfolge der Etappe.</param>
/// <param name="Assignments">Nicht gelöschte Zuteilungen.</param>
/// <param name="Positions">Positionen der Etappe.</param>
public sealed record TabletTaskSource(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    int TaskStatus,
    int TransferStatus,
    bool ShowInScheduling,
    int AssignmentCount,
    bool IsDossierActive,
    bool IsOpportunitySlip,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? DepotTimeFrom,
    TimeOnly? DepotTimeTo,
    TimeOnly? CustomerTimeFrom,
    decimal BreakHours,
    int? DepartmentNumber,
    string DossierNumber,
    TabletCustomerSource Customer,
    TabletPersonSource CaseWorker,
    TabletPersonSource Advisor,
    TabletPersonSource Contact,
    string ContactMail,
    string Reference,
    string Volume,
    string DispoRemarks,
    string AuxiliaryMaterial,
    string Instructions,
    string HeavyItems,
    string Assembly,
    string Packing,
    string VehicleDemand,
    string StaffDemand,
    IReadOnlyList<TabletTaskAddressSource> Addresses,
    IReadOnlyList<TabletTaskAssignmentSource> Assignments,
    IReadOnlyList<TabletTaskPositionSource> Positions);

/// <summary>Auftraggeber: Name und Vorname der Auftragsadresse, Debitor-Nr. des Kunden.</summary>
public sealed record TabletCustomerSource(string Name, string FirstName, string CustomerNumber)
{
    /// <summary>Ohne Angaben.</summary>
    public static TabletCustomerSource None { get; } = new(string.Empty, string.Empty, string.Empty);
}

/// <summary>Person mit Name und Telefon (Sachbearbeiter, Berater, Kontakt).</summary>
public sealed record TabletPersonSource(string Name, string Phone)
{
    /// <summary>Ohne Angaben.</summary>
    public static TabletPersonSource None { get; } = new(string.Empty, string.Empty);
}

/// <summary>Adresse der Etappe.</summary>
/// <param name="SortOrder">Reihenfolge.</param>
/// <param name="Kind">0 offen, 1 Laden, 2 Abladen.</param>
/// <param name="CountryCode">ISO-Code des Landes, z. B. «CH»; leer ohne.</param>
public sealed record TabletTaskAddressSource(
    int SortOrder,
    int Kind,
    string Company,
    string Name,
    string FirstName,
    string Street,
    string AddressLine2,
    string Zip,
    string City,
    string CountryCode,
    string Floor,
    string Distance,
    string Remarks,
    string Phone);

/// <summary>Zuteilung der Etappe mit den Angaben der Ressource.</summary>
/// <param name="AssignmentId">Die Zuteilung.</param>
/// <param name="LegacyId">Alter Schlüssel <c>intTaskResourceID</c>; leer bei neuen (XR-15).</param>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="FunctionId">Funktion; leer ohne (XR-05: Personen nur mit Funktion).</param>
/// <param name="FunctionName">Name der Funktion (Deutsch); leer ohne.</param>
/// <param name="FunctionSort">Sortierung der Funktion.</param>
/// <param name="IsLeader">Teamleiter («TL»).</param>
/// <param name="IsScheduled">Disponiert (XR-05).</param>
/// <param name="DepotTimeFrom">Depot-Zeit von der Zuteilung.</param>
/// <param name="DepotTimeTo">Depot-Zeit bis der Zuteilung.</param>
/// <param name="ResourceNumber">Personalnummer, Nummer des Agenturmitarbeiters bzw. Fahrzeugnummer; 0 ohne.</param>
/// <param name="ResourceLegacyId">Alter Schlüssel des Fahrzeugs bzw. Agenturfahrzeugs; leer bei neuen.</param>
/// <param name="ResourceName">«Name, Vorname» bzw. Bezeichnung des Fahrzeugs; Agentur: Name.</param>
/// <param name="IsInternalAgency">Bei Agenturressourcen: intern («Agentur-intern»).</param>
/// <param name="VehicleDescription">Bezeichnung des Fahrzeugs; leer bei Personen.</param>
/// <param name="VehiclePlate">Kontrollschild; leer ohne.</param>
public sealed record TabletTaskAssignmentSource(
    Guid AssignmentId,
    int? LegacyId,
    int ResourceKind,
    Guid ResourceId,
    Guid? FunctionId,
    string FunctionName,
    int FunctionSort,
    bool IsLeader,
    bool IsScheduled,
    TimeOnly? DepotTimeFrom,
    TimeOnly? DepotTimeTo,
    int ResourceNumber,
    int? ResourceLegacyId,
    string ResourceName,
    bool IsInternalAgency,
    string VehicleDescription,
    string VehiclePlate);

/// <summary>Position der Etappe.</summary>
/// <param name="PositionId">Die Position.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="ItemLegacyId">Alter Schlüssel des Artikels; leer bei neuen.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="Text">Artikeltext der Position (reiner Text).</param>
/// <param name="Unit">Einheit als Text.</param>
/// <param name="GroupTypeNumber">Gruppentyp (1 Verkauf, 3 Miete; XR: nur 1 und 3).</param>
/// <param name="IsWarehouseRent">Lagermiete (wird nicht gesendet).</param>
/// <param name="Quantity">Menge.</param>
public sealed record TabletTaskPositionSource(
    Guid PositionId,
    Guid ItemId,
    int? ItemLegacyId,
    string ItemNumber,
    string Text,
    string Unit,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    decimal Quantity);

/// <summary>
/// Liest die Etappen für die Schnittstelle aus dem Modul Auftrag. Ohne Adapter ist die Schnittstelle
/// «nicht verfügbar»; die Dienste tun dann nichts.
/// </summary>
public interface ITabletOrderSource
{
    /// <summary><c>true</c>, wenn ein Adapter angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Etappen nach XR-01 (markiert, ohne Datumsgrenze), Zulieferung <c>ListTabletMarkedTasks</c>.</summary>
    Task<Result<IReadOnlyList<Guid>>> ListMarkedTaskIdsAsync(CancellationToken cancellationToken);

    /// <summary>Daten der Etappen für die Auftragsdatei; unbekannte und gelöschte fehlen.</summary>
    Task<Result<IReadOnlyList<TabletTaskSource>>> GetTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken);

    /// <summary>Etappe zu Auftrags- und Etappennummer im Mandanten (XR-18, XF-17); <c>null</c> ohne genau einen Treffer.</summary>
    Task<Result<TabletTaskState?>> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken);

    /// <summary>Kandidaten für Status 9 (XR-14): Status 1, Datum bis <paramref name="upTo"/>, sonst XR-01.</summary>
    Task<Result<IReadOnlyList<Guid>>> ListAutoCloseTaskIdsAsync(DateOnly upTo, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: Lesen liefert leere Listen bzw. <c>null</c>.</summary>
public sealed class UnavailableTabletOrderSource : ITabletOrderSource
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "tablet_order_source";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<Guid>>> ListMarkedTaskIdsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<Guid>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<TabletTaskSource>>> GetTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletTaskSource>>([]));

    /// <inheritdoc />
    public Task<Result<TabletTaskState?>> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<TabletTaskState?>(null));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<Guid>>> ListAutoCloseTaskIdsAsync(DateOnly upTo, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<Guid>>([]));
}
