using Helios.Modules.Disposition.Domain.Rules;

namespace Helios.Modules.Disposition.Application.Board;

// Lesemodell der Tafel (Entwurf Disposition 3.3) und Datensätze der Befehle (8.3). Die Tafel hat
// keine Tabellen: Alles wird je Aufruf aus den Ports gebildet. Namen (Kunde, Ressource, Dossier-Nr.)
// sind Teil der eigenen Antwort und werden je Antwort einmal gebündelt geholt (Vertrag K-2).

/// <summary>Die Tafel eines Dispositionsbereichs für einen Tag oder eine Woche.</summary>
/// <param name="From">Erster Tag.</param>
/// <param name="Days">Anzahl Tage: 1 (Tagesansicht) oder 7 (Wochenansicht).</param>
/// <param name="DepartmentId">Der Dispositionsbereich.</param>
/// <param name="PartnerDepartmentIds">Gekoppelte Bereiche (Einstellung <c>Helios:Disposition:PartnerDepartments</c>).</param>
/// <param name="Tasks">Etappen mit Zeit, deren Zeitraum einen der Tage schneidet (R-01), in der Reihenfolge R-04.</param>
/// <param name="UntimedTasks">Etappen ohne Zeit (R-03), älteste zuerst.</param>
/// <param name="UntimedTruncated">Es gibt mehr Etappen ohne Zeit, als die Liste zeigt.</param>
/// <param name="Resources">Ressourcen des Bereichs und der Partnerbereiche in der Reihenfolge R-05.</param>
/// <param name="Absences">Ausfälle der Ressourcen an den Tagen.</param>
/// <param name="OutsideJobs">«Einsatz in Auftrag»: Zuteilungen der Ressourcen auf Etappen, die nicht in <paramref name="Tasks"/> stehen.</param>
/// <param name="Functions">Alle Funktionen zur Wahl je Zuteilung und zur Beschriftung des Bedarfs.</param>
public sealed record BoardDto(
    DateOnly From,
    int Days,
    Guid DepartmentId,
    IReadOnlyList<Guid> PartnerDepartmentIds,
    IReadOnlyList<BoardTaskDto> Tasks,
    IReadOnlyList<BoardTaskDto> UntimedTasks,
    bool UntimedTruncated,
    IReadOnlyList<BoardResourceDto> Resources,
    IReadOnlyList<BoardAbsenceDto> Absences,
    IReadOnlyList<BoardOutsideJobDto> OutsideJobs,
    IReadOnlyList<BoardFunctionDto> Functions);

/// <summary>Eine Etappe der Tafel mit Zeilenkopf, Bedarf, Zuteilungen und den Texten der Detailspalte.</summary>
public sealed record BoardTaskDto
{
    public required Guid TaskId { get; init; }

    /// <summary>Versionsmarke der Etappe für <see cref="SaveTaskScheduling"/> und <see cref="SetTasksState"/>.</summary>
    public required uint Version { get; init; }

    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required int TaskNumber { get; init; }
    public required string Name { get; init; }
    public required string OrderTitle { get; init; }
    public Guid? CustomerId { get; init; }
    public required string CustomerName { get; init; }

    /// <summary>Kundenpriorität; 0 = keine (steht in der Reihenfolge zuletzt, R-04).</summary>
    public required int CustomerPriority { get; init; }

    /// <summary>Ort der Hauptadresse des Kunden.</summary>
    public required string CustomerCity { get; init; }

    /// <summary>Name der Adresse des Auftrags (Empfänger).</summary>
    public required string RecipientName { get; init; }

    public Guid? DossierId { get; init; }
    public long? DossierNumber { get; init; }
    public required string CustomerReference { get; init; }

    /// <summary>«Kopie von»: Nummer des Auftrags, aus dem dieser entstand, in Schreibweise («300-00001»); leer ohne.</summary>
    public required string CopiedFromLabel { get; init; }

    public required DateOnly DateFrom { get; init; }
    public DateOnly? DateTo { get; init; }
    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>Status der Etappe (Liste 1092).</summary>
    public required int Status { get; init; }

    /// <summary>Status des Auftrags (Kopf).</summary>
    public required int OrderStatus { get; init; }

    /// <summary>Zustand in der Tafel (3.4): 0 offen, 1 vorläufig, 2 disponiert, 3 rückgemeldet oder verrechnet.</summary>
    public required BoardTaskState State { get; init; }

    public required bool IsLocked { get; init; }
    public required bool IsTemporarilyScheduled { get; init; }
    public required bool IsOption { get; init; }
    public required bool IsOpportunitySlip { get; init; }
    public required int TransferStatus { get; init; }
    public Guid? DispoLocationId { get; init; }

    /// <summary>Vollständigkeit nach Bedarf (R-07): 0 vollständig, 1 unvollständig, 2 nicht bewertet.</summary>
    public required BoardCompleteness Completeness { get; init; }

    /// <summary>Farbwert der Legende (R-06): 1 Tagesauftrag, 5 unvollständig, 24 temp. disponiert, 25 disponiert.</summary>
    public required int Color { get; init; }

    public required IReadOnlyList<BoardDemandDto> Demand { get; init; }
    public required IReadOnlyList<BoardAssignmentDto> Assignments { get; init; }

    /// <summary>Lade- und Abladeadressen in ihrer Reihenfolge.</summary>
    public required IReadOnlyList<BoardAddressDto> Addresses { get; init; }

    public required string DispoRemarks { get; init; }
    public required string Volume { get; init; }
    public required string HeavyItems { get; init; }
    public required string AuxiliaryMaterial { get; init; }
    public required string Assembly { get; init; }
    public required string Packing { get; init; }
    public required string Instructions { get; init; }
    public required string DateTimeText { get; init; }

    /// <summary>Die Tafel darf die Etappe ändern: nicht rückgemeldet oder verrechnet (R-12).</summary>
    public required bool CanEdit { get; init; }
}

/// <summary>Eine Bedarfszeile der Etappe mit ihrer Deckung (R-07, R-08).</summary>
/// <param name="FunctionId">Funktion bzw. Fahrzeugtyp; leer bei einer Zeile nur mit Bewilligung.</param>
/// <param name="FunctionName">Name der Funktion; leer, wenn unbekannt.</param>
/// <param name="Kind">1 Person, 2 Fahrzeug.</param>
/// <param name="LicenseTypeNumber">Verlangte Bewilligung (Typ 1047) oder 0; sie wird nicht geprüft (R-28).</param>
/// <param name="Quantity">Verlangte Menge.</param>
/// <param name="Assigned">Angerechnete Zuteilungen.</param>
/// <param name="Missing">Fehlmenge («n fehlt»); 0, wenn gedeckt.</param>
public sealed record BoardDemandDto(Guid? FunctionId, string FunctionName, int Kind, int LicenseTypeNumber, decimal Quantity, int Assigned, decimal Missing);

/// <summary>Eine Zuteilung der Etappe (3.3). Wünsche aus der Auftragsmaske tragen <paramref name="IsWish"/>.</summary>
/// <param name="AssignmentId">Die Zuteilung im Auftrag; leer bei einem Vorschlag, der noch nicht gespeichert ist.</param>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="ResourceName">Name der Ressource; leer, wenn sie keinem geladenen Bereich angehört.</param>
/// <param name="FunctionId">Funktion (bei Fahrzeugen der Fahrzeugtyp).</param>
/// <param name="TimeFrom">«Start» (Depot-Zeit, sonst Kundenzeit der Zuteilung).</param>
/// <param name="TimeTo">«Ende».</param>
/// <param name="IsLeader">«TL».</param>
/// <param name="IsWish">Wunsch aus der Auftragsmaske.</param>
/// <param name="IsScheduled">Disponiert.</param>
/// <param name="IsNotified">«Benachrichtigt» (im Auftrag <c>IsBroken</c>).</param>
/// <param name="SmsStatus">SMS-Status 0 bis 5.</param>
/// <param name="SmsRemarks">Bemerkung.</param>
/// <param name="Mobile">Mobilnummer der Zuteilung.</param>
/// <param name="LocationId">Standort der Zuteilung.</param>
/// <param name="AgencyOrderId">Agentur-Bestellung, an die die Zuteilung gebunden ist.</param>
/// <param name="IsProtected">Vor dem Entfernen geschützt (Stand der Disposition ab 2).</param>
public sealed record BoardAssignmentDto(
    Guid? AssignmentId,
    int ResourceKind,
    Guid ResourceId,
    string ResourceName,
    Guid? FunctionId,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    bool IsLeader,
    bool IsWish,
    bool IsScheduled,
    bool IsNotified,
    int SmsStatus,
    string SmsRemarks,
    string Mobile,
    Guid? LocationId,
    Guid? AgencyOrderId,
    bool IsProtected);

/// <summary>Lade- oder Abladeadresse einer Etappe.</summary>
/// <param name="SortOrder">Reihenfolge in der Etappe.</param>
/// <param name="Kind">Art: 0 offen, 1 Ladeadresse, 2 Abladeadresse.</param>
public sealed record BoardAddressDto(int SortOrder, int Kind, string Company, string Name, string FirstName, string Zip, string City, string Street, string Floor);

/// <summary>Eine Ressource der Tafel (Zeile in den Reitern «Mitarbeiter (fix)», «Fahrzeug (fix)», «Ressource (temp)»).</summary>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="Name">Angezeigter Name.</param>
/// <param name="Group">Gruppe der Legende: 101 Mitarbeiter (fix), 102 Fahrzeug, 103 Mitarbeiter (tmp), 104 Partner, 105 Agenturmitarbeiter, 106 Agenturfahrzeug.</param>
/// <param name="DepartmentId">Bereich der Ressource.</param>
/// <param name="IsPartnerDepartment">Ressource eines Partnerbereichs (eigene Gruppe statt der Trennzeile des Originals).</param>
/// <param name="MainFunctionId">Hauptfunktion des Mitarbeiters bzw. Fahrzeugtyp: Vorschlag der Funktion beim Zuteilen (R-13).</param>
/// <param name="Points">Punkte der Hauptfunktion (Mitarbeiter), sonst 0.</param>
/// <param name="SortOrder">Reihenfolge in der Tafel (R-05), fortlaufend ab 1.</param>
/// <param name="Mobile">Mobilnummer des Mitarbeiters; leer ohne.</param>
/// <param name="IsNotified">Spalte «Benachrichtigt»: Die Ressource ist in jeder ihrer Zuteilungen auf Etappen der Tafel benachrichtigt.</param>
public sealed record BoardResourceDto(
    int ResourceKind,
    Guid ResourceId,
    string Name,
    int Group,
    Guid? DepartmentId,
    bool IsPartnerDepartment,
    Guid? MainFunctionId,
    int Points,
    int SortOrder,
    string Mobile,
    bool IsNotified);

/// <summary>Ausfall einer Ressource an einem Tag.</summary>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="Date">Der Tag.</param>
/// <param name="TimeFrom">Beginn; leer = ganzer Tag.</param>
/// <param name="TimeTo">Ende; leer = ganzer Tag.</param>
/// <param name="LeaveType">
/// Art des Ausfalls: Nummer des Typs 1024 (Mitarbeiter) bzw. 1155 (Fahrzeug). Gefüllt für jeden, der
/// die Tafel sehen darf (Entscheid C-053 vom 26.11.2026); Kürzel und Bezeichnung stehen in den
/// Typgruppen. Freie Bemerkungen zur Absenz gehören nicht ins Lesemodell.
/// </param>
public sealed record BoardAbsenceDto(int ResourceKind, Guid ResourceId, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo, int? LeaveType);

/// <summary>«Einsatz in Auftrag»: Zuteilung einer Ressource auf einer Etappe, die nicht in der Tafel steht (R-23).</summary>
/// <param name="IsWish">Nicht disponierter Wunsch (schraffiert); das Original zeigt nur disponierte.</param>
/// <param name="Label">«Einsatz in Auftrag: Nr.-Etappe – Abladeadresse – Bezeichnung – Empfänger».</param>
public sealed record BoardOutsideJobDto(
    int ResourceKind,
    Guid ResourceId,
    Guid TaskId,
    DateOnly DateFrom,
    DateOnly DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    bool IsWish,
    string Label);

/// <summary>Funktion zur Wahl je Zuteilung: Personen die Arten 1 und 2, Fahrzeuge die Art 4.</summary>
public sealed record BoardFunctionDto(Guid Id, string Name, int Kind, bool IsForVehicles, bool IsActive);

// ---------------------------------------------------------------------------
// Befehle (8.3)
// ---------------------------------------------------------------------------

/// <summary>Was die Tafel mit der Etappe tut (Werte wie <c>TaskSchedulingMode</c> des Auftrags).</summary>
public enum BoardTaskMode
{
    /// <summary>Freigeben: beide Kästchen aus; Status 15, Zuteilungen ohne Wunsch entfallen.</summary>
    Reset = 0,

    /// <summary>«Tmp»: vorläufig disponiert, nicht gesperrt.</summary>
    Temporary = 1,

    /// <summary>Schloss: gesperrt, Status mindestens 25.</summary>
    Locked = 2,
}

/// <summary>Der Stand einer Etappe, wie die Tafel ihn speichert: Modus, Datum, Zeiten, Kennzeichen und alle Zuteilungen.</summary>
public sealed record BoardTaskChange(
    BoardTaskMode Mode,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? DepotTimeFrom,
    TimeOnly? DepotTimeTo,
    TimeOnly? CustomerTimeFrom,
    TimeOnly? CustomerTimeTo,
    Guid? DispoLocationId,
    int TransferStatus,
    bool IsOpportunitySlip,
    IReadOnlyList<BoardResourceChange> Resources);

/// <summary>Eine Zuteilung, wie die Tafel sie speichert. Die SMS-Felder gehen unverändert an den Auftrag (G-1).</summary>
/// <param name="TimeFrom">«Start»; leer = Zeit der Etappe.</param>
/// <param name="TimeTo">«Ende»; leer = Zeit der Etappe.</param>
/// <param name="IsNotified">«Benachrichtigt» (im Auftrag <c>IsBroken</c>).</param>
public sealed record BoardResourceChange(
    int ResourceKind,
    Guid ResourceId,
    Guid? FunctionId,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    bool IsLeader,
    bool IsNotified,
    int SmsStatus,
    string? SmsRemarks,
    string? Mobile,
    Guid? LocationId);

/// <summary>Ein Konflikt einer geplanten Zuteilung (R-22).</summary>
/// <param name="Kind"><c>absence_full_day</c>, <c>absence</c>, <c>assignment</c>, <c>agency_period</c> oder <c>inactive</c>.</param>
/// <param name="Date">Tag des Konflikts.</param>
/// <param name="TimeFrom">Beginn der Absenz bzw. der anderen Zuteilung; leer = ganzer Tag.</param>
/// <param name="TimeTo">Ende; leer = ganzer Tag.</param>
/// <param name="OtherTaskId">Etappe der anderen Zuteilung (nur <c>assignment</c>).</param>
/// <param name="Text">Meldung für den Benutzer.</param>
public sealed record BoardConflictDto(int ResourceKind, Guid ResourceId, string Kind, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo, Guid? OtherTaskId, string Text);

/// <summary>Ergebnis von <see cref="SaveTaskScheduling"/>: gespeichert; die bestätigten Konflikte zur Anzeige.</summary>
public sealed record TaskSchedulingSaved(IReadOnlyList<BoardConflictDto> Conflicts);

/// <summary>Eine Etappe mit der Versionsmarke, auf der die Tafel beruht.</summary>
public sealed record BoardTaskRef(Guid TaskId, uint Version);

/// <summary>Ergebnis je Etappe eines Sammelbefehls.</summary>
/// <param name="Message">Grund, wenn die Etappe nicht geändert wurde.</param>
public sealed record TaskStateResult(Guid TaskId, bool Succeeded, string? Message);
