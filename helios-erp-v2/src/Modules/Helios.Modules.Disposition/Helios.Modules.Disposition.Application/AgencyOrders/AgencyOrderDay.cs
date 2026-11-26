using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;

namespace Helios.Modules.Disposition.Application.AgencyOrders;

/// <summary>Eine bestellte Ressource: die Zuteilung mit Etappe und Auftrag und die Agentur-Ressource dazu.</summary>
/// <param name="Entry">Zuteilung, Etappe, Auftrag und Adressen (Modul Auftrag).</param>
/// <param name="Resource">Die Agentur-Ressource (Modul Mitarbeiter).</param>
/// <param name="AgencyId">Die Agentur der Ressource.</param>
public sealed record AgencyOrderLine(DispoAgencyAssignment Entry, DispoAgencyResource Resource, Guid AgencyId);

/// <summary>Eine Etappe einer Bestellung: Quelle der Zeile im Bereich «Arbeitspapiere».</summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Nummer der Etappe.</param>
/// <param name="Label">«Nr.-A-Etappe».</param>
public sealed record AgencyOrderTask(Guid OrderId, Guid TaskId, int OrderNumber, int TaskNumber, string Label);

/// <summary>
/// Was an einem Tag in einem Dispositionsbereich bei Agenturen zu bestellen ist (R-40): die
/// Zuteilungen der Agenturmitarbeiter und Agenturfahrzeuge des Bereichs auf Etappen des Bereichs mit
/// «Datum von» = Tag und Status 25 bis 29. Nichts davon ist gespeichert; es wird je Aufruf aus den
/// Ports gebildet (das Original tat dasselbe in <c>usp_ORDE_GetTempResourceGroupPerDay</c> und
/// <c>usp_ORDE_GetTempResourceForTempGroup</c>, verbrauchte dabei aber Ids, F-07).
/// </summary>
public sealed class AgencyOrderDay
{
    private readonly ILookup<Guid, AgencyOrderLine> _byAgency;

    private AgencyOrderDay(DateOnly date, Guid departmentId, IReadOnlyList<AgencyOrderLine> lines)
    {
        Date = date;
        DepartmentId = departmentId;
        Lines = lines;
        _byAgency = lines.ToLookup(line => line.AgencyId);
    }

    public DateOnly Date { get; }

    public Guid DepartmentId { get; }

    /// <summary>Alle bestellten Ressourcen des Tages, nach Auftrag, Etappe, Art, Zeit und Nummer.</summary>
    public IReadOnlyList<AgencyOrderLine> Lines { get; }

    /// <summary>Die Agenturen mit Ressourcen an diesem Tag.</summary>
    public IReadOnlyList<Guid> AgencyIds => _byAgency.Select(group => group.Key).ToList();

    /// <summary>Die bestellten Ressourcen einer Agentur; leer, wenn sie an diesem Tag keine hat.</summary>
    public IReadOnlyList<AgencyOrderLine> LinesOf(Guid agencyId) => _byAgency[agencyId].ToList();

    /// <summary>
    /// Bildet den Tag aus den Zuteilungen des Auftrags und den Agentur-Ressourcen des Bereichs. Eine
    /// Zuteilung zählt nur, wenn ihre Ressource zum Bereich gehört (die Liste der Ressourcen ist die des
    /// Bereichs; Original seit 2021: <c>TMP.intCompDepID = OT.intSchedulingCompDepID</c>) und über eine
    /// Agentur bestellt wird (<c>AgencyId</c> gesetzt).
    /// </summary>
    public static AgencyOrderDay Build(
        DateOnly date,
        Guid departmentId,
        IEnumerable<DispoAgencyAssignment> assignments,
        IEnumerable<DispoAgencyResource> resources)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        ArgumentNullException.ThrowIfNull(resources);

        var byKey = new Dictionary<(int Kind, Guid Id), DispoAgencyResource>();
        foreach (var resource in resources)
        {
            byKey.TryAdd((resource.ResourceKind, resource.Id), resource);
        }

        var lines = new List<AgencyOrderLine>();
        foreach (var entry in assignments)
        {
            if (!DispoResourceKinds.IsAgency(entry.Assignment.ResourceKind)
                || entry.TaskDateFrom != date
                || entry.SchedulingDepartmentId != departmentId
                || !AgencyOrderSupport.IsOrderableStatus(entry.TaskStatus))
            {
                continue;
            }

            if (byKey.TryGetValue((entry.Assignment.ResourceKind, entry.Assignment.ResourceId), out var resource)
                && resource.AgencyId is { } agencyId
                && agencyId != Guid.Empty)
            {
                lines.Add(new AgencyOrderLine(entry, resource, agencyId));
            }
        }

        var ordered = lines
            .OrderBy(line => line.Entry.OrderNumber)
            .ThenBy(line => line.Entry.TaskNumber)
            .ThenBy(line => line.Entry.Assignment.ResourceKind)
            .ThenBy(line => line.Entry.Assignment.DepotTimeFrom ?? TimeOnly.MinValue)
            .ThenBy(line => line.Resource.Number)
            .ThenBy(line => line.Resource.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(line => line.Entry.Assignment.Id)
            .ToList();
        return new AgencyOrderDay(date, departmentId, ordered);
    }

    /// <summary>Die Etappen der genannten Zeilen, je Etappe einmal, nach Auftrags- und Etappennummer.</summary>
    public static IReadOnlyList<AgencyOrderTask> TasksOf(IEnumerable<AgencyOrderLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines
            .GroupBy(line => line.Entry.TaskId)
            .Select(group => group.First().Entry)
            .OrderBy(entry => entry.OrderNumber)
            .ThenBy(entry => entry.TaskNumber)
            .Select(entry => new AgencyOrderTask(
                entry.OrderId,
                entry.TaskId,
                entry.OrderNumber,
                entry.TaskNumber,
                AgencyOrderFormat.TaskLabel(entry.OrderNumber, entry.TaskNumber)))
            .ToList();
    }
}

/// <summary>Liest den <see cref="AgencyOrderDay"/> über die Ports zum Auftrag und zu den Mitarbeitern.</summary>
public sealed class AgencyOrderDayLoader(IDispositionAgencyAssignments assignments, IDispositionResourceDirectory directory)
{
    /// <summary>Liest Zuteilungen und Agentur-Ressourcen des Tages und Bereichs. Ändert nichts.</summary>
    public async Task<Result<AgencyOrderDay>> LoadAsync(DateOnly date, Guid departmentId, CancellationToken cancellationToken)
    {
        var listed = await assignments.ListAsync(date, date, departmentId, cancellationToken).ConfigureAwait(false);
        if (listed.IsFailed)
        {
            return Result.Fail<AgencyOrderDay>(listed.Errors);
        }

        IReadOnlyList<DispoAgencyResource> resources = listed.Value.Count == 0
            ? []
            : await directory.ListAgencyResourcesAsync(departmentId, date, date, cancellationToken).ConfigureAwait(false);
        return Result.Ok(AgencyOrderDay.Build(date, departmentId, listed.Value, resources));
    }
}
