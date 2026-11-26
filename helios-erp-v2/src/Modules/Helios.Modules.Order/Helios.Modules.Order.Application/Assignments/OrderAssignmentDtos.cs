using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Assignments;

/// <summary>
/// Eine Zuteilung einer Ressource an eine Etappe (Reiter «Ressource», Unterreiter «Mitarbeiter» und
/// «Fahrzeug», <c>X:2284-2329</c>). Namen der Ressourcen liefert der Auftrag nicht (Vertrag 2.1):
/// Die Oberfläche beschriftet sie über die Auswahllisten des Moduls Mitarbeiter.
/// </summary>
public sealed record OrderTaskAssignmentDto
{
    public required Guid Id { get; init; }
    public required Guid TaskId { get; init; }

    /// <summary>1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</summary>
    public required int ResourceKind { get; init; }

    public required Guid ResourceId { get; init; }

    /// <summary>«Fähigkeit» (bei Fahrzeugen der Fahrzeugtyp).</summary>
    public Guid? FunctionId { get; init; }

    public required DateOnly DateFrom { get; init; }
    public required DateOnly DateTo { get; init; }
    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>Wunsch-Zuteilung (die Maske legt nur solche an).</summary>
    public required bool IsWish { get; init; }

    /// <summary>Leiter des Einsatzes (setzt «Disponieren» für den ersten Mitarbeiter).</summary>
    public required bool IsLeader { get; init; }

    /// <summary>Disponiert (Stand der Disposition 1 oder höher).</summary>
    public required bool IsScheduled { get; init; }

    /// <summary>Stand der Disposition: 0 nein, 1 disponiert, ab 2 vor Löschen geschützt.</summary>
    public required int ScheduleState { get; init; }

    /// <summary>Lässt sich löschen: nicht geschützt (Stand unter 2); ob die Etappe bearbeitbar ist, zeigt die Etappe.</summary>
    public required bool IsDeletable { get; init; }

    public required int SmsStatus { get; init; }

    /// <summary>Agentur-Bestellung, an die die Zuteilung gebunden ist (Arten 3 und 4).</summary>
    public Guid? AgencyOrderId { get; init; }

    /// <summary>Versionsmarke für Ändern und Löschen.</summary>
    public required uint Version { get; init; }

    // Zusätze für die Tafel der Disposition (Entwurf Disposition 6.2, G-1): ApplyScheduling schreibt
    // diese Felder aus ScheduledResource; ohne Rücklesen würde jedes Speichern der Tafel sie leeren.

    /// <summary>Bemerkung zur SMS (Spalte «Bemerkung» der Disposition).</summary>
    public string SmsRemarks { get; init; } = string.Empty;

    /// <summary>Mobilnummer für die Benachrichtigung (Spalte «Mobil» der Disposition).</summary>
    public string Mobile { get; init; } = string.Empty;

    /// <summary>Standort der Zuteilung (Spalte «Standort» der Disposition).</summary>
    public Guid? LocationId { get; init; }

    /// <summary>Kennzeichen <c>IsBroken</c> der Zuteilung; die Tafel führt es als «benachrichtigt».</summary>
    public bool IsBroken { get; init; }
}

/// <summary>
/// Eine belegte Ressource (<c>GET api/v1/order/assignments/busy</c>, Entwurf 5.5, 8.3): eine
/// Zuteilung (Wunsch oder disponiert), die Zeitraum und Zeitfenster der Anfrage schneidet.
/// </summary>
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
public sealed record BusyResourceDto(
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
/// Ergebnis von <see cref="AddTaskAssignment"/>: die neue Zuteilung und die anderen Zuteilungen
/// derselben Ressource, die sich mit ihr überschneiden. Eine Überschneidung warnt, sperrt aber nicht
/// (Entwurf 5.5, Annahme).
/// </summary>
/// <param name="Id">Id der neuen Zuteilung.</param>
/// <param name="Overlaps">Überschneidende Zuteilungen derselben Ressource in anderen Etappen.</param>
public sealed record TaskAssignmentAdded(Guid Id, IReadOnlyList<BusyResourceDto> Overlaps);

internal static class OrderAssignmentMapping
{
    public static OrderTaskAssignmentDto ToDto(this OrderTaskAssignment assignment) => new()
    {
        Id = assignment.Id.Value,
        TaskId = assignment.TaskId.Value,
        ResourceKind = assignment.ResourceKind,
        ResourceId = assignment.ResourceId,
        FunctionId = assignment.FunctionId,
        DateFrom = assignment.DateFrom,
        DateTo = assignment.DateTo,
        DepotTimeFrom = assignment.DepotTimeFrom,
        DepotTimeTo = assignment.DepotTimeTo,
        CustomerTimeFrom = assignment.CustomerTimeFrom,
        CustomerTimeTo = assignment.CustomerTimeTo,
        IsWish = assignment.IsWish,
        IsLeader = assignment.IsLeader,
        IsScheduled = assignment.IsScheduled,
        ScheduleState = assignment.ScheduleState,
        IsDeletable = !assignment.IsProtected,
        SmsStatus = assignment.SmsStatus,
        AgencyOrderId = assignment.AgencyOrderId,
        Version = assignment.Version,
        SmsRemarks = assignment.SmsRemarks,
        Mobile = assignment.Mobile,
        LocationId = assignment.LocationId,
        IsBroken = assignment.IsBroken,
    };

    public static BusyResourceDto ToBusy(this OrderTaskAssignment assignment)
    {
        var window = AssignmentOccupancy.WindowOf(assignment);
        return new BusyResourceDto(
            assignment.Id.Value,
            assignment.TaskId.Value,
            assignment.ResourceKind,
            assignment.ResourceId,
            assignment.DateFrom,
            assignment.DateTo,
            window?.From,
            window?.To,
            assignment.IsWish,
            assignment.IsScheduled);
    }
}
