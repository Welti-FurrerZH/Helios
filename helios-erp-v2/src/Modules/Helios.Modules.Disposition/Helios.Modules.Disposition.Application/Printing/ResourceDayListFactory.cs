using System.Globalization;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// «Disposition definitiv Mitarbeiter/Fahrzeug Einsatz pro Tag» (Liste 9; Original
/// <c>DispoDefinitivRessourcen.lst</c> über <c>usp_ORDE_LL_InitOrderTaskResourceList</c>, Dialog
/// Bereich und Datum, <c>clsOrder.cs:465-520</c>).
/// </summary>
/// <remarks>
/// <para>
/// Filter wie die Prozedur (<c>:72-79</c>): disponierte Zuteilungen (<c>IsScheduled = 1</c>) auf
/// Etappen des Bereichs am Tag mit Status ab 25. Eine Zeile je Mitarbeiter; die Fahrzeuge der
/// Etappe stehen zusammengezogen auf ihrer ersten Zeile, Kunde und «Dossier / Auftrag» ebenfalls
/// nur dort (<c>:101-131</c>, <c>:168-232</c>). Zwei Gruppen nach Beginn der Zuteilung: «Vormittag»
/// (vor 12:00) und «Nachmittag» (<c>tblOrderTaskResource1/2</c>, <c>:150-166</c>). Reihenfolge: früheste
/// Zeit der Etappe, Auftragsnummer (<c>:316</c>). Spalten (<c>:30-44</c>): Kunde / Auftrag ·
/// Mitarbeiter / Funktion · Fahrzeuge · Zeit · Dauer (Stunden) · Mobil. Darunter die Mitarbeiter des
/// Bereichs, die am Tag für einen anderen Bereich arbeiten (<c>:327-339</c>).
/// </para>
/// <para>
/// Berichtigt: Eine Etappe, der nur Fahrzeuge zugeteilt sind, fehlt im Original; hier steht sie mit
/// einer Zeile ohne Mitarbeiter. «Mobil» ist die in der Tafel an der Zuteilung erfasste Nummer.
/// </para>
/// </remarks>
public static class ResourceDayListFactory
{
    /// <summary>Titel der ersten Gruppe.</summary>
    public const string Morning = "Vormittag";

    /// <summary>Titel der zweiten Gruppe.</summary>
    public const string Afternoon = "Nachmittag";

    private static readonly IReadOnlyList<PrintTableColumn> _columns =
    [
        new("Kunde / Auftrag", 70),
        new("Mitarbeiter / Funktion", 0),
        new("Fahrzeuge", 60),
        new("Zeit", 24),
        new("Dauer (h)", 18, PrintAlignment.Right),
        new("Mobil", 32),
    ];

    /// <summary>Eine Zeile der Liste vor der Darstellung.</summary>
    internal sealed record Line(ListTask Task, ListAssignment? Person, TimeOnly? TimeFrom, TimeOnly? TimeTo, TimeOnly? TaskStart);

    /// <summary>Baut die Liste.</summary>
    public static DispositionListDocument Build(DispositionListData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var lines = Lines(data.Tasks);
        var rows = new List<PrintTableRow>();
        AddGroup(rows, Morning, lines.Where(line => IsMorning(line.TimeFrom)).ToList());
        AddGroup(rows, Afternoon, lines.Where(line => !IsMorning(line.TimeFrom)).ToList());

        var blocks = new List<PrintBlock> { new PrintTable(_columns, rows) };
        if (data.OutsideJobs.Count > 0)
        {
            blocks.Add(new PrintHeading("Mitarbeiter des Bereichs im Einsatz für andere Bereiche", 2));
            blocks.Add(new PrintTable(
                [new("Mitarbeiter", 90), new("Zeit", 0)],
                data.OutsideJobs
                    .OrderBy(job => job.StaffName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(job => job.TimeFrom ?? TimeOnly.MinValue)
                    .Select(job => new PrintTableRow(
                    [
                        DispositionListLayout.Clean(job.StaffName),
                        job.TimeFrom is null && job.TimeTo is null ? "ganzer Tag" : DispositionListFormat.TimeRange(job.TimeFrom, job.TimeTo),
                    ]))
                    .ToList()));
        }

        return DispositionListLayout.Compose(
            data,
            $"Mitarbeiter- und Fahrzeugeinsatz vom {DispositionListFormat.Date(data.DateFrom)}",
            DispositionListLayout.Landscape,
            blocks);
    }

    /// <summary>Vor 12:00 oder ohne Zeit: Vormittag (Original: 00:00 zählt zum Vormittag).</summary>
    internal static bool IsMorning(TimeOnly? time) => time is not { } value || value < DispositionListRules.Noon;

    /// <summary>
    /// Zeilen aller disponierten Etappen: je disponierte Person eine, ohne Person eine für die
    /// Fahrzeuge; geordnet nach frühester Zeit der Etappe, Auftragsnummer, Etappe, Zeit und Name.
    /// </summary>
    internal static List<Line> Lines(IEnumerable<ListTask> tasks)
    {
        var lines = new List<Line>();
        foreach (var task in tasks.Where(task => task.IsScheduled))
        {
            var scheduled = task.Assignments.Where(assignment => assignment.IsScheduled).ToList();
            if (scheduled.Count == 0)
            {
                continue;
            }

            var taskStart = scheduled.Min(assignment => assignment.TimeFrom ?? task.StartTime);
            var persons = scheduled.Where(assignment => !assignment.IsVehicle).ToList();
            if (persons.Count == 0)
            {
                lines.Add(new Line(task, null, taskStart, task.DepotTimeTo, taskStart));
                continue;
            }

            lines.AddRange(persons.Select(person => person.TimeFrom is null && person.TimeTo is null
                ? new Line(task, person, task.DepotTimeFrom, task.DepotTimeTo, taskStart)
                : new Line(task, person, person.TimeFrom, person.TimeTo, taskStart)));
        }

        return lines
            .OrderBy(line => line.TaskStart ?? TimeOnly.MinValue)
            .ThenBy(line => line.Task.OrderNumber)
            .ThenBy(line => line.Task.TaskNumber)
            .ThenBy(line => line.TimeFrom ?? TimeOnly.MinValue)
            .ThenBy(line => line.Person?.FunctionSort ?? 0)
            .ThenBy(line => line.Person?.ResourceName ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void AddGroup(List<PrintTableRow> rows, string title, List<Line> lines)
    {
        rows.Add(new PrintTableRow([string.Create(CultureInfo.InvariantCulture, $"{title} ({lines.Count})")], PrintRowStyle.GroupHeader));
        if (lines.Count == 0)
        {
            rows.Add(new PrintTableRow([DispositionListLayout.NoEntries]));
            return;
        }

        Guid? previousTask = null;
        foreach (var line in lines)
        {
            var first = previousTask != line.Task.TaskId;
            previousTask = line.Task.TaskId;
            var person = line.Person;
            rows.Add(new PrintTableRow(
            [
                first ? TaskCell(line.Task) : string.Empty,
                person is null ? string.Empty : PersonCell(person),
                first ? VehiclesCell(line.Task) : string.Empty,
                DispositionListFormat.TimeRange(line.TimeFrom, line.TimeTo),
                DispositionListFormat.Hours(line.TimeFrom, line.TimeTo),
                DispositionListLayout.Clean(person?.Mobile),
            ]));
        }
    }

    /// <summary>Kunde, darunter «Dossier / Auftrag» (Original <c>strCustomerName</c> + Zeilenumbruch + <c>strOrderNo</c>).</summary>
    internal static string TaskCell(ListTask task)
    {
        var dossier = DispositionListFormat.DossierNumber(task.DossierNumber);
        var label = DispositionListFormat.TaskLabel(task.OrderNumber, task.TaskNumber);
        var number = dossier.Length > 0 ? $"{dossier} / {label}" : label;
        var customer = DispositionListLayout.Clean(task.CustomerName);
        return customer.Length > 0 ? $"{customer}\n{number}" : number;
    }

    /// <summary>«Name / Funktion» (Original <c>udf_EMPL_Name + ' / ' + udf_EMPL_FunctionName</c>).</summary>
    internal static string PersonCell(ListAssignment person)
    {
        var name = DispositionListLayout.Clean(person.ResourceName).Length > 0 ? DispositionListLayout.Clean(person.ResourceName) : "(unbekannt)";
        var function = DispositionListLayout.Clean(person.FunctionName);
        return (function.Length > 0 ? $"{name} / {function}" : name) + (person.IsLeader ? " (Teamleiter)" : string.Empty);
    }

    private static string VehiclesCell(ListTask task) =>
        string.Join(", ", task.Assignments
            .Where(assignment => assignment.IsScheduled && assignment.IsVehicle)
            .OrderBy(assignment => assignment.ResourceName, StringComparer.OrdinalIgnoreCase)
            .Select(assignment => DispositionListLayout.Clean(assignment.ResourceName))
            .Where(name => name.Length > 0));
}
