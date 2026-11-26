using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Domain.Feedback;

/// <summary>
/// Vorschlag einer Ist-Zeile aus einer Zuteilung der Disposition (RF-25): Stunden und Kilometer 0,
/// Zeit = Depot-Zeit der Zuteilung.
/// </summary>
public sealed record ProposedResource(
    OrderTaskAssignmentId AssignmentId,
    int ResourceKind,
    Guid ResourceId,
    Guid? FunctionId,
    DateOnly DateFrom,
    DateOnly DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo);

/// <summary>Vorschlag der Ist-Zeilen einer Etappe aus ihren Zuteilungen (RF-25). Rein.</summary>
/// <remarks>Fundstelle: <c>usp_ORDE_InitPostOrder.sql:426-470</c>, <c>:663-669</c>.</remarks>
public static class TaskReportProposal
{
    /// <summary>
    /// RF-25: Jede nicht gelöschte Zuteilung, zu der es noch keine Ist-Zeile gibt, wird ein Vorschlag.
    /// </summary>
    /// <remarks>
    /// Eine Zuteilung hat eine Ist-Zeile, wenn eine gespeicherte Zeile auf sie zeigt
    /// (<c>AssignmentId</c>) oder dieselbe Ressource (Art <b>und</b> Id) nennt. Je Ressource bleibt
    /// ein Vorschlag (die erste Zuteilung in der übergebenen Reihenfolge). Berichtigt F-Rm-07: Das
    /// Original vergleicht nur die Nummer der Ressource, sodass sich ein Mitarbeiter und ein Fahrzeug
    /// mit gleicher Nummer in derselben Etappe verdrängen. Es wird nichts gespeichert und kein
    /// Schlüssel reserviert (berichtigt F-Rm-08).
    /// </remarks>
    /// <param name="assignments">Die Zuteilungen einer Etappe.</param>
    /// <param name="saved">Die gespeicherten Ist-Zeilen derselben Etappe.</param>
    public static IReadOnlyList<ProposedResource> Build(
        IReadOnlyList<OrderTaskAssignment> assignments,
        IReadOnlyCollection<OrderTaskReportResource> saved)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        ArgumentNullException.ThrowIfNull(saved);

        var coveredAssignments = new HashSet<OrderTaskAssignmentId>();
        var coveredResources = new HashSet<(int Kind, Guid ResourceId)>();
        foreach (var row in saved)
        {
            if (row.IsDeleted)
            {
                continue;
            }

            if (row.AssignmentId is { } assignmentId)
            {
                coveredAssignments.Add(assignmentId);
            }

            coveredResources.Add((row.ResourceKind, row.ResourceId));
        }

        var proposals = new List<ProposedResource>();
        foreach (var assignment in assignments)
        {
            if (assignment.IsDeleted
                || coveredAssignments.Contains(assignment.Id)
                || !coveredResources.Add((assignment.ResourceKind, assignment.ResourceId)))
            {
                continue;
            }

            proposals.Add(new ProposedResource(
                assignment.Id,
                assignment.ResourceKind,
                assignment.ResourceId,
                assignment.FunctionId,
                assignment.DateFrom,
                assignment.DateTo,
                assignment.DepotTimeFrom,
                assignment.DepotTimeTo));
        }

        return proposals;
    }
}
