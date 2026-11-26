using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.Rules;

namespace Helios.Modules.Disposition.Application.Planning;

/// <summary>Eine Etappe der Planung mit ihrem Zeitfenster und ihrem Bedarf.</summary>
/// <param name="Task">Die Etappe, wie der Auftrag sie liefert.</param>
/// <param name="Detail">Einzelheiten (Adressen, Texte, Dienstleistungs-Positionen); <c>null</c>, wenn der Auftrag keine liefert.</param>
/// <param name="Window">Balken der Etappe (Depot-Zeit, sonst Kundenzeit); <c>null</c> ohne Zeit.</param>
/// <param name="Demand">Bedarf nach R-08: Dienstleistungs-Positionen und Bedarfszeilen.</param>
internal sealed record PlanningTask(DispoTask Task, DispoTaskDetail? Detail, PlanningWindow? Window, IReadOnlyList<DemandLine> Demand)
{
    /// <summary>Zustand der Etappe (Entwurf 3.4).</summary>
    public BoardTaskState State => BoardTaskStates.From(Task.Status, Task.IsLocked, Task.IsTemporarilyScheduled);

    /// <summary>Gesperrt oder weiter: Die Etappe zählt in der Restmenge über ihre Zuteilungen, nicht über ihren Bedarf (Reg. C-056).</summary>
    public bool CountsByAssignments => State is BoardTaskState.Scheduled or BoardTaskState.Beyond;
}

/// <summary>Zeitfenster einer Etappe am Tag. Ohne Ende reicht es bis zum Tagesende.</summary>
/// <param name="From">Beginn.</param>
/// <param name="To">Ende; leer = bis Tagesende.</param>
internal readonly record struct PlanningWindow(TimeOnly From, TimeOnly? To);

/// <summary>
/// Die Rechnungen der Maske «Planung» über den Datensätzen der Ports (Entwurf Disposition 4.4, 5.8;
/// Original <c>usp_ORDE_Planning</c> mit <c>usp_EMPL_GetFunctionAvailable</c>,
/// <c>usp_EMPL_GetFunctionNotAvailable</c>, <c>usp_EMPL_GetTempResourceFunctionAvailable</c>,
/// <c>usp_VEHI_GetFunctionAvailable</c>, <c>usp_VEHI_GetFunctionNotAvailable</c> und
/// <c>xsPlanningManager.cs:1302-1535</c>). Die reinen Regeln (Restmenge, Farbstufe, Tagesabschnitte,
/// Bedarf) stehen in <c>Helios.Modules.Disposition.Domain.Rules</c>; hier wird nur zusammengestellt,
/// was sie erhalten.
/// </summary>
internal static class PlanningCalculation
{
    /// <summary>Kopfstatus ohne Wahl in der Leiste: 15 bis 50 (<c>usp_ORDE_Planning.sql:94-101</c>).</summary>
    public const int DefaultStatusFrom = 15;

    /// <summary>Obere Grenze des Kopfstatus ohne Wahl.</summary>
    public const int DefaultStatusTo = 50;

    /// <summary>Funktion der Art 1 («Funktion» eines Mitarbeiters); Art 4 ist der Fahrzeugtyp.</summary>
    private const int PersonFunctionKind = 1;

    /// <summary>Mitarbeiter ab dieser Art (Typ 1012) zählen nicht zur verfügbaren Menge (<c>intType &lt; 4</c>).</summary>
    private const int FirstExcludedEmployeeType = 4;

    /// <summary>Der Kopfstatus passt zur Wahl der Leiste: genau der gewählte, ohne Wahl 15 bis 50 (R-34).</summary>
    public static bool MatchesStatus(DispoTask task, int? orderStatus)
    {
        ArgumentNullException.ThrowIfNull(task);
        return orderStatus is > 0
            ? task.OrderStatus == orderStatus
            : task.OrderStatus is >= DefaultStatusFrom and <= DefaultStatusTo;
    }

    /// <summary>
    /// Balken der Etappe: die Depot-Zeit, ohne Depot-Zeit die Kundenzeit (R-02). Ein Ende, das nicht
    /// nach dem Beginn liegt, gilt als offen.
    /// </summary>
    public static PlanningWindow? WindowOf(DispoTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (task.DepotTimeFrom is { } depotFrom)
        {
            return new PlanningWindow(depotFrom, task.DepotTimeTo is { } depotTo && depotTo > depotFrom ? depotTo : null);
        }

        return task.CustomerTimeFrom is { } customerFrom
            ? new PlanningWindow(customerFrom, task.CustomerTimeTo is { } customerTo && customerTo > customerFrom ? customerTo : null)
            : null;
    }

    /// <summary>
    /// Zeilen «Ressource»: aktive Funktionen der Art 1 und Fahrzeugtypen, Personen vor Fahrzeugen, je
    /// in der Reihenfolge der Maske «Funktion» (<c>usp_ORDE_Planning.sql:974-977</c>).
    /// </summary>
    public static IReadOnlyList<DispoFunction> FunctionRows(IEnumerable<DispoFunction> functions)
    {
        ArgumentNullException.ThrowIfNull(functions);
        return functions
            .Where(function => function.IsActive && (function.IsForVehicles || function.Kind == PersonFunctionKind))
            .OrderBy(function => function.IsForVehicles)
            .ThenBy(function => function.SortOrder)
            .ThenBy(function => function.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Der Mitarbeiter zählt zur verfügbaren Menge des Bereichs: aktiv, Art unter 4, mit Hauptfunktion.</summary>
    public static bool CountsAsAvailable(DispoStaff staff, Guid departmentId)
    {
        ArgumentNullException.ThrowIfNull(staff);
        return staff.IsActive
            && staff.DepartmentId == departmentId
            && staff.EmployeeType is not >= FirstExcludedEmployeeType
            && staff.MainFunctionId is not null;
    }

    /// <summary>Das Fahrzeug zählt zur verfügbaren Menge des Bereichs: aktiv, mit Fahrzeugtyp.</summary>
    public static bool CountsAsAvailable(DispoVehicle vehicle, Guid departmentId)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        return vehicle.IsActive && vehicle.DepartmentId == departmentId && vehicle.FunctionId is not null;
    }

    /// <summary>
    /// Verfügbare Menge je Funktion: jeder Mitarbeiter einmal bei der Funktion seiner höchsten
    /// Punktzahl, jedes Fahrzeug bei seinem Fahrzeugtyp.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> Available(IEnumerable<DispoStaff> staff, IEnumerable<DispoVehicle> vehicles, Guid departmentId)
    {
        ArgumentNullException.ThrowIfNull(staff);
        ArgumentNullException.ThrowIfNull(vehicles);

        var result = new Dictionary<Guid, decimal>();
        foreach (var functionId in staff.Where(entry => CountsAsAvailable(entry, departmentId)).Select(entry => entry.MainFunctionId!.Value)
                     .Concat(vehicles.Where(entry => CountsAsAvailable(entry, departmentId)).Select(entry => entry.FunctionId!.Value)))
        {
            result[functionId] = result.GetValueOrDefault(functionId) + 1m;
        }

        return result;
    }

    /// <summary>
    /// Abzüge je Funktion und Tag («Ausfälle/Temporär»): Absenzen der verfügbaren Mitarbeiter und
    /// Fahrzeuge (+1), Zuteilungen ohne Wunsch der gesperrten Etappen an jedem ihrer Tage im Zeitraum
    /// (+1), Agentur-Ressourcen des Bereichs an jedem Tag ihrer Gültigkeit (−1). Zusammengezählt je
    /// Funktion, Tag und Zeitfenster; was sich aufhebt, entfällt. Nur Funktionen, die eine Zeile haben.
    /// </summary>
    public static IReadOnlyList<PlanningDeductionDto> Deductions(
        DateOnly from,
        DateOnly to,
        Guid departmentId,
        IReadOnlyList<DispoFunction> rows,
        IEnumerable<DispoStaff> staff,
        IEnumerable<DispoVehicle> vehicles,
        IEnumerable<DispoAbsence> absences,
        IEnumerable<DispoAgencyResource> agencyResources,
        IEnumerable<DispoTask> lockedTasks)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(staff);
        ArgumentNullException.ThrowIfNull(vehicles);
        ArgumentNullException.ThrowIfNull(absences);
        ArgumentNullException.ThrowIfNull(agencyResources);
        ArgumentNullException.ThrowIfNull(lockedTasks);

        var order = rows.Select((function, index) => (function.Id, index)).ToDictionary(entry => entry.Id, entry => entry.index);
        var staffFunction = new Dictionary<Guid, Guid>();
        foreach (var entry in staff.Where(entry => CountsAsAvailable(entry, departmentId)))
        {
            staffFunction.TryAdd(entry.Id, entry.MainFunctionId!.Value);
        }

        var vehicleFunction = new Dictionary<Guid, Guid>();
        foreach (var entry in vehicles.Where(entry => CountsAsAvailable(entry, departmentId)))
        {
            vehicleFunction.TryAdd(entry.Id, entry.FunctionId!.Value);
        }

        var sums = new Dictionary<(Guid FunctionId, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo), decimal>();

        void Add(Guid functionId, DateOnly date, TimeOnly? timeFrom, TimeOnly? timeTo, decimal quantity)
        {
            if (date < from || date > to || !order.ContainsKey(functionId))
            {
                return;
            }

            var key = (functionId, date, timeFrom, timeTo);
            sums[key] = sums.GetValueOrDefault(key) + quantity;
        }

        foreach (var absence in absences)
        {
            var functions = DispoResourceKinds.IsVehicle(absence.ResourceKind) ? vehicleFunction : staffFunction;
            if (!DispoResourceKinds.IsAgency(absence.ResourceKind) && functions.TryGetValue(absence.ResourceId, out var functionId))
            {
                Add(functionId, absence.Date, absence.TimeFrom, absence.TimeTo, 1m);
            }
        }

        foreach (var assignment in lockedTasks.SelectMany(task => task.Assignments))
        {
            if (assignment.IsWish || assignment.FunctionId is not { } functionId)
            {
                continue;
            }

            var (timeFrom, timeTo) = assignment.DepotTimeFrom is not null || assignment.DepotTimeTo is not null
                ? (assignment.DepotTimeFrom, assignment.DepotTimeTo)
                : (assignment.CustomerTimeFrom, assignment.CustomerTimeTo);
            if (timeFrom is { } start && timeTo is { } end && end <= start)
            {
                timeTo = null;
            }

            var first = assignment.DateFrom < from ? from : assignment.DateFrom;
            var last = assignment.DateTo > to ? to : assignment.DateTo;
            for (var day = first; day <= last; day = day.AddDays(1))
            {
                Add(functionId, day, timeFrom, timeTo, 1m);
            }
        }

        foreach (var resource in agencyResources)
        {
            if (!resource.IsActive || resource.FunctionId is not { } functionId)
            {
                continue;
            }

            for (var day = from; day <= to; day = day.AddDays(1))
            {
                if (resource.IsValidOn(day))
                {
                    Add(functionId, day, null, null, -1m);
                }
            }
        }

        return sums
            .Where(entry => entry.Value != 0m)
            .OrderBy(entry => entry.Key.Date)
            .ThenBy(entry => order[entry.Key.FunctionId])
            .ThenBy(entry => entry.Key.TimeFrom ?? TimeOnly.MinValue)
            .ThenBy(entry => entry.Key.TimeTo ?? TimeOnly.MaxValue)
            .Select(entry => new PlanningDeductionDto(entry.Key.FunctionId, entry.Key.Date, entry.Key.TimeFrom, entry.Key.TimeTo, entry.Value))
            .ToList();
    }

    /// <summary>
    /// Zeilen «Ressource» mit der Restmenge je Tag (R-30, R-32). Bedarf zählt nur von Etappen mit
    /// Zeit, die nicht gesperrt sind; gesperrte stehen über ihre Zuteilungen in den Abzügen (F-10,
    /// Reg. C-056: einmal abgezogen).
    /// </summary>
    public static IReadOnlyList<PlanningFunctionRowDto> Rows(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<DispoFunction> rows,
        IReadOnlyDictionary<Guid, decimal> available,
        IEnumerable<PlanningTask> tasks,
        IEnumerable<PlanningDeductionDto> deductions)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(available);
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(deductions);

        var demandByFunction = new Dictionary<Guid, List<CapacityLoad>>();
        foreach (var task in tasks)
        {
            if (task.Window is not { } window || task.CountsByAssignments)
            {
                continue;
            }

            foreach (var line in task.Demand)
            {
                if (line.FunctionId is { } functionId)
                {
                    Bucket(demandByFunction, functionId).Add(new CapacityLoad(task.Task.DateFrom, task.Task.DateTo, window.From, window.To, line.Quantity));
                }
            }
        }

        var deductionsByFunction = new Dictionary<Guid, List<CapacityLoad>>();
        foreach (var deduction in deductions)
        {
            Bucket(deductionsByFunction, deduction.FunctionId).Add(new CapacityLoad(deduction.Date, null, deduction.TimeFrom, deduction.TimeTo, deduction.Quantity));
        }

        var result = new List<PlanningFunctionRowDto>(rows.Count);
        foreach (var function in rows)
        {
            var quantity = available.GetValueOrDefault(function.Id);
            IReadOnlyList<CapacityLoad> demand = demandByFunction.TryGetValue(function.Id, out var demandLoads) ? demandLoads : [];
            IReadOnlyList<CapacityLoad> deducted = deductionsByFunction.TryGetValue(function.Id, out var deductionLoads) ? deductionLoads : [];
            var days = new List<PlanningDayDto>(PlanningGrid.Days(from, to));
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                var runs = CapacityCalculator.Runs(quantity, demand, deducted, day)
                    .Select(run => new PlanningRunDto(run.From, run.To, run.Rest, run.Band))
                    .ToList();
                days.Add(new PlanningDayDto(day, runs));
            }

            result.Add(new PlanningFunctionRowDto(function.Id, function.Name, function.IsForVehicles, quantity, days));
        }

        return result;
    }

    /// <summary>
    /// Ressourcen-Übersicht (R-33): Bedarf aller Etappen mit Zeit, auch der gesperrten, je Tag und
    /// Tagesabschnitt. Spalten: Personen, Fahrzeuge und die Funktionen mit Bedarf im Zeitraum, die
    /// eine Zeile haben, in deren Reihenfolge.
    /// </summary>
    public static IReadOnlyList<PlanningDayPartsDto> DayParts(DateOnly from, DateOnly to, IReadOnlyList<DispoFunction> rows, IEnumerable<PlanningTask> tasks)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(tasks);

        var order = rows.Select((function, index) => (function.Id, index)).ToDictionary(entry => entry.Id, entry => entry.index);
        var demands = new List<DayPartDemand>();
        foreach (var task in tasks)
        {
            if (task.Window is not { } window)
            {
                continue;
            }

            demands.AddRange(task.Demand.Select(line =>
                new DayPartDemand(task.Task.DateFrom, task.Task.DateTo, window.From, window.To, line.FunctionId, line.Kind, line.Quantity)));
        }

        // Die Regel legt die Spalten in der Reihenfolge an, in der sie die Funktionen antrifft.
        var ordered = demands
            .OrderBy(demand => demand.FunctionId is { } functionId && order.TryGetValue(functionId, out var index) ? index : int.MaxValue)
            .ToList();
        var shown = rows.Select(function => DayPartTotals.FunctionKey(function.Id)).ToHashSet(StringComparer.Ordinal);
        shown.Add(DayPartTotals.PersonsKey);
        shown.Add(DayPartTotals.VehiclesKey);

        return DayPartTotals.Build(from, to, ordered)
            .Select(day => new PlanningDayPartsDto(
                day.Date,
                day.Columns
                    .Where(column => shown.Contains(column.Key))
                    .Select(column => new PlanningColumnDto(column.Key, column.Night, column.Morning, column.Afternoon, column.Evening))
                    .ToList()))
            .ToList();
    }

    private static List<CapacityLoad> Bucket(Dictionary<Guid, List<CapacityLoad>> buckets, Guid functionId)
    {
        if (!buckets.TryGetValue(functionId, out var bucket))
        {
            bucket = [];
            buckets[functionId] = bucket;
        }

        return bucket;
    }
}
