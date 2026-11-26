namespace Helios.Modules.Disposition.Domain.Rules;

/// <summary>Vollständigkeit einer Etappe gemessen an ihrem Bedarf (R-07).</summary>
public enum BoardCompleteness
{
    /// <summary>Jede Bedarfszeile ist gedeckt.</summary>
    Complete = 0,

    /// <summary>Mindestens eine Bedarfszeile hat eine Fehlmenge.</summary>
    Incomplete = 1,

    /// <summary>Ohne Bedarf: nicht bewertet (in der Tafel wie «Unvollständig» gefärbt, R-06).</summary>
    NotRated = 2,
}

/// <summary>Art einer Bedarfszeile.</summary>
public static class DemandKinds
{
    /// <summary>Person (Mitarbeiter oder Agenturmitarbeiter).</summary>
    public const int Person = 1;

    /// <summary>Fahrzeug (Fahrzeug oder Agenturfahrzeug).</summary>
    public const int Vehicle = 2;

    /// <summary>Bedarfsart einer Ressource: Arten 2 und 4 sind Fahrzeuge, sonst Person.</summary>
    public static int OfResourceKind(int resourceKind) => resourceKind is 2 or 4 ? Vehicle : Person;
}

/// <summary>Bedarfszeile der Etappe (Funktion, Bewilligung, Menge), R-08 b.</summary>
public sealed record DemandRequirement(Guid? FunctionId, int LicenseTypeNumber, decimal Quantity);

/// <summary>Position der Artikelgruppen-Art 2 (Dienstleistung) der Etappe, R-08 a.</summary>
public sealed record DemandServicePosition(Guid ItemId, decimal Quantity);

/// <summary>Was ein Artikel verlangt: Funktion des Mitarbeiters und Fahrzeugtyp.</summary>
public sealed record DemandItemFunctions(Guid ItemId, Guid? EmployeeFunctionId, Guid? VehicleFunctionId);

/// <summary>Eine Zuteilung in der Sicht des Bedarfs.</summary>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="FunctionId">Funktion der Zuteilung; leer ohne.</param>
public sealed record DemandAssignment(int ResourceKind, Guid? FunctionId);

/// <summary>Eine Zeile des Bedarfs einer Etappe.</summary>
/// <param name="FunctionId">Funktion bzw. Fahrzeugtyp; leer bei einer Zeile nur mit Bewilligung.</param>
/// <param name="Kind"><see cref="DemandKinds"/>: 1 Person, 2 Fahrzeug.</param>
/// <param name="LicenseTypeNumber">Bewilligung (Typ 1047) oder 0.</param>
/// <param name="Quantity">Verlangte Menge.</param>
public sealed record DemandLine(Guid? FunctionId, int Kind, int LicenseTypeNumber, decimal Quantity);

/// <summary>Eine Bedarfszeile mit ihrer Deckung.</summary>
/// <param name="Assigned">Zuteilungen, die dieser Zeile angerechnet sind.</param>
/// <param name="Missing">Fehlmenge («n fehlt»); 0, wenn gedeckt.</param>
public sealed record DemandCoverage(Guid? FunctionId, int Kind, int LicenseTypeNumber, decimal Quantity, int Assigned, decimal Missing);

/// <summary>
/// Bedarf und Vollständigkeit einer Etappe (R-07, R-08; Original <c>usp_ORDE_Scheduling.sql:440-545</c>).
/// </summary>
public static class DemandCalculator
{
    /// <summary>
    /// Bedarf einer Etappe: (a) je Dienstleistungs-Position die Funktion des Mitarbeiters und der
    /// Fahrzeugtyp ihres Artikels, je mit der Menge der Position; (b) die Bedarfszeilen der Etappe.
    /// Zeilen gleicher Funktion, Art und Bewilligung werden zusammengezählt; Zeilen ohne Menge
    /// entfallen. Reihenfolge: wie zuerst angetroffen, Positionen vor Bedarfszeilen.
    /// </summary>
    /// <param name="requirements">Bedarfszeilen der Etappe.</param>
    /// <param name="servicePositions">Positionen der Artikelgruppen-Art 2.</param>
    /// <param name="itemFunctions">Funktionen der Artikel; ein Artikel ohne Eintrag ergibt keinen Bedarf.</param>
    /// <param name="vehicleFunctionIds">
    /// Funktionen der Art 4 (Fahrzeugtyp): Eine Bedarfszeile mit einer solchen Funktion ist ein Bedarf
    /// an Fahrzeugen, jede andere einer an Personen. Ohne Angabe gelten alle Bedarfszeilen als Personen.
    /// </param>
    public static IReadOnlyList<DemandLine> Build(
        IEnumerable<DemandRequirement> requirements,
        IEnumerable<DemandServicePosition> servicePositions,
        IEnumerable<DemandItemFunctions> itemFunctions,
        IReadOnlySet<Guid>? vehicleFunctionIds = null)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        ArgumentNullException.ThrowIfNull(servicePositions);
        ArgumentNullException.ThrowIfNull(itemFunctions);

        var functionsByItem = new Dictionary<Guid, DemandItemFunctions>();
        foreach (var entry in itemFunctions)
        {
            functionsByItem.TryAdd(entry.ItemId, entry);
        }

        var order = new List<(Guid? FunctionId, int Kind, int License)>();
        var totals = new Dictionary<(Guid? FunctionId, int Kind, int License), decimal>();

        void Add(Guid? functionId, int kind, int license, decimal quantity)
        {
            if (quantity <= 0)
            {
                return;
            }

            var key = (functionId, kind, license);
            if (totals.TryGetValue(key, out var sum))
            {
                totals[key] = sum + quantity;
            }
            else
            {
                totals[key] = quantity;
                order.Add(key);
            }
        }

        foreach (var position in servicePositions)
        {
            if (!functionsByItem.TryGetValue(position.ItemId, out var functions))
            {
                continue;
            }

            if (functions.EmployeeFunctionId is { } employeeFunction)
            {
                Add(employeeFunction, DemandKinds.Person, 0, position.Quantity);
            }

            if (functions.VehicleFunctionId is { } vehicleFunction)
            {
                Add(vehicleFunction, DemandKinds.Vehicle, 0, position.Quantity);
            }
        }

        foreach (var requirement in requirements)
        {
            if (requirement.FunctionId is null && requirement.LicenseTypeNumber == 0)
            {
                continue;
            }

            var kind = requirement.FunctionId is { } functionId && vehicleFunctionIds is not null && vehicleFunctionIds.Contains(functionId)
                ? DemandKinds.Vehicle
                : DemandKinds.Person;
            Add(requirement.FunctionId, kind, requirement.LicenseTypeNumber, requirement.Quantity);
        }

        return order.Select(key => new DemandLine(key.FunctionId, key.Kind, key.License, totals[key])).ToList();
    }

    /// <summary>
    /// Deckung je Bedarfszeile. Eine Zuteilung zählt für die Zeilen ihrer Funktion; mehrere Zeilen
    /// derselben Funktion (verschiedene Bewilligungen) werden der Reihe nach gefüllt. Eine Zeile ohne
    /// Funktion (nur Bewilligung) deckt jede Zuteilung ihrer Art (Annahme). Die Bewilligung selbst wird
    /// nicht geprüft (R-28).
    /// </summary>
    public static IReadOnlyList<DemandCoverage> Coverage(IEnumerable<DemandLine> demand, IEnumerable<DemandAssignment> assignments)
    {
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentNullException.ThrowIfNull(assignments);

        var assigned = assignments as IReadOnlyCollection<DemandAssignment> ?? assignments.ToList();
        var freeByFunction = assigned
            .Where(assignment => assignment.FunctionId is not null)
            .GroupBy(assignment => assignment.FunctionId!.Value)
            .ToDictionary(group => group.Key, group => group.Count());
        var countByKind = assigned
            .GroupBy(assignment => DemandKinds.OfResourceKind(assignment.ResourceKind))
            .ToDictionary(group => group.Key, group => group.Count());

        var result = new List<DemandCoverage>();
        foreach (var line in demand)
        {
            int count;
            if (line.FunctionId is { } functionId)
            {
                var free = freeByFunction.GetValueOrDefault(functionId);
                count = (int)Math.Min(free, Math.Ceiling(Math.Max(line.Quantity, 0)));
                freeByFunction[functionId] = free - count;
            }
            else
            {
                count = countByKind.GetValueOrDefault(line.Kind);
            }

            result.Add(new DemandCoverage(
                line.FunctionId,
                line.Kind,
                line.LicenseTypeNumber,
                line.Quantity,
                count,
                Math.Max(line.Quantity - count, 0)));
        }

        return result;
    }

    /// <summary>
    /// Vollständigkeit (R-07): <see cref="BoardCompleteness.Complete"/>, wenn für jede Bedarfszeile
    /// mindestens so viele Zuteilungen mit dieser Funktion bestehen wie verlangt;
    /// <see cref="BoardCompleteness.NotRated"/> ohne Bedarf.
    /// </summary>
    public static BoardCompleteness Completeness(IEnumerable<DemandLine> demand, IEnumerable<DemandAssignment> assignments) =>
        Completeness(Coverage(demand, assignments));

    /// <summary>Vollständigkeit aus der schon berechneten Deckung.</summary>
    public static BoardCompleteness Completeness(IReadOnlyCollection<DemandCoverage> coverage)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        if (coverage.Count == 0)
        {
            return BoardCompleteness.NotRated;
        }

        return coverage.All(line => line.Missing <= 0) ? BoardCompleteness.Complete : BoardCompleteness.Incomplete;
    }

    /// <summary>
    /// Vollständigkeit, wie die Tafel sie zeigt: Eine disponierte oder vorläufig disponierte Etappe
    /// gilt als vollständig, auch wenn ihr Bedarf nicht in jeder Funktion gedeckt ist – der Disponent
    /// hat sie so freigegeben. Nur offene Etappen werden am Bedarf gemessen.
    /// </summary>
    /// <remarks>
    /// Original: <c>usp_ORDE_Scheduling.sql:6398</c> –
    /// <c>CASE WHEN intOrderStatus &gt; 24 OR IsTemporaryScheduled = 1 THEN 1 ELSE IsComplete END</c>.
    /// Die Fehlmengen je Bedarfszeile bleiben in der Detailspalte sichtbar.
    /// </remarks>
    public static BoardCompleteness Completeness(IReadOnlyCollection<DemandCoverage> coverage, BoardTaskState state) =>
        state == BoardTaskState.Open ? Completeness(coverage) : BoardCompleteness.Complete;
}
