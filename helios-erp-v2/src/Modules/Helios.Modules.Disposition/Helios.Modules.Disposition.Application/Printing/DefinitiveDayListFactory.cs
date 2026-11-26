using Helios.Shared.Application.Printing;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// «Disposition definitiv» (Liste 2; Original <c>DispoDefinitiv.lst</c> über
/// <c>usp_ORDE_LL_SchedulingDone</c>, <c>clsOrder.cs:292-326</c>).
/// </summary>
/// <remarks>
/// Filter wie die Prozedur (<c>:206-217</c>, <c>:614</c>): Etappen des Tages mit Status ab 25 und mit
/// Zeit; Zuteilungen nur disponierte (<c>IsScheduled = 1</c>, <c>:308</c>, <c>:340</c>, <c>:372</c>).
/// Reihenfolge: Datum, Depot-Zeit «von», Auftragsnummer (<c>:616</c>). Spalten: Auftrag
/// (<c>strRowHeader</c> mit Standort) · Datum, Zeit, Adressen (<c>strTooltip</c>) · Bedarf und Angaben
/// (<c>strTooltipTask</c>) · Ressourcen (<c>tblRecource</c>: Funktion, Name, Zeit). Keine Gruppierung.
/// </remarks>
public static class DefinitiveDayListFactory
{
    /// <summary>Baut die Liste.</summary>
    public static DispositionListDocument Build(DispositionListData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var rows = Select(data.Tasks)
            .Select(task => ProposalListFactory.TaskRow(task, task.Assignments.Where(assignment => assignment.IsScheduled), withState: false))
            .ToList();
        if (rows.Count == 0)
        {
            rows.Add(new PrintTableRow([DispositionListLayout.NoEntries]));
        }

        return DispositionListLayout.Compose(
            data,
            $"Disposition definitiv vom {DispositionListFormat.Date(data.DateFrom)}",
            DispositionListLayout.Landscape,
            [new PrintTable(ProposalListFactory.TaskColumns, rows)]);
    }

    /// <summary>Disponierte Etappen mit Zeit, nach Datum, Depot-Zeit und Auftragsnummer.</summary>
    internal static IEnumerable<ListTask> Select(IEnumerable<ListTask> tasks) =>
        tasks.Where(task => task.IsScheduled && task.IsTimed)
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.StartTime)
            .ThenBy(task => task.OrderNumber)
            .ThenBy(task => task.TaskNumber);
}
