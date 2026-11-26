using Helios.Shared.Application.Printing;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// «Wunschpersonen und Wunschfahrzeuge» (Liste 6; Original <c>DispoWunschliste.lst</c> über
/// <c>usp_ORDE_LL_WishResourceList</c>, <c>clsOrder.cs:330-357</c>).
/// </summary>
/// <remarks>
/// Zwei Tabellen wie die Prozedur (<c>tblWishEmployee</c>, <c>tblWishVehicle</c>): Zuteilungen mit
/// Kennzeichen «Wunsch» am Tag, auf Etappen «In Disposition anzeigen» des Bereichs, in jedem Status.
/// Spalten (<c>:31-41</c>): Dossier-Nr. · Auftrag (Nr. und Etappe) · Kunde · Wunschperson bzw.
/// Wunschfahrzeug · Zeit. Reihenfolge: Dossier-Nr., Auftragsnummer, Etappe (<c>:53</c>).
/// Agenturmitarbeiter zählen zu den Personen, Agenturfahrzeuge zu den Fahrzeugen.
/// </remarks>
public static class WishListFactory
{
    /// <summary>Baut die Liste.</summary>
    public static DispositionListDocument Build(DispositionListData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var wishes = Wishes(data.Tasks, data.DateFrom);
        var blocks = new List<PrintBlock>
        {
            new PrintHeading("Wunschpersonen", 2),
            Table("Wunschperson", wishes.Where(wish => !wish.Assignment.IsVehicle)),
            new PrintHeading("Wunschfahrzeuge", 2),
            Table("Wunschfahrzeug", wishes.Where(wish => wish.Assignment.IsVehicle)),
        };
        return DispositionListLayout.Compose(
            data,
            $"Wunschpersonen / Fahrzeuge vom {DispositionListFormat.Date(data.DateFrom)}",
            DispositionListLayout.Portrait,
            blocks);
    }

    /// <summary>Wünsche des Tages nach Dossier-Nr., Auftragsnummer, Etappe und Name.</summary>
    internal static List<(ListTask Task, ListAssignment Assignment)> Wishes(IEnumerable<ListTask> tasks, DateOnly day) =>
        tasks.SelectMany(task => task.Assignments
                .Where(assignment => assignment.IsWish && assignment.DateFrom <= day && (assignment.DateTo ?? assignment.DateFrom) >= day)
                .Select(assignment => (Task: task, Assignment: assignment)))
            .OrderBy(wish => wish.Task.DossierNumber ?? long.MaxValue)
            .ThenBy(wish => wish.Task.OrderNumber)
            .ThenBy(wish => wish.Task.TaskNumber)
            .ThenBy(wish => wish.Assignment.ResourceName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static PrintTable Table(string resourceHeader, IEnumerable<(ListTask Task, ListAssignment Assignment)> wishes)
    {
        var rows = wishes.Select(wish => new PrintTableRow(
        [
            DispositionListFormat.DossierNumber(wish.Task.DossierNumber),
            DispositionListFormat.TaskLabel(wish.Task.OrderNumber, wish.Task.TaskNumber),
            DispositionListLayout.Clean(wish.Task.CustomerName),
            DispositionListLayout.Clean(wish.Assignment.ResourceName),
            DispositionListFormat.TimeRange(
                wish.Assignment.TimeFrom ?? wish.Task.StartTime,
                wish.Assignment.TimeFrom is null ? wish.Task.DepotTimeTo ?? wish.Task.CustomerTimeTo : wish.Assignment.TimeTo),
        ])).ToList();
        if (rows.Count == 0)
        {
            rows.Add(new PrintTableRow([DispositionListLayout.NoEntries]));
        }

        return new PrintTable(
            [new("Dossier-Nr.", 26), new("Auftrag", 28), new("Kunde", 0), new(resourceHeader, 52), new("Zeit", 24)],
            rows);
    }
}
