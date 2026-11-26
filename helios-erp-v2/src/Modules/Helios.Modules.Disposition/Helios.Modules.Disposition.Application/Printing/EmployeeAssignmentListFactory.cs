using System.Globalization;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// «Disposition definitiv pro Mitarbeiter» («Mitarbeitereinsatzliste», Liste 8; Original
/// <c>DispoDefinitivMitarbeiter.lst</c> über <c>usp_ORDE_LL_SchedulingDoneEmployee</c>, Dialog
/// «Mitarbeiter Einsatz» mit Datum von/bis und Mitarbeiter, <c>clsOrder.cs:408-463</c>).
/// </summary>
/// <remarks>
/// <para>
/// Filter wie die Prozedur (<c>:91-103</c>): Etappen «In Disposition anzeigen» des Bereichs im
/// Zeitraum mit Status ab 25, auf denen der Mitarbeiter zugeteilt ist. Gruppiert je Mitarbeiter
/// (<c>Rel_Main</c>); Reihenfolge: Datum, Auftragsnummer (<c>:104</c>). Spalten (<c>:77-87</c>):
/// Datum (von – bis) · Zeit · Dossier-Nr. · Auftrag · Kunde · Funktion · Status.
/// </para>
/// <para>
/// Berichtigt: Ohne gewählten Mitarbeiter druckt das Original eine leere Liste (Schlüssel 0); der
/// Nachbau druckt dann alle Mitarbeiter mit Einsätzen. Gezählt werden nur disponierte Zuteilungen
/// (das Original zählt auch blosse Wünsche auf disponierten Etappen mit). Die Zeit ist die der
/// Zuteilung, ohne eigene Zeit die Depot-Zeit der Etappe (Original: immer die der Etappe); neu steht
/// die Funktion dabei.
/// </para>
/// </remarks>
public static class EmployeeAssignmentListFactory
{
    private static readonly IReadOnlyList<PrintTableColumn> _columns =
    [
        new("Datum", 34),
        new("Zeit", 22),
        new("Dossier-Nr.", 25),
        new("Auftrag", 26),
        new("Kunde", 0),
        new("Funktion", 28),
        new("Status", 12, PrintAlignment.Right),
    ];

    /// <summary>Baut die Liste.</summary>
    public static DispositionListDocument Build(DispositionListData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var to = data.DateTo ?? data.DateFrom;
        var single = data.Staff.Count == 1;
        var rows = new List<PrintTableRow>();
        foreach (var member in data.Staff)
        {
            var jobs = Jobs(data.Tasks, member.Id);
            if (jobs.Count == 0 && !single)
            {
                continue;
            }

            rows.Add(new PrintTableRow(
                [string.Create(CultureInfo.InvariantCulture, $"{DispositionListLayout.Clean(member.Name)} ({jobs.Count})")],
                PrintRowStyle.GroupHeader));
            if (jobs.Count == 0)
            {
                rows.Add(new PrintTableRow(["Keine Einsätze im Zeitraum."]));
                continue;
            }

            rows.AddRange(jobs.Select(job => new PrintTableRow(
            [
                DispositionListFormat.DateRange(job.Task.DateFrom, job.Task.DateTo),
                job.Assignment.TimeFrom is null && job.Assignment.TimeTo is null
                    ? DispositionListFormat.TimeRange(job.Task.DepotTimeFrom, job.Task.DepotTimeTo)
                    : DispositionListFormat.TimeRange(job.Assignment.TimeFrom, job.Assignment.TimeTo),
                DispositionListFormat.DossierNumber(job.Task.DossierNumber),
                DispositionListFormat.TaskLabel(job.Task.OrderNumber, job.Task.TaskNumber),
                DispositionListLayout.Clean(job.Task.CustomerName),
                DispositionListLayout.Clean(job.Assignment.FunctionName) + (job.Assignment.IsLeader ? " (TL)" : string.Empty),
                job.Task.Status.ToString(CultureInfo.InvariantCulture),
            ])));
        }

        if (rows.Count == 0)
        {
            rows.Add(new PrintTableRow([DispositionListLayout.NoEntries]));
        }

        return DispositionListLayout.Compose(
            data,
            $"Mitarbeitereinsatzliste {DispositionListFormat.DateRange(data.DateFrom, to)}",
            DispositionListLayout.Portrait,
            [new PrintTable(_columns, rows)],
            single ? $"Mitarbeiter: {DispositionListLayout.Clean(data.Staff[0].Name)}" : "alle Mitarbeiter");
    }

    /// <summary>Disponierte Einsätze eines Mitarbeiters auf disponierten Etappen, nach Datum, Zeit und Auftragsnummer.</summary>
    internal static List<(ListTask Task, ListAssignment Assignment)> Jobs(IEnumerable<ListTask> tasks, Guid staffMemberId) =>
        tasks.Where(task => task.IsScheduled)
            .SelectMany(task => task.Assignments
                .Where(assignment => assignment.ResourceKind == DispositionListRules.EmployeeKind
                    && assignment.ResourceId == staffMemberId
                    && assignment.IsScheduled)
                .Select(assignment => (Task: task, Assignment: assignment)))
            .OrderBy(job => job.Task.DateFrom)
            .ThenBy(job => job.Assignment.TimeFrom ?? job.Task.StartTime)
            .ThenBy(job => job.Task.OrderNumber)
            .ThenBy(job => job.Task.TaskNumber)
            .ToList();
}
