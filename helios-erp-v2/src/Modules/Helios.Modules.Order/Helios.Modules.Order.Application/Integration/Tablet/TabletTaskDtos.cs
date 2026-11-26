namespace Helios.Modules.Order.Application.Integration.Tablet;

/// <summary>Eine Lade- oder Abladeadresse der Etappe für Hindatei und Auftragstext (Entwurf XOR 2.4, 4.5).</summary>
/// <param name="SortOrder">Reihenfolge in der Etappe.</param>
/// <param name="Kind">Art: 0 offen, 1 Laden, 2 Abladen.</param>
public sealed record TabletTaskAddressDto(
    int SortOrder,
    int Kind,
    string Company,
    string Name,
    string FirstName,
    string Street,
    string AddressLine2,
    string Zip,
    string City,
    Guid? CountryId,
    string Floor,
    string Distance,
    string Elevator,
    string Remarks,
    string Phone1,
    string Phone2,
    string Mobile);

/// <summary>Eine nicht gelöschte Zuteilung der Etappe (Entwurf XOR 2.4 «POSITION» Art 2 und 3, XR-04, XR-05).</summary>
/// <param name="AssignmentId">Die Zuteilung.</param>
/// <param name="LegacyId">Alter Schlüssel (<c>intTaskResourceID</c>) für <c>ITEM_ID</c>; leer bei neuen Zuteilungen.</param>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="ResourceId">Die Ressource (Modul Mitarbeiter).</param>
/// <param name="FunctionId">Funktion bzw. Fahrzeugtyp der Zuteilung.</param>
/// <param name="IsLeader">«TL»: Teamleiter.</param>
/// <param name="IsScheduled">Disponiert (Stand ab 1).</param>
/// <param name="IsWish">Wunsch-Zuteilung.</param>
public sealed record TabletAssignmentDto(
    Guid AssignmentId,
    int? LegacyId,
    int ResourceKind,
    Guid ResourceId,
    Guid? FunctionId,
    bool IsLeader,
    bool IsScheduled,
    bool IsWish,
    DateOnly DateFrom,
    DateOnly DateTo,
    TimeOnly? DepotTimeFrom,
    TimeOnly? DepotTimeTo,
    TimeOnly? CustomerTimeFrom,
    TimeOnly? CustomerTimeTo);

/// <summary>Eine nicht gelöschte Position der Etappe (Artikelzeilen der Hindatei und Bedarf im Auftragstext).</summary>
/// <param name="PositionId">Die Position.</param>
/// <param name="LegacyId">Alter Schlüssel der Position (<c>intOrderDID</c>).</param>
/// <param name="ItemId">Der Artikel (Modul Artikel).</param>
/// <param name="ItemNumber">Artikelnummer (Momentaufnahme).</param>
/// <param name="ItemName">Bezeichnung (Momentaufnahme in der Sprache des Auftrags).</param>
/// <param name="UnitNumber">Mengeneinheit (Typ 1072).</param>
/// <param name="GroupTypeNumber">Art der Artikelgruppe: 1 Verkauf, 2 Dienstleistung, 3 Miete …</param>
/// <param name="IsWarehouseRent">Lagermiete.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="Factor">Stunden bzw. Periode.</param>
/// <param name="DeliveredQuantity">Liefermenge.</param>
public sealed record TabletPositionDto(
    Guid PositionId,
    int? LegacyId,
    int Sequence,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    int UnitNumber,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    decimal Quantity,
    decimal Factor,
    decimal DeliveredQuantity);

/// <summary>
/// Alles, was die Hindatei einer Etappe braucht (Entwurf XOR 6.2, <c>GetTabletTaskExports</c>): Nummern,
/// die Angaben aus XR-01 einzeln (damit der Aufrufer den Grund nennen kann), Daten, Zeiten, Texte,
/// Adressen, Zuteilungen und Positionen, dazu die Ids der Dinge anderer Module (Kunde, Adressen,
/// Dossier, Benutzer, Bereiche), deren Namen der Aufrufer gebündelt über deren Abfragen holt.
/// </summary>
public sealed record TabletTaskExportDto
{
    public required Guid TaskId { get; init; }
    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required int TaskNumber { get; init; }
    public int? TaskLegacyId { get; init; }

    /// <summary>Status des Auftrags.</summary>
    public required int OrderStatus { get; init; }

    /// <summary>Status der Etappe; XR-01 verlangt 25 bis 99.</summary>
    public required int TaskStatus { get; init; }

    /// <summary>Übertragungsstatus (0, 1 «T», 5 «P», 9 «G», 54 «F»).</summary>
    public required int TransferStatus { get; init; }

    /// <summary>«In Disposition anzeigen» (XR-01).</summary>
    public required bool ShowInScheduling { get; init; }

    /// <summary>Gelegenheitsschein («nicht Fix, » vor dem Auftraggeber).</summary>
    public required bool IsOpportunitySlip { get; init; }

    public required bool IsOption { get; init; }

    /// <summary>XR-01: Status der Etappe 25 bis 99.</summary>
    public bool HasSendableStatus => TaskStatus is >= TabletTaskRules.MinSendableStatus and <= TabletTaskRules.MaxSendableStatus;

    /// <summary>XR-01: mindestens eine nicht gelöschte Zuteilung.</summary>
    public bool HasAssignments => Assignments.Count > 0;

    public required string TaskName { get; init; }
    public required DateOnly DateFrom { get; init; }
    public DateOnly? DateTo { get; init; }
    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>Pause der Etappe in Stunden («Dauer ca.» = Depot-Fenster minus Pause).</summary>
    public required decimal BreakHours { get; init; }

    /// <summary>Text «Datum/Zeit» der Etappe.</summary>
    public required string DateTimeText { get; init; }

    public required string Description { get; init; }

    /// <summary>«Transportgut».</summary>
    public required string Freight { get; init; }

    /// <summary>Volumen der Etappe.</summary>
    public required string Volume { get; init; }

    /// <summary>Dispositionstext.</summary>
    public required string DispoRemarks { get; init; }

    /// <summary>«Schwercolis».</summary>
    public required string HeavyItems { get; init; }

    /// <summary>«Hilfsmaterial».</summary>
    public required string AuxiliaryMaterial { get; init; }

    /// <summary>«Montage».</summary>
    public required string Assembly { get; init; }

    /// <summary>«Verpacken».</summary>
    public required string Packing { get; init; }

    /// <summary>«Instruktionen».</summary>
    public required string Instructions { get; init; }

    /// <summary>Dispositionsbereich der Etappe (<c>COMMISSION_ID</c>; Nummer über den Bereich).</summary>
    public Guid? SchedulingDepartmentId { get; init; }

    public required string OrderTitle { get; init; }
    public required string OrderLanguage { get; init; }

    /// <summary>Bereich des Auftrags.</summary>
    public required Guid DepartmentId { get; init; }

    /// <summary>Dossier (XR-01 verlangt ein aktives; prüft der Aufrufer über das Modul Dossier).</summary>
    public Guid? DossierId { get; init; }

    public Guid? CustomerId { get; init; }

    /// <summary>Adresse des Auftrags (Auftraggeber, <c>intAddrID</c>).</summary>
    public Guid? CustomerAddressId { get; init; }

    /// <summary>Rechnungsadresse.</summary>
    public Guid? AccountAddressId { get; init; }

    /// <summary>«Kopie von»: Kunde des Auftrags des auftraggebenden Bereichs (Debitor-Nr. im Auftraggeber).</summary>
    public Guid? SourceOrderCustomerId { get; init; }

    /// <summary>Sachbearbeiter.</summary>
    public Guid? ResponsibleUserId { get; init; }

    /// <summary>Berater.</summary>
    public Guid? ExternalUserId { get; init; }

    /// <summary>Referenz des Kunden.</summary>
    public required string CustomerReference { get; init; }

    /// <summary>Kontaktperson 1 und ihr Telefon.</summary>
    public required string Contact { get; init; }

    public required string ContactPhone { get; init; }
    public required string ContactMobile { get; init; }

    /// <summary>E-Mail des Auftragskontakts (<c>MAIL</c>, Annahme des Entwurfs).</summary>
    public required string ContactEmail { get; init; }

    /// <summary>Volumen des Auftrags.</summary>
    public required string OrderVolume { get; init; }

    /// <summary>Adressen nach Reihenfolge.</summary>
    public required IReadOnlyList<TabletTaskAddressDto> Addresses { get; init; }

    /// <summary>Nicht gelöschte Zuteilungen in der Reihenfolge der Erfassung (Datum, Id).</summary>
    public required IReadOnlyList<TabletAssignmentDto> Assignments { get; init; }

    /// <summary>Nicht gelöschte Positionen in der Reihenfolge der Erfassung.</summary>
    public required IReadOnlyList<TabletPositionDto> Positions { get; init; }
}

/// <summary>Zuteilung der Etappe für die Verbuchung einer Rückdatei (XR-17, XR-22 bis XR-24).</summary>
public sealed record TabletStateAssignmentDto(
    Guid AssignmentId,
    int? LegacyId,
    int ResourceKind,
    Guid ResourceId,
    Guid? FunctionId,
    bool IsLeader,
    DateOnly DateFrom,
    DateOnly DateTo);

/// <summary>Position der Etappe für die Verbuchung des Materials (XR-28).</summary>
public sealed record TabletStatePositionDto(
    Guid PositionId,
    int? LegacyId,
    Guid ItemId,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    decimal Quantity,
    decimal DeliveredQuantity,
    bool IsInvoiced);

/// <summary>Bestehende Ist-Zeile der Etappe (XR-25).</summary>
/// <param name="Origin">Herkunft: 0 Übernahme, 1 Maske, 2 Schnittstelle.</param>
/// <param name="IsLocked">Verrechnet oder an den Lohn übertragen (A-093, RF-45).</param>
public sealed record TabletStateReportRowDto(
    Guid RowId,
    Guid? AssignmentId,
    int ResourceKind,
    Guid ResourceId,
    DateOnly DateFrom,
    decimal HoursWorked,
    decimal Kilometres,
    decimal BreakHours,
    int Origin,
    bool IsLocked);

/// <summary>
/// Stand einer Etappe für die Verbuchung einer Rückdatei (Entwurf XOR 6.2, <c>FindTabletTask</c>):
/// Zuteilungen, Positionen und bestehende Ist-Zeilen.
/// </summary>
public sealed record TabletTaskStateDto
{
    public required Guid TaskId { get; init; }
    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required int TaskNumber { get; init; }
    public required int TaskStatus { get; init; }
    public required int TransferStatus { get; init; }
    public required DateOnly DateFrom { get; init; }
    public DateOnly? DateTo { get; init; }
    public Guid? CustomerId { get; init; }
    public Guid? CustomerAddressId { get; init; }
    public Guid? DossierId { get; init; }

    /// <summary>Die Etappe kann in ihrem Status rückgemeldet werden (15 bis 34, RF-47).</summary>
    public required bool IsReportable { get; init; }

    /// <summary>Die Rückmeldung ist verrechnet (Status ab 35) und als Ganzes gesperrt.</summary>
    public required bool IsReportLocked { get; init; }

    /// <summary>Id der Rückmeldung; leer, solange es keine gibt.</summary>
    public Guid? ReportId { get; init; }

    public required IReadOnlyList<TabletStateAssignmentDto> Assignments { get; init; }
    public required IReadOnlyList<TabletStatePositionDto> Positions { get; init; }
    public required IReadOnlyList<TabletStateReportRowDto> ReportRows { get; init; }
}
