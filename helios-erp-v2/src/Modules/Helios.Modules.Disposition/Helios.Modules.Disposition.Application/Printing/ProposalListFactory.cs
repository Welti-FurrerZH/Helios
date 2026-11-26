using System.Globalization;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// «Disposition Vorschlag» (Listen 1, 5, 4; Original <c>DispoVorschlag.lst</c> über
/// <c>usp_ORDE_Scheduling</c>, <c>clsOrder.cs:222-289</c>): der gespeicherte Stand der Tafel.
/// </summary>
/// <remarks>
/// <para>
/// Spalten (Datensatz <c>tblOrder</c>/<c>tblOrderOverlapped</c>: <c>strRowHeader</c>,
/// <c>strTooltip</c>, <c>strTooltipTask</c>; <c>tblOrderResource</c>): Auftrag · Datum, Zeit, Adressen ·
/// Bedarf und Angaben · Ressourcen. Gruppen: «Aufträge mit Zeitangaben» in der Reihenfolge der
/// Tafel (R-04), «Aufträge ohne Zeitangaben» (Liste ohne Zeit, R-03) nach Datum und Auftragsnummer.
/// Liste 5 zeigt nur die erste, Liste 4 nur die zweite Gruppe (Original: die andere Tabelle wird
/// ausgeblendet). Darunter die Ausfälle des Tages (<c>tblRecourceLeave</c>) mit der Art der Absenz.
/// </para>
/// <para>
/// Gezeigt werden alle Zuteilungen, Wünsche bezeichnet. Den automatischen Besetzungsvorschlag gibt es
/// noch nicht (Entwurf 5.9); die Liste zeigt bis dahin den Ist-Stand.
/// </para>
/// </remarks>
public static class ProposalListFactory
{
    /// <summary>Titel der ersten Gruppe.</summary>
    public const string TimedGroup = "Aufträge mit Zeitangaben";

    /// <summary>Titel der zweiten Gruppe.</summary>
    public const string UntimedGroup = "Aufträge ohne Zeitangaben";

    internal static readonly IReadOnlyList<PrintTableColumn> TaskColumns =
    [
        new("Auftrag", 68),
        new("Datum, Zeit, Adressen", 68),
        new("Bedarf und Angaben", 0),
        new("Ressourcen", 68),
    ];

    /// <summary>Baut die Liste.</summary>
    public static DispositionListDocument Build(DispositionListData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var withTimed = data.Kind is not DispositionListKind.ProposalUntimed;
        var withUntimed = data.Kind is not DispositionListKind.ProposalTimed;

        var rows = new List<PrintTableRow>();
        if (withTimed)
        {
            var timed = DispositionListLayout.InBoardOrder(data.Tasks.Where(task => task.IsTimed)).ToList();
            AddGroup(rows, TimedGroup, timed);
        }

        if (withUntimed)
        {
            AddGroup(rows, UntimedGroup, UntimedTasks(data));
        }

        var blocks = new List<PrintBlock> { new PrintTable(TaskColumns, rows) };
        blocks.AddRange(AbsenceBlocks(data.Absences));

        var subtitle = data.Kind switch
        {
            DispositionListKind.ProposalTimed => "nur mit Zeitangaben",
            DispositionListKind.ProposalUntimed => "nur ohne Zeitangaben",
            _ => string.Empty,
        };
        return DispositionListLayout.Compose(
            data,
            $"Disposition Vorschlag vom {DispositionListFormat.Date(data.DateFrom)}",
            DispositionListLayout.Landscape,
            blocks,
            subtitle);
    }

    /// <summary>
    /// Etappen ohne Zeit: die Liste ohne Zeit der Tafel, dazu Etappen des Tages ohne Zeit, die dort
    /// fehlen (z. B. schon disponierte); jede einmal, älteste zuerst.
    /// </summary>
    internal static List<ListTask> UntimedTasks(DispositionListData data) =>
        data.UntimedTasks.Concat(data.Tasks)
            .Where(task => !task.IsTimed)
            .GroupBy(task => task.TaskId)
            .Select(group => group.First())
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.OrderNumber)
            .ThenBy(task => task.TaskNumber)
            .ToList();

    /// <summary>Eine Zeile je Etappe: Auftrag, Zeit und Adressen, Bedarf und Angaben, Ressourcen.</summary>
    internal static PrintTableRow TaskRow(ListTask task, IEnumerable<ListAssignment> assignments, bool withState) =>
        new(
        [
            DispositionListLayout.OrderCell(task, withState),
            DispositionListLayout.TimeCell(task),
            DispositionListLayout.DetailsCell(task),
            DispositionListLayout.ResourcesCell(assignments, task),
        ]);

    /// <summary>Tabelle der Ausfälle: Mitarbeiter, dann Fahrzeuge, je nach Name und Beginn; leer ohne Ausfälle.</summary>
    internal static IReadOnlyList<PrintBlock> AbsenceBlocks(IReadOnlyList<ListAbsence> absences)
    {
        if (absences.Count == 0)
        {
            return [];
        }

        var rows = new List<PrintTableRow>();
        foreach (var group in absences.GroupBy(absence => absence.IsVehicle).OrderBy(group => group.Key))
        {
            rows.Add(new PrintTableRow([group.Key ? "Fahrzeuge" : "Mitarbeiter"], PrintRowStyle.GroupHeader));
            rows.AddRange(group
                .OrderBy(absence => absence.ResourceName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(absence => absence.TimeFrom ?? TimeOnly.MinValue)
                .Select(absence => new PrintTableRow(
                [
                    DispositionListLayout.Clean(absence.ResourceName),
                    absence.TimeFrom is null && absence.TimeTo is null
                        ? "ganzer Tag"
                        : DispositionListFormat.TimeRange(absence.TimeFrom, absence.TimeTo),
                    DispositionListLayout.Clean(absence.LeaveTypeName).Length > 0 ? DispositionListLayout.Clean(absence.LeaveTypeName) : "Ausfall",
                ])));
        }

        return
        [
            new PrintHeading("Ausfälle", 2),
            new PrintTable([new("Ressource", 90), new("Zeit", 30), new("Art", 0)], rows),
        ];
    }

    private static void AddGroup(List<PrintTableRow> rows, string title, IReadOnlyList<ListTask> tasks)
    {
        rows.Add(new PrintTableRow([string.Create(CultureInfo.InvariantCulture, $"{title} ({tasks.Count})")], PrintRowStyle.GroupHeader));
        if (tasks.Count == 0)
        {
            rows.Add(new PrintTableRow([DispositionListLayout.NoEntries]));
            return;
        }

        rows.AddRange(tasks.Select(task => TaskRow(task, task.Assignments, withState: true)));
    }
}
