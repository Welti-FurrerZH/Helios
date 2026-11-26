using System.Globalization;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// «Auftragsliste» (Liste 3, auch «Drucken» der Planung; Original <c>AuftragslisteAlle.lst</c> über
/// <c>usp_ORDE_LL_SchedulingOrderList</c>, <c>clsOrder.PrintPlanning</c>, <c>clsOrder.cs:50-188</c>).
/// </summary>
/// <remarks>
/// <para>
/// Filter wie die Prozedur (<c>:98-105</c>, <c>:186-194</c>): Etappen «In Disposition anzeigen» des
/// Bereichs, deren Ausführungsdatum im Zeitraum liegt, in jedem Status. Gruppen (<c>tblSort</c>):
/// «Aufträge mit Datum und Zeit Angaben», «Aufträge ohne Zeit Angaben». Reihenfolge nach
/// <c>@intSort</c>: 1 Datum, Zeit, Auftragsnummer; 2 Auftragsnummer, Datum, Zeit (<c>:389-391</c>).
/// Spalten: Auftrag (<c>strRowHeader</c> mit Bedarf) · Datum, Zeit, Adressen (<c>strTooltip</c>) ·
/// Angaben (<c>strTooltipTask</c>) · Status.
/// </para>
/// <para>
/// Nicht gebaut: die Auswahl nach Erfassungs- oder Mutationsdatum (<c>@intDateSelect</c> 2, 3), der
/// Filter auf einen Kunden und die Spalte «Transportgut» (<c>strCargo</c>) – der Port des Auftrags
/// liefert sie nicht.
/// </para>
/// </remarks>
public static class OrderListFactory
{
    /// <summary>Titel der ersten Gruppe (Wortlaut des Originals).</summary>
    public const string TimedGroup = "Aufträge mit Datum und Zeit Angaben";

    /// <summary>Titel der zweiten Gruppe (Wortlaut des Originals).</summary>
    public const string UntimedGroup = "Aufträge ohne Zeit Angaben";

    private static readonly IReadOnlyList<PrintTableColumn> _columns =
    [
        new("Auftrag", 82),
        new("Datum, Zeit, Adressen", 82),
        new("Angaben", 0),
        new("Status", 16, PrintAlignment.Right),
    ];

    /// <summary>Baut die Liste.</summary>
    public static DispositionListDocument Build(DispositionListData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var rows = new List<PrintTableRow>();
        AddGroup(rows, TimedGroup, Sorted(data.Tasks.Where(task => task.IsTimed), data.Sort));
        AddGroup(rows, UntimedGroup, Sorted(data.Tasks.Where(task => !task.IsTimed), data.Sort));

        var range = $"{DispositionListFormat.Date(data.DateFrom)} bis {DispositionListFormat.Date(data.DateTo ?? data.DateFrom)}";
        var sort = data.Sort == DispositionListSort.ByOrderNumber ? "nach Auftrags-Nr., Datum" : "nach Datum, Auftrags-Nr.";
        return DispositionListLayout.Compose(
            data,
            "Auftragsliste Alle",
            DispositionListLayout.Landscape,
            [new PrintTable(_columns, rows)],
            $"Aufträge selektiert nach Ausführungsdatum vom: {range}   ·   Sortierung: {sort}");
    }

    /// <summary>Reihenfolge nach <c>@intSort</c>.</summary>
    internal static List<ListTask> Sorted(IEnumerable<ListTask> tasks, DispositionListSort sort) =>
        sort == DispositionListSort.ByOrderNumber
            ? tasks.OrderBy(task => task.OrderNumber).ThenBy(task => task.DateFrom).ThenBy(task => task.StartTime).ThenBy(task => task.TaskNumber).ToList()
            : tasks.OrderBy(task => task.DateFrom).ThenBy(task => task.StartTime).ThenBy(task => task.OrderNumber).ThenBy(task => task.TaskNumber).ToList();

    private static void AddGroup(List<PrintTableRow> rows, string title, List<ListTask> tasks)
    {
        rows.Add(new PrintTableRow([string.Create(CultureInfo.InvariantCulture, $"{title} ({tasks.Count})")], PrintRowStyle.GroupHeader));
        if (tasks.Count == 0)
        {
            rows.Add(new PrintTableRow([DispositionListLayout.NoEntries]));
            return;
        }

        foreach (var task in tasks)
        {
            var demand = DispositionListLayout.DemandText(task.Demand);
            var order = DispositionListLayout.OrderCell(task);
            rows.Add(new PrintTableRow(
            [
                demand.Length > 0 ? $"{order}\n{demand}" : order,
                DispositionListLayout.TimeCell(task),
                DispositionListLayout.DetailsCell(task with { Demand = [] }),
                task.Status.ToString(CultureInfo.InvariantCulture),
            ]));
        }
    }
}
