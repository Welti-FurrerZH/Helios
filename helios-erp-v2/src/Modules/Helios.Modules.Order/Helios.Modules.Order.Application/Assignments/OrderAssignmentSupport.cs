using FluentResults;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Application.Assignments;

/// <summary>
/// Regelnamen und Meldungen des Pakets «Ressourcen und Disposition» an den Zuteilungen (Entwurf
/// Auftrag 8.3, Paket 6). Regeln der Domäne (<c>order.assignment.resource_kind_invalid</c> usw.)
/// stehen bei <see cref="OrderTaskAssignment"/>.
/// </summary>
public static class OrderAssignmentRules
{
    /// <summary>Die Ressource gibt es im Modul Mitarbeiter nicht.</summary>
    public const string ResourceNotFound = "order.assignment.resource_not_found";

    /// <summary>Neue Zuteilungen verlangen eine aktive Ressource (Original: <c>IsActive = 1</c> der Verfügbaren).</summary>
    public const string ResourceInactive = "order.assignment.resource_inactive";

    /// <summary>Dieselbe Ressource ist der Etappe schon zugeteilt.</summary>
    public const string Duplicate = "order.assignment.duplicate";

    /// <summary>Die Zuteilung ist vor Löschen geschützt (Stand der Disposition ab 2, laut A06 11.2).</summary>
    public const string Protected = "order.assignment.protected";

    /// <summary>Grösster Zeitraum einer Abfrage der belegten Ressourcen in Tagen (wie die Absenzen des Moduls Mitarbeiter).</summary>
    public const int MaxBusyRangeDays = 400;

    public const string KindMessage = "Die Art der Ressource muss Mitarbeiter (1), Fahrzeug (2), Agenturmitarbeiter (3) oder Agenturfahrzeug (4) sein.";
    public const string ResourceRequiredMessage = "Bitte eine Ressource wählen.";
    public const string RangeMessage = "«Datum bis» liegt vor «Datum von».";
    public const string BusyRangeMessage = "Der Zeitraum umfasst höchstens 400 Tage.";
    public const string WindowMessage = "Das Zeitfenster braucht «von» und «bis», und «von» liegt vor «bis».";
}

/// <summary>
/// Wann eine Zuteilung ihre Ressource belegt (Entwurf 5.5): an jedem Tag von «Datum von» bis «Datum
/// bis» im Zeitfenster der Zuteilung. Reine Funktionen, getestet in <c>AssignmentOccupancyTests</c>.
/// </summary>
/// <remarks>
/// <para>
/// Original <c>usp_EMPL_GetEmployeeAvailable</c> (ebenso <c>usp_VEHI_GetVehicleAvailable</c>):
/// belegt, wenn sich die Tage schneiden und
/// <c>NOT (OTR.dtmTimeTo &lt;= @von OR OTR.dtmTimeFrom &gt;= @bis)</c>; Zeiten, die sich nur
/// berühren, schneiden sich nicht.
/// </para>
/// <para>
/// Berichtigt (Annahme): Das Original vergleicht die Kundenzeit der bestehenden Zuteilung mit der
/// Depot-Zeit der Anfrage, und ohne Zeit (00:00) gilt nie etwas als belegt. Der Nachbau vergleicht
/// Depot-Zeit mit Depot-Zeit (ohne Depot-Zeit die Kundenzeit); eine Seite ohne Zeitfenster belegt
/// den ganzen Tag.
/// </para>
/// </remarks>
public static class AssignmentOccupancy
{
    /// <summary>Zeitfenster am Tag: Depot, sonst Kunde; <c>null</c> ohne vollständiges Fenster (ganzer Tag).</summary>
    public static (TimeOnly From, TimeOnly To)? WindowOf(OrderTaskAssignment assignment)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        return Window(assignment.DepotTimeFrom, assignment.DepotTimeTo) ?? Window(assignment.CustomerTimeFrom, assignment.CustomerTimeTo);
    }

    /// <summary>Ein Fenster aus zwei Zeiten; <c>null</c>, wenn eine fehlt oder «bis» nicht nach «von» liegt.</summary>
    public static (TimeOnly From, TimeOnly To)? Window(TimeOnly? from, TimeOnly? to) =>
        from is { } start && to is { } end && end > start ? (start, end) : null;

    /// <summary>
    /// Schneiden sich zwei Belegungen? Die Tage schneiden sich, und die Zeitfenster schneiden sich
    /// (ein fehlendes Fenster ist der ganze Tag; Fenster, die sich nur berühren, schneiden sich nicht).
    /// </summary>
    public static bool Overlaps(
        DateOnly firstFrom,
        DateOnly firstTo,
        (TimeOnly From, TimeOnly To)? firstWindow,
        DateOnly secondFrom,
        DateOnly secondTo,
        (TimeOnly From, TimeOnly To)? secondWindow)
    {
        if (firstFrom > secondTo || secondFrom > firstTo)
        {
            return false;
        }

        if (firstWindow is not { } first || secondWindow is not { } second)
        {
            return true;
        }

        return first.From < second.To && second.From < first.To;
    }

    /// <summary>Schneidet die Zuteilung den Zeitraum und das Fenster der Anfrage?</summary>
    public static bool Overlaps(OrderTaskAssignment assignment, DateOnly from, DateOnly to, (TimeOnly From, TimeOnly To)? window)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        return Overlaps(assignment.DateFrom, assignment.DateTo, WindowOf(assignment), from, to, window);
    }
}

/// <summary>Gemeinsame Prüfungen der Befehle an Zuteilungen.</summary>
internal static class OrderAssignmentSupport
{
    public static NotFoundError AssignmentNotFound(Guid id) => new("Zuteilung", id);

    public static BusinessRuleError Rule(string rule, string message) => OrderTaskSupport.Rule(rule, message);

    /// <summary>Die Zuteilung gehört zur Etappe und ist nicht gelöscht.</summary>
    public static async Task<Result<OrderTaskAssignment>> LoadAsync(
        IOrderTaskAssignmentRepository assignments,
        OrderTask task,
        Guid assignmentId,
        CancellationToken cancellationToken)
    {
        var assignment = await assignments.GetByIdAsync(OrderTaskAssignmentId.From(assignmentId), cancellationToken).ConfigureAwait(false);
        return assignment is null || assignment.IsDeleted || assignment.TaskId != task.Id
            ? Result.Fail<OrderTaskAssignment>(AssignmentNotFound(assignmentId))
            : Result.Ok(assignment);
    }

    /// <summary>
    /// Andere Zuteilungen derselben Ressource, die Zeitraum und Fenster schneiden (Warnung, Entwurf
    /// 5.5). Die Zuteilung selbst zählt nicht.
    /// </summary>
    public static async Task<IReadOnlyList<BusyResourceDto>> OverlapsAsync(
        IOrderTaskAssignmentRepository assignments,
        OrderTaskAssignment assignment,
        CancellationToken cancellationToken)
    {
        var window = AssignmentOccupancy.WindowOf(assignment);
        var busy = await assignments.ListBusyAsync(assignment.DateFrom, assignment.DateTo, assignment.ResourceKind, cancellationToken).ConfigureAwait(false);
        return busy
            .Where(other => other.Id != assignment.Id && !other.IsDeleted && other.ResourceId == assignment.ResourceId)
            .Where(other => AssignmentOccupancy.Overlaps(other, assignment.DateFrom, assignment.DateTo, window))
            .Select(other => other.ToBusy())
            .ToList();
    }
}
