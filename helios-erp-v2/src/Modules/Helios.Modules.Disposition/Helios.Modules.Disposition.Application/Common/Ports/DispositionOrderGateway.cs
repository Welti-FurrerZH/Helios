using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Disposition.Application.Common.Ports;

// Port Disposition → Auftrag (Entwurf Disposition 8.2; Geschäftskern-Vertrag M-2, M-5).
// Die Datensätze tragen dieselben Felder wie die Angebote des Auftrags, damit der Adapter nur
// abschreibt: DispoTask = SchedulableTaskDto, DispoAssignment = OrderTaskAssignmentDto (mit G-1),
// DispoTaskDetail = SchedulingTaskDetailDto, DispoScheduling = TaskScheduling,
// DispoScheduledResource = ScheduledResource, DispoBusy = BusyResourceDto.

/// <summary>Bedarfszeile einer Etappe (Funktion, Bewilligung, Menge).</summary>
/// <param name="FunctionId">Fähigkeit oder leer.</param>
/// <param name="LicenseTypeNumber">Bewilligung (Typ 1047) oder 0.</param>
/// <param name="Quantity">Anzahl.</param>
public sealed record DispoRequirement(Guid? FunctionId, int LicenseTypeNumber, decimal Quantity);

/// <summary>Eine Zuteilung einer Ressource an eine Etappe, wie der Auftrag sie führt.</summary>
public sealed record DispoAssignment
{
    public required Guid Id { get; init; }
    public required Guid TaskId { get; init; }

    /// <summary>1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</summary>
    public required int ResourceKind { get; init; }

    public required Guid ResourceId { get; init; }

    /// <summary>Funktion (bei Fahrzeugen der Fahrzeugtyp).</summary>
    public Guid? FunctionId { get; init; }

    public required DateOnly DateFrom { get; init; }
    public required DateOnly DateTo { get; init; }
    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>Wunsch-Zuteilung aus der Auftragsmaske.</summary>
    public required bool IsWish { get; init; }

    /// <summary>Teamleiter.</summary>
    public required bool IsLeader { get; init; }

    /// <summary>Disponiert (Stand der Disposition 1 oder höher).</summary>
    public required bool IsScheduled { get; init; }

    /// <summary>Stand der Disposition: 0 nein, 1 disponiert, ab 2 vor Löschen geschützt.</summary>
    public required int ScheduleState { get; init; }

    /// <summary>Lässt sich löschen (nicht geschützt).</summary>
    public required bool IsDeletable { get; init; }

    public required int SmsStatus { get; init; }

    /// <summary>Agentur-Bestellung, an die die Zuteilung gebunden ist (Arten 3 und 4).</summary>
    public Guid? AgencyOrderId { get; init; }

    /// <summary>Versionsmarke der Zuteilung.</summary>
    public required uint Version { get; init; }

    /// <summary>Bemerkung zur SMS (G-1).</summary>
    public string SmsRemarks { get; init; } = string.Empty;

    /// <summary>Mobilnummer der Zuteilung (G-1).</summary>
    public string Mobile { get; init; } = string.Empty;

    /// <summary>Standort der Zuteilung (G-1).</summary>
    public Guid? LocationId { get; init; }

    /// <summary>«Benachrichtigt» (im Original <c>IsBroken</c>; G-1).</summary>
    public bool IsBroken { get; init; }
}

/// <summary>Eine Etappe für Tafel und Planung: Termin, Zeiten, Status, Sperre, Bedarf und Zuteilungen.</summary>
public sealed record DispoTask
{
    public required Guid TaskId { get; init; }
    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required string OrderTitle { get; init; }
    public required int OrderStatus { get; init; }
    public Guid? CustomerId { get; init; }
    public Guid? DossierId { get; init; }

    /// <summary>Bereich des Auftrags.</summary>
    public required Guid DepartmentId { get; init; }

    public Guid? BranchId { get; init; }
    public required int TaskNumber { get; init; }
    public required string Name { get; init; }
    public required int Status { get; init; }
    public required bool IsLocked { get; init; }
    public required bool IsTemporarilyScheduled { get; init; }
    public required bool IsOption { get; init; }
    public required DateOnly DateFrom { get; init; }
    public DateOnly? DateTo { get; init; }
    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>Dispositionsbereich der Etappe.</summary>
    public Guid? SchedulingDepartmentId { get; init; }

    public Guid? LocationId { get; init; }
    public Guid? DispoLocationId { get; init; }
    public required int TransferStatus { get; init; }
    public required bool IsOpportunitySlip { get; init; }
    public required string DispoRemarks { get; init; }
    public required IReadOnlyList<DispoRequirement> Requirements { get; init; }
    public required IReadOnlyList<DispoAssignment> Assignments { get; init; }

    /// <summary>Versionsmarke der Etappe für <see cref="IDispositionOrderGateway.ApplyAsync"/>.</summary>
    public required uint Version { get; init; }
}

/// <summary>Adresse einer Etappe (Lade- oder Abladeadresse) in der Sicht der Disposition.</summary>
public sealed record DispoTaskAddress(
    int SortOrder,
    int Kind,
    string Company,
    string Name,
    string FirstName,
    string Street,
    string Zip,
    string City,
    Guid? CountryId,
    string Floor);

/// <summary>Position der Artikelgruppen-Art 2 (Dienstleistung) einer Etappe: Quelle des Bedarfs (R-08).</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Quantity">Menge der Position.</param>
public sealed record DispoServicePosition(Guid ItemId, decimal Quantity);

/// <summary>Einzelheiten einer Etappe für Zeilenkopf, Detailspalte, Bedarf und Listen (Entwurf 8.3).</summary>
public sealed record DispoTaskDetail
{
    public required Guid TaskId { get; init; }
    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required int TaskNumber { get; init; }
    public required string TaskName { get; init; }

    /// <summary>Empfängeradresse des Auftrags.</summary>
    public Guid? OrderAddressId { get; init; }

    public required string CustomerReference { get; init; }

    /// <summary>«Kopie von»: Quelle des Auftrags.</summary>
    public Guid? SourceOrderId { get; init; }

    public int? SourceOrderNumber { get; init; }
    public Guid? SourceDossierId { get; init; }
    public required string DateTimeText { get; init; }
    public required string Volume { get; init; }
    public required string HeavyItems { get; init; }
    public required string AuxiliaryMaterial { get; init; }
    public required string Assembly { get; init; }
    public required string Packing { get; init; }
    public required string Instructions { get; init; }
    public required IReadOnlyList<DispoTaskAddress> Addresses { get; init; }
    public required IReadOnlyList<DispoServicePosition> ServicePositions { get; init; }
}

/// <summary>Was die Disposition mit einer Etappe tut (Werte wie <c>TaskSchedulingMode</c> des Auftrags).</summary>
public enum DispoSchedulingMode
{
    /// <summary>Sperre aufheben: Status 15, Zuteilungen zurück auf Wunsch bzw. entfernt.</summary>
    Reset = 0,

    /// <summary>Vorläufig disponieren («Tmp»): nicht gesperrt.</summary>
    Temporary = 1,

    /// <summary>Sperren: Status mindestens 25.</summary>
    Locked = 2,
}

/// <summary>Eine Ressource, wie die Disposition sie der Etappe zuteilt.</summary>
public sealed record DispoScheduledResource
{
    public int ResourceKind { get; init; }
    public Guid ResourceId { get; init; }

    /// <summary>Funktion; ohne Angabe die bisherige.</summary>
    public Guid? FunctionId { get; init; }

    /// <summary>Zeitfenster der Ressource (Depot und Kunde gleich); ohne Angabe die Zeiten der Etappe.</summary>
    public TimeOnly? TimeFrom { get; init; }

    public TimeOnly? TimeTo { get; init; }
    public bool IsLeader { get; init; }

    /// <summary>«Benachrichtigt» (im Original <c>IsBroken</c>).</summary>
    public bool IsBroken { get; init; }

    public int SmsStatus { get; init; }
    public string? SmsRemarks { get; init; }
    public string? Mobile { get; init; }
    public Guid? LocationId { get; init; }

    /// <summary>Agentur-Bestellung; ohne Angabe die bisherige.</summary>
    public Guid? AgencyOrderId { get; init; }
}

/// <summary>Die Angaben der Disposition zu einer Etappe.</summary>
public sealed record DispoScheduling
{
    public DispoSchedulingMode Mode { get; init; }

    /// <summary>Neues «Datum von»; ohne Angabe bleiben Datum und Zeiten (bei <see cref="DispoSchedulingMode.Reset"/> immer).</summary>
    public DateOnly? DateFrom { get; init; }

    public DateOnly? DateTo { get; init; }
    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>Standort der Disposition; bei <see cref="DispoSchedulingMode.Reset"/> unverändert.</summary>
    public Guid? DispoLocationId { get; init; }

    /// <summary>Übertragungsstatus an Mobile.</summary>
    public int TransferStatus { get; init; }

    public bool IsOpportunitySlip { get; init; }

    /// <summary>
    /// Die Zuteilungen der Etappe nach der Disposition (ersetzen): bestehende derselben Ressource
    /// werden nachgeführt, neue angelegt, nicht genannte zurückgenommen (Wünsche bleiben Wunsch,
    /// geschützte bleiben). Ohne Angabe bleiben die Zuteilungen.
    /// </summary>
    public IReadOnlyList<DispoScheduledResource>? Resources { get; init; }
}

/// <summary>Eine belegte Ressource: Zuteilung (Wunsch oder disponiert) im Zeitraum (R-21, R-23).</summary>
/// <param name="AssignmentId">Die Zuteilung.</param>
/// <param name="OrderTaskId">Die Etappe der Zuteilung.</param>
/// <param name="ResourceKind">Art der Ressource.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="DateFrom">Erster Tag der Zuteilung.</param>
/// <param name="DateTo">Letzter Tag der Zuteilung.</param>
/// <param name="TimeFrom">Beginn des Zeitfensters am Tag (Depot, sonst Kunde); leer = ganzer Tag.</param>
/// <param name="TimeTo">Ende des Zeitfensters am Tag; leer = ganzer Tag.</param>
/// <param name="IsWish">Wunsch-Zuteilung.</param>
/// <param name="IsScheduled">Disponiert.</param>
public sealed record DispoBusy(
    Guid AssignmentId,
    Guid OrderTaskId,
    int ResourceKind,
    Guid ResourceId,
    DateOnly DateFrom,
    DateOnly DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    bool IsWish,
    bool IsScheduled);

/// <summary>
/// Zugang der Disposition zu den Etappen des Auftrags (Entwurf 8.2): lesen für Tafel und Planung,
/// schreiben ausschliesslich über <see cref="ApplyAsync"/>. Die Disposition speichert selbst keine
/// Zuteilung, keinen Status und keine Zeit einer Etappe.
/// </summary>
public interface IDispositionOrderGateway
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Etappen mit «In Disposition anzeigen», deren Zeitraum <paramref name="from"/> bis
    /// <paramref name="to"/> schneidet (höchstens 92 Tage), mit Bedarf und Zuteilungen.
    /// </summary>
    /// <param name="from">Erster Tag.</param>
    /// <param name="to">Letzter Tag (eingeschlossen).</param>
    /// <param name="departmentId">Nur dieser Dispositionsbereich, sonst alle.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<DispoTask>>> ListTasksAsync(DateOnly from, DateOnly to, Guid? departmentId, CancellationToken cancellationToken);

    /// <summary>
    /// Etappen ohne Zeit für die Liste «Überlappender Auftrag» (R-03): «Datum von» ≤
    /// <paramref name="upTo"/>, Status unter 25, älteste zuerst. Geliefert werden höchstens
    /// <paramref name="limit"/> + 1 Zeilen; die überzählige zeigt, dass es mehr gibt.
    /// </summary>
    /// <param name="upTo">Letzter Tag (eingeschlossen).</param>
    /// <param name="departmentId">Nur dieser Dispositionsbereich, sonst alle.</param>
    /// <param name="limit">Grenze der Liste.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<DispoTask>>> ListUntimedTasksAsync(DateOnly upTo, Guid? departmentId, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Einzelheiten der genannten Etappen, mit einem Aufruf für alle Ids einer Antwort; der Adapter
    /// teilt über 200 Ids selbst auf. Unbekannte Ids fehlen in der Antwort.
    /// </summary>
    /// <param name="taskIds">Die gesuchten Etappen; doppelte schaden nicht.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<DispoTaskDetail>>> GetTaskDetailsAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);

    /// <summary>
    /// Alle Zuteilungen (Wunsch oder disponiert) aller Bereiche, die den Zeitraum schneiden: für
    /// «Einsatz in Auftrag» und die Konflikte über Bereiche hinweg (R-22, R-23).
    /// </summary>
    /// <param name="from">Erster Tag.</param>
    /// <param name="to">Letzter Tag (eingeschlossen).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<DispoBusy>>> ListBusyAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// Einziger Schreibweg der Tafel: sperren, vorläufig disponieren oder zurücksetzen, Datum, Zeiten
    /// und Standort setzen, Zuteilungen ersetzen. Fehler des Auftrags (veraltete Versionsmarke,
    /// Abschlussdatum des Dossiers, Status ab 30) kommen unverändert zurück.
    /// </summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="expectedVersion">Versionsmarke der Etappe, auf der die Änderung beruht; ohne Angabe ungeprüft.</param>
    /// <param name="scheduling">Die Angaben der Disposition.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result> ApplyAsync(Guid taskId, uint? expectedVersion, DispoScheduling scheduling, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange der Auftrag nicht angeschlossen ist (M-5): Die Tafel zeigt dann nur
/// Ressourcen und Ausfälle (<c>BoardCapabilitiesDto.Orders = false</c>); Schreiben scheitert mit
/// <c>integration.disposition_order_gateway.unavailable</c>.
/// </summary>
public sealed class UnavailableDispositionOrderGateway : IDispositionOrderGateway
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "disposition_order_gateway";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<DispoTask>>> ListTasksAsync(DateOnly from, DateOnly to, Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<DispoTask>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<DispoTask>>> ListUntimedTasksAsync(DateOnly upTo, Guid? departmentId, int limit, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<DispoTask>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<DispoTaskDetail>>> GetTaskDetailsAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<DispoTaskDetail>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<DispoBusy>>> ListBusyAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<DispoBusy>>([]));

    /// <inheritdoc />
    public Task<Result> ApplyAsync(Guid taskId, uint? expectedVersion, DispoScheduling scheduling, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail(IntegrationErrors.Unavailable(PortName)));
}
