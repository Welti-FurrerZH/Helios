namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// Lesedaten einer Druckliste: alles, was die Fabriken zeigen, fertig mit Namen. Gelesen über die
/// Ports des Fundaments (<see cref="DispositionListLoader"/>); die Fabriken filtern, ordnen und
/// stellen daraus das Druckdokument zusammen und lesen selbst nichts.
/// </summary>
public sealed record DispositionListData
{
    /// <summary>Die Liste.</summary>
    public required DispositionListKind Kind { get; init; }

    /// <summary>Dispositionsbereich, z. B. «300 Umzug».</summary>
    public required string DepartmentName { get; init; }

    /// <summary>Tag der Liste bzw. «Datum von».</summary>
    public required DateOnly DateFrom { get; init; }

    /// <summary>«Datum bis» der Listen mit Zeitraum; sonst <c>null</c>.</summary>
    public DateOnly? DateTo { get; init; }

    /// <summary>Druckzeit in Schweizer Ortszeit.</summary>
    public required DateTime PrintedAt { get; init; }

    /// <summary>Reihenfolge der Auftragsliste.</summary>
    public DispositionListSort Sort { get; init; } = DispositionListSort.ByDate;

    /// <summary>Hinweise, die unter dem Titel stehen (nicht angeschlossene Module, gekürzte Liste).</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Etappen, deren Zeitraum den Tag bzw. den Zeitraum der Liste schneidet (mit und ohne Zeit).</summary>
    public IReadOnlyList<ListTask> Tasks { get; init; } = [];

    /// <summary>Liste ohne Zeit der Tafel (R-03): offene Etappen ohne Zeit bis zum Tag, älteste zuerst.</summary>
    public IReadOnlyList<ListTask> UntimedTasks { get; init; } = [];

    /// <summary>Mitarbeiter der Mitarbeitereinsatzliste in der Reihenfolge des Drucks.</summary>
    public IReadOnlyList<ListStaffMember> Staff { get; init; } = [];

    /// <summary>Mitarbeiter des Bereichs, die am Tag für einen anderen Bereich im Einsatz sind.</summary>
    public IReadOnlyList<ListOutsideJob> OutsideJobs { get; init; } = [];

    /// <summary>Ausfälle des Tages (Mitarbeiter und Fahrzeuge des Bereichs).</summary>
    public IReadOnlyList<ListAbsence> Absences { get; init; } = [];
}

/// <summary>Eine Etappe mit allem, was eine Liste von ihr zeigt.</summary>
public sealed record ListTask
{
    public required Guid TaskId { get; init; }

    public required int OrderNumber { get; init; }

    public required int TaskNumber { get; init; }

    /// <summary>Bezeichnung der Etappe.</summary>
    public string TaskName { get; init; } = string.Empty;

    public string CustomerName { get; init; } = string.Empty;

    /// <summary>Priorität des Kunden; 0 = keine.</summary>
    public int CustomerPriority { get; init; }

    /// <summary>Empfänger (Auftragsadresse), wenn er nicht die Adresse des Kunden ist; sonst leer.</summary>
    public string RecipientName { get; init; } = string.Empty;

    public long? DossierNumber { get; init; }

    /// <summary>Referenz-Nr. des Kunden.</summary>
    public string CustomerReference { get; init; } = string.Empty;

    /// <summary>«Kopie von»: Dossier-Nr./Auftrags-Nr. des Referenzauftrags; sonst leer.</summary>
    public string CopiedFrom { get; init; } = string.Empty;

    /// <summary>Status der Etappe (15 erfasst, 25 disponiert, ab 30 rückgemeldet).</summary>
    public required int Status { get; init; }

    public bool IsLocked { get; init; }

    public bool IsTemporarilyScheduled { get; init; }

    public required DateOnly DateFrom { get; init; }

    public DateOnly? DateTo { get; init; }

    public TimeOnly? DepotTimeFrom { get; init; }

    public TimeOnly? DepotTimeTo { get; init; }

    public TimeOnly? CustomerTimeFrom { get; init; }

    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>«Datum/Zeit (Text)» der Etappe.</summary>
    public string DateTimeText { get; init; } = string.Empty;

    /// <summary>Standort der Disposition; leer ohne Standort oder ohne angeschlossenes Verzeichnis.</summary>
    public string LocationName { get; init; } = string.Empty;

    public string DispoRemarks { get; init; } = string.Empty;

    public string Volume { get; init; } = string.Empty;

    public string HeavyItems { get; init; } = string.Empty;

    public string AuxiliaryMaterial { get; init; } = string.Empty;

    public string Assembly { get; init; } = string.Empty;

    public string Packing { get; init; } = string.Empty;

    public string Instructions { get; init; } = string.Empty;

    /// <summary>Lade- und Abladeadressen in ihrer Reihenfolge.</summary>
    public IReadOnlyList<ListAddress> Addresses { get; init; } = [];

    /// <summary>Bedarf (R-08): Dienstleistungs-Positionen und Bedarfszeilen.</summary>
    public IReadOnlyList<ListDemand> Demand { get; init; } = [];

    public IReadOnlyList<ListAssignment> Assignments { get; init; } = [];

    /// <summary>«Mit Zeit» nach R-02: Depot-Zeit oder Kundenzeit «von» vorhanden.</summary>
    public bool IsTimed => DepotTimeFrom is not null || CustomerTimeFrom is not null;

    /// <summary>Beginn für Reihenfolgen: Depot-Zeit, sonst Kundenzeit.</summary>
    public TimeOnly? StartTime => DepotTimeFrom ?? CustomerTimeFrom;

    /// <summary>Disponiert: Status ab 25 (Original <c>intStatus &gt; 24</c>).</summary>
    public bool IsScheduled => Status >= DispositionListRules.ScheduledStatus;
}

/// <summary>Eine Adresse der Etappe.</summary>
/// <param name="Kind">1 = Ladeadresse, sonst Abladeadresse (Original <c>tblOrderAddress.intType</c>).</param>
/// <param name="Company">Firma.</param>
/// <param name="Name">Name (mit Vorname).</param>
/// <param name="Street">Strasse.</param>
/// <param name="Zip">PLZ.</param>
/// <param name="City">Ort.</param>
public sealed record ListAddress(int Kind, string Company, string Name, string Street, string Zip, string City)
{
    /// <summary>Ist es eine Ladeadresse?</summary>
    public bool IsLoading => Kind == DispositionListRules.LoadingAddressKind;
}

/// <summary>Eine Bedarfszeile: «2 Zügelmann», «1 Chauffeur, Kat. C».</summary>
/// <param name="FunctionName">Funktion oder Fahrzeugtyp.</param>
/// <param name="LicenseName">Verlangte Bewilligung; leer ohne.</param>
/// <param name="Quantity">Menge.</param>
public sealed record ListDemand(string FunctionName, string LicenseName, decimal Quantity);

/// <summary>Eine Zuteilung mit Namen.</summary>
public sealed record ListAssignment
{
    /// <summary>1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</summary>
    public required int ResourceKind { get; init; }

    public required Guid ResourceId { get; init; }

    public string ResourceName { get; init; } = string.Empty;

    public string FunctionName { get; init; } = string.Empty;

    /// <summary>Reihenfolge der Funktion.</summary>
    public int FunctionSort { get; init; }

    public required DateOnly DateFrom { get; init; }

    public DateOnly? DateTo { get; init; }

    /// <summary>Zeit der Zuteilung (Depot-Zeit, sonst Kundenzeit).</summary>
    public TimeOnly? TimeFrom { get; init; }

    public TimeOnly? TimeTo { get; init; }

    public bool IsLeader { get; init; }

    public bool IsWish { get; init; }

    public bool IsScheduled { get; init; }

    /// <summary>Mobilnummer der Zuteilung (in der Tafel erfasst).</summary>
    public string Mobile { get; init; } = string.Empty;

    /// <summary>Fahrzeug oder Agenturfahrzeug.</summary>
    public bool IsVehicle => ResourceKind is DispositionListRules.VehicleKind or DispositionListRules.AgencyVehicleKind;
}

/// <summary>Ein Mitarbeiter der Mitarbeitereinsatzliste.</summary>
public sealed record ListStaffMember(Guid Id, string Name);

/// <summary>Einsatz eines Mitarbeiters des Bereichs für einen anderen Bereich.</summary>
public sealed record ListOutsideJob(string StaffName, TimeOnly? TimeFrom, TimeOnly? TimeTo);

/// <summary>
/// Ein Ausfall am Tag. Die Art steht als Bezeichnung da (Entscheid des Auftraggebers zu C-053:
/// Disponenten sehen die Art wie im Original); freie Bemerkungen zur Absenz gehören nicht in die Liste.
/// </summary>
/// <param name="IsVehicle">Fahrzeug (sonst Mitarbeiter).</param>
/// <param name="ResourceName">Name des Mitarbeiters bzw. Fahrzeug.</param>
/// <param name="TimeFrom">Beginn; <c>null</c> = ganzer Tag.</param>
/// <param name="TimeTo">Ende; <c>null</c> = ganzer Tag.</param>
/// <param name="LeaveTypeName">Art der Absenz; leer, wenn keine geliefert wird (dann «Ausfall»).</param>
public sealed record ListAbsence(bool IsVehicle, string ResourceName, TimeOnly? TimeFrom, TimeOnly? TimeTo, string LeaveTypeName);

/// <summary>Feste Werte der Listen.</summary>
public static class DispositionListRules
{
    /// <summary>Status «disponiert»: ab hier gilt eine Etappe als definitiv (Original <c>intStatus &gt; 24</c>).</summary>
    public const int ScheduledStatus = 25;

    /// <summary>Art «Ladeadresse» (Original <c>intType = 1</c>).</summary>
    public const int LoadingAddressKind = 1;

    /// <summary>Ressourcenart Mitarbeiter.</summary>
    public const int EmployeeKind = 1;

    /// <summary>Ressourcenart Fahrzeug.</summary>
    public const int VehicleKind = 2;

    /// <summary>Ressourcenart Agenturmitarbeiter.</summary>
    public const int AgencyEmployeeKind = 3;

    /// <summary>Ressourcenart Agenturfahrzeug.</summary>
    public const int AgencyVehicleKind = 4;

    /// <summary>Grenze zwischen Vormittag und Nachmittag der Einsatzliste je Tag (<c>usp_ORDE_LL_InitOrderTaskResourceList</c>).</summary>
    public static readonly TimeOnly Noon = new(12, 0);
}
