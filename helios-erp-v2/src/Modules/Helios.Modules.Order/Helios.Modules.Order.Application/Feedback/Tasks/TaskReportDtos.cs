using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Feedback.Tasks;

// Datensätze des Reiters «Arbeitszeiten» (Entwurf Rückmeldung 8.3, Paket R3). Namen und Felder sind
// mit der Oberfläche (Paket R4) vereinbart; Namen von Kunde und Ressourcen lädt die Oberfläche
// gebündelt nach (Vertrag K-1), der Server liefert nur Ids.

/// <summary>
/// Eine Zeile der Trefferliste im Suchdialog (RF-23; Original <c>usp_ORDE_GetPostOrderList</c>):
/// Auftrags-Nr., Rapport, Referenz Auftrags-Nr., Status, Kunde, Datum von/bis, Zeit von/bis.
/// </summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderId">Der Auftrag der Etappe.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Nummer der Etappe im Auftrag («Rapport»).</param>
/// <param name="SourceOrderNumber">«Referenz Auftrags-Nr.»: Nummer des Auftrags, aus dem dieser kopiert wurde.</param>
/// <param name="Status">Status der Etappe (Liste 1092).</param>
/// <param name="CustomerId">Kunde des Auftrags.</param>
/// <param name="DossierId">Dossier des Auftrags.</param>
/// <param name="DossierNumber">Dossiernummer; leer ohne Dossier oder solange das Dossier nicht angeschlossen ist.</param>
/// <param name="DateFrom">Datum von der Etappe.</param>
/// <param name="DateTo">Datum bis der Etappe.</param>
/// <param name="TimeFrom">Kunden-Zeit von.</param>
/// <param name="TimeTo">Kunden-Zeit bis.</param>
/// <param name="HasReport">Die Etappe hat schon eine Rückmeldung.</param>
public sealed record FeedbackTaskListItemDto(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    int? SourceOrderNumber,
    int Status,
    Guid? CustomerId,
    Guid? DossierId,
    long? DossierNumber,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    bool HasReport);

/// <summary>
/// Eine Ist-Zeile je Ressource: gespeichert (<see cref="Id"/> gesetzt) oder Vorschlag aus einer
/// Zuteilung (<see cref="Id"/> leer, Stunden und Kilometer 0; RF-25).
/// </summary>
public sealed record TaskReportResourceDto
{
    /// <summary>Id der gespeicherten Zeile; leer = Vorschlag aus der Zuteilung.</summary>
    public Guid? Id { get; init; }

    /// <summary>Die Zuteilung, aus der die Zeile vorgeschlagen wurde bzw. die zu ihr gehört.</summary>
    public Guid? AssignmentId { get; init; }

    /// <summary>1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</summary>
    public required int ResourceKind { get; init; }

    public required Guid ResourceId { get; init; }

    public Guid? FunctionId { get; init; }

    public required DateOnly DateFrom { get; init; }

    public required DateOnly DateTo { get; init; }

    public TimeOnly? TimeFrom { get; init; }

    public TimeOnly? TimeTo { get; init; }

    public decimal HoursWorked { get; init; }

    public decimal Kilometres { get; init; }

    /// <summary>Pause in Stunden; kommt nur von der Schnittstelle und ist in der Maske Anzeige (RF-34).</summary>
    public decimal BreakHours { get; init; }

    /// <summary>Die Zeile trägt eine Rechnung und ist gesperrt (RF-45).</summary>
    public bool IsInvoiced { get; init; }

    /// <summary>Die Zeile ist an den Lohn übertragen und gesperrt (RF-45).</summary>
    public bool IsPayrollTransferred { get; init; }

    /// <summary>Herkunft: 0 Übernahme, 1 Maske, 2 Schnittstelle.</summary>
    public int Origin { get; init; }
}

/// <summary>
/// Eine Etappe des geladenen Auftrags mit ihrer Rückmeldung (oder dem Vorschlag dafür) und den
/// Ist-Zeilen (Raster «Details» und die Unterreiter «Mitarbeiter» und «Fahrzeug»).
/// </summary>
public sealed record TaskFeedbackDto
{
    public required Guid TaskId { get; init; }

    public required int TaskNumber { get; init; }

    public required string TaskName { get; init; }

    /// <summary>Status der Etappe (Liste 1092).</summary>
    public required int TaskStatus { get; init; }

    /// <summary>Die Etappe lässt sich rückmelden: Status 15 bis 34 (RF-47).</summary>
    public required bool IsReportable { get; init; }

    /// <summary>Id der gespeicherten Rückmeldung; leer = Vorschlag.</summary>
    public Guid? ReportId { get; init; }

    /// <summary>Versionsmarke der Rückmeldung für <see cref="SaveTaskReport"/>; 0 ohne Rückmeldung.</summary>
    public uint ReportVersion { get; init; }

    /// <summary>Stand der Rückmeldung gegenüber der Rechnung: 30 rückgemeldet, 35 bis 45 verrechnet; leer ohne Rückmeldung.</summary>
    public int? ReportStatus { get; init; }

    /// <summary>Von der Rechnung ohne Eingabe angelegt («automatisch rückgemeldet»).</summary>
    public bool IsAutomatic { get; init; }

    /// <summary>Die Rückmeldung ist verrechnet und als Ganzes nur lesbar (RF-45).</summary>
    public bool IsLocked { get; init; }

    /// <summary>«Beschreibung»; Vorgabe ist die Bezeichnung der Etappe (RF-40).</summary>
    public required string Description { get; init; }

    public required DateOnly DateFrom { get; init; }

    public DateOnly? DateTo { get; init; }

    /// <summary>Kunden-Zeit von (Abschrift der Etappe).</summary>
    public TimeOnly? TimeFrom { get; init; }

    /// <summary>Kunden-Zeit bis (Abschrift der Etappe).</summary>
    public TimeOnly? TimeTo { get; init; }

    /// <summary>Gespeicherte Zeilen zuerst, dann die Vorschläge aus den Zuteilungen.</summary>
    public required IReadOnlyList<TaskReportResourceDto> Resources { get; init; }
}

/// <summary>
/// Der Auftrag der gewählten Etappe für den Reiter «Arbeitszeiten» (RF-24): Kopfzeile und die
/// Etappen nach Nummer.
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="SourceOrderNumber">«Referenz Auftrags-Nr.».</param>
/// <param name="OrderTitle">Titel des Auftrags.</param>
/// <param name="OrderStatus">Status des Auftrags (Liste 1092).</param>
/// <param name="CustomerId">Kunde.</param>
/// <param name="DossierId">Dossier.</param>
/// <param name="DossierNumber">Dossiernummer; leer ohne Dossier oder solange das Dossier nicht angeschlossen ist.</param>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="SelectedTaskId">Die Etappe, mit der geladen wurde.</param>
/// <param name="Tasks">Die Etappen nach RF-24, nach Nummer.</param>
public sealed record OrderFeedbackDto(
    Guid OrderId,
    int OrderNumber,
    int? SourceOrderNumber,
    string OrderTitle,
    int OrderStatus,
    Guid? CustomerId,
    Guid? DossierId,
    long? DossierNumber,
    Guid DepartmentId,
    Guid SelectedTaskId,
    IReadOnlyList<TaskFeedbackDto> Tasks);

/// <summary>
/// Eine Ist-Zeile, wie die Maske sie speichert. Zeilen ohne Stunden und ohne Kilometer verwirft der
/// Server stillschweigend (RF-33); fehlt «Datum bis» oder liegt es vor «Datum von», gilt «Datum von»
/// (RF-31).
/// </summary>
/// <param name="Id">Id der gespeicherten Zeile; leer = neu.</param>
/// <param name="AssignmentId">Die Zuteilung, aus der die Zeile vorgeschlagen wurde.</param>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="ResourceId">Die Ressource (Modul Mitarbeiter).</param>
/// <param name="FunctionId">Funktion; ohne sie ist die Zeile nicht verrechenbar.</param>
/// <param name="DateFrom">Datum von.</param>
/// <param name="DateTo">Datum bis.</param>
/// <param name="TimeFrom">Zeit von.</param>
/// <param name="TimeTo">Zeit bis.</param>
/// <param name="HoursWorked">Stunden, 0 bis 99'999'999.99.</param>
/// <param name="Kilometres">Kilometer, nur bei Fahrzeugen und Agenturfahrzeugen.</param>
public sealed record TaskReportResourceInput(
    Guid? Id,
    Guid? AssignmentId,
    int ResourceKind,
    Guid ResourceId,
    Guid? FunctionId,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    decimal HoursWorked,
    decimal Kilometres);

/// <summary>Abbildungen zwischen Domäne und den Datensätzen dieses Pakets.</summary>
internal static class TaskReportMapping
{
    public static FeedbackTaskListItemDto ToListItem(this FeedbackTaskRow row, long? dossierNumber) => new(
        row.TaskId,
        row.OrderId,
        row.OrderNumber,
        row.TaskNumber,
        row.SourceOrderNumber,
        row.TaskStatus,
        row.CustomerId,
        row.DossierId,
        dossierNumber,
        row.DateFrom,
        row.DateTo,
        row.TimeFrom,
        row.TimeTo,
        row.HasReport);

    public static TaskReportResourceDto ToDto(this OrderTaskReportResource row) => new()
    {
        Id = row.Id.Value,
        AssignmentId = row.AssignmentId?.Value,
        ResourceKind = row.ResourceKind,
        ResourceId = row.ResourceId,
        FunctionId = row.FunctionId,
        DateFrom = row.DateFrom,
        DateTo = row.DateTo,
        TimeFrom = row.TimeFrom,
        TimeTo = row.TimeTo,
        HoursWorked = row.HoursWorked,
        Kilometres = row.Kilometres,
        BreakHours = row.BreakHours,
        IsInvoiced = row.InvoiceId is not null,
        IsPayrollTransferred = row.IsPayrollTransferred,
        Origin = row.Origin,
    };

    /// <summary>Vorschlag aus einer Zuteilung: ohne Id, Stunden und Kilometer 0, Zeit = Depot-Zeit (RF-25).</summary>
    public static TaskReportResourceDto ToDto(this ProposedResource proposal) => new()
    {
        Id = null,
        AssignmentId = proposal.AssignmentId.Value,
        ResourceKind = proposal.ResourceKind,
        ResourceId = proposal.ResourceId,
        FunctionId = proposal.FunctionId,
        DateFrom = proposal.DateFrom,
        DateTo = proposal.DateTo,
        TimeFrom = proposal.TimeFrom,
        TimeTo = proposal.TimeTo,
        HoursWorked = 0m,
        Kilometres = 0m,
        BreakHours = 0m,
        Origin = FeedbackOrigins.Screen,
    };

    public static TaskReportResourceData ToData(this TaskReportResourceInput row) => new()
    {
        Id = row.Id is { } id ? OrderTaskReportResourceId.From(id) : null,
        AssignmentId = row.AssignmentId is { } assignmentId && assignmentId != Guid.Empty ? OrderTaskAssignmentId.From(assignmentId) : null,
        ResourceKind = row.ResourceKind,
        ResourceId = row.ResourceId,
        FunctionId = row.FunctionId is { } functionId && functionId != Guid.Empty ? functionId : null,
        DateFrom = row.DateFrom,
        DateTo = row.DateTo,
        TimeFrom = row.TimeFrom,
        TimeTo = row.TimeTo,
        HoursWorked = row.HoursWorked,
        Kilometres = row.Kilometres,
    };
}
