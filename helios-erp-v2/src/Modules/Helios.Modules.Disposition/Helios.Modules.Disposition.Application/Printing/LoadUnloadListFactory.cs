using Helios.Shared.Application.Printing;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// «Lade- Abladeliste» (Liste 7; Original <c>DispoLadeAbladeliste.lst</c> über
/// <c>usp_ORDE_LL_SchedulingLoadCityUnloadCity</c>, Dialog «Datum wählen» mit Datum von/bis,
/// <c>clsOrder.cs:360-402</c>).
/// </summary>
/// <remarks>
/// Filter wie die Prozedur (<c>:57-66</c>): Etappen «In Disposition anzeigen» des Bereichs, deren
/// «Datum von» im Zeitraum liegt, in jedem Status; eine Zeile je Adresse (Etappen ohne Adresse
/// fehlen). Gruppiert je Tag (<c>Rel_Order</c> über <c>dtmDateFrom</c>). Reihenfolge: Datum,
/// Auftragsnummer, Etappe, Reihenfolge der Adressen. Spalten (<c>:44-56</c>): Zeit (Kundenzeit) ·
/// Dossier-Nr. · Auftrag · Kunde · Art (Laden/Abladen) · Firma, Name · Adresse · PLZ · Ort.
/// </remarks>
public static class LoadUnloadListFactory
{
    private static readonly IReadOnlyList<PrintTableColumn> _columns =
    [
        new("Zeit", 22),
        new("Dossier-Nr.", 26),
        new("Auftrag", 27),
        new("Kunde", 42),
        new("Art", 18),
        new("Firma, Name", 0),
        new("Adresse", 48),
        new("PLZ", 13),
        new("Ort", 34),
    ];

    /// <summary>Baut die Liste.</summary>
    public static DispositionListDocument Build(DispositionListData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var to = data.DateTo ?? data.DateFrom;
        var rows = new List<PrintTableRow>();
        foreach (var day in Select(data.Tasks, data.DateFrom, to).GroupBy(task => task.DateFrom))
        {
            rows.Add(new PrintTableRow([DispositionListFormat.DateWithWeekday(day.Key)], PrintRowStyle.GroupHeader));
            foreach (var task in day)
            {
                rows.AddRange(task.Addresses.Select(address => new PrintTableRow(
                [
                    DispositionListFormat.TimeRange(task.CustomerTimeFrom, task.CustomerTimeTo),
                    DispositionListFormat.DossierNumber(task.DossierNumber),
                    DispositionListFormat.TaskLabel(task.OrderNumber, task.TaskNumber),
                    DispositionListLayout.Clean(task.CustomerName),
                    address.IsLoading ? "Laden" : "Abladen",
                    string.Join(", ", new[] { DispositionListLayout.Clean(address.Company), DispositionListLayout.Clean(address.Name) }.Where(part => part.Length > 0)),
                    DispositionListLayout.Clean(address.Street),
                    DispositionListLayout.Clean(address.Zip),
                    DispositionListLayout.Clean(address.City),
                ])));
            }
        }

        if (rows.Count == 0)
        {
            rows.Add(new PrintTableRow([DispositionListLayout.NoEntries]));
        }

        return DispositionListLayout.Compose(
            data,
            $"Lade- / Abladeliste {DispositionListFormat.DateRange(data.DateFrom, to)}",
            DispositionListLayout.Landscape,
            [new PrintTable(_columns, rows)]);
    }

    /// <summary>Etappen mit Adressen und «Datum von» im Zeitraum, nach Datum, Auftragsnummer und Etappe.</summary>
    internal static IEnumerable<ListTask> Select(IEnumerable<ListTask> tasks, DateOnly from, DateOnly to) =>
        tasks.Where(task => task.DateFrom >= from && task.DateFrom <= to && task.Addresses.Count > 0)
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.OrderNumber)
            .ThenBy(task => task.TaskNumber);
}
