namespace Helios.Modules.Warehouse.Domain.Wms.Rules;

/// <summary>Distanz des Preismodells (für die Wahl nach WR-71).</summary>
public sealed record PriceDistanceFact(Guid DistanceId, decimal KmFrom);

/// <summary>Stufe einer Stufengruppe: welche Stufen eine Auftragsart kostet.</summary>
public sealed record PriceStepGroupFact(int LineTypeNumber, Guid StepId);

/// <summary>Preis je Kategorie, Distanz und Stufe.</summary>
public sealed record PriceEntryFact(Guid CategoryId, Guid DistanceId, Guid StepId, decimal Price);

/// <summary>Das Preismodell eines Lagerkunden als reine Daten.</summary>
public sealed record PriceModelFacts(
    IReadOnlyList<PriceDistanceFact> Distances,
    IReadOnlyList<PriceStepGroupFact> StepGroups,
    IReadOnlyList<PriceEntryFact> Prices);

/// <summary>Eingabe der Preisberechnung eines Kundenartikels (WR-71).</summary>
/// <param name="CategoryId">Kategorie des Kundenartikels; ohne Kategorie kein Preis.</param>
/// <param name="LineTypeNumber">Auftragsart.</param>
/// <param name="DefaultDistanceId">Distanz des Lagerkunden; leer = kleinstes «km von».</param>
/// <param name="Model">Das Preismodell.</param>
public sealed record PriceFacts(Guid? CategoryId, int LineTypeNumber, Guid? DefaultDistanceId, PriceModelFacts Model);

/// <summary>Eine Kundenartikel-Zeile für die Schrittkosten (WR-72).</summary>
public sealed record StepCostLineFact(Guid TaskId, Guid LineId, Guid? CategoryId, int LineTypeNumber, decimal Quantity, decimal DeliveredQuantity);

/// <summary>Schrittkosten je Etappe und Stufe.</summary>
public sealed record StepCostRow(Guid TaskId, Guid StepId, decimal Amount);

/// <summary>Preise und Schrittkosten des Preismodells (WR-70 bis WR-72; F-WK-28).</summary>
public static class WmsPriceRules
{
    /// <summary>
    /// Distanz der Berechnung: die des Lagerkunden, sonst die mit dem kleinsten «km von» (bei Gleichstand die erste
    /// der Liste); ohne Distanz <c>null</c>.
    /// </summary>
    public static Guid? Distance(Guid? defaultDistanceId, IReadOnlyList<PriceDistanceFact> distances)
    {
        ArgumentNullException.ThrowIfNull(distances);
        if (defaultDistanceId is { } chosen && chosen != Guid.Empty)
        {
            return chosen;
        }

        return distances.Count == 0
            ? null
            : distances.Select((distance, index) => (distance, index))
                .OrderBy(entry => entry.distance.KmFrom)
                .ThenBy(entry => entry.index)
                .First().distance.DistanceId;
    }

    /// <summary>
    /// Preis eines Kundenartikels für eine Auftragsart (WR-71): Σ über die Stufen der Stufengruppen der Auftragsart des
    /// Preises (Kategorie, Distanz, Stufe); fehlt ein Preis, zählt 0.
    /// </summary>
    public static decimal Price(PriceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var distance = Distance(facts.DefaultDistanceId, facts.Model.Distances);
        return StepsOf(facts.Model, facts.LineTypeNumber).Sum(step => PriceOf(facts.Model, facts.CategoryId, distance, step));
    }

    /// <summary>
    /// Schrittkosten (WR-72): je Kundenartikel-Zeile und Stufe ihrer Auftragsart Preis × max(Menge, gelieferte Menge);
    /// Summe je Etappe und Stufe in der Reihenfolge des ersten Auftretens. Die Auswahl der Etappen (Lagerkunde,
    /// «in Disposition zeigen», Zeitraum) trifft der Aufrufer.
    /// </summary>
    public static IReadOnlyList<StepCostRow> StepCost(IReadOnlyList<StepCostLineFact> lines, PriceModelFacts model, Guid? defaultDistanceId)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(model);
        var distance = Distance(defaultDistanceId, model.Distances);
        var sums = new Dictionary<(Guid TaskId, Guid StepId), decimal>();
        var order = new List<(Guid TaskId, Guid StepId)>();
        foreach (var line in lines)
        {
            var quantity = Math.Max(line.Quantity, line.DeliveredQuantity);
            foreach (var step in StepsOf(model, line.LineTypeNumber))
            {
                var key = (line.TaskId, step);
                if (!sums.ContainsKey(key))
                {
                    order.Add(key);
                    sums[key] = 0m;
                }

                sums[key] += PriceOf(model, line.CategoryId, distance, step) * quantity;
            }
        }

        return order.Select(key => new StepCostRow(key.TaskId, key.StepId, sums[key])).ToList();
    }

    private static IEnumerable<Guid> StepsOf(PriceModelFacts model, int lineTypeNumber) =>
        model.StepGroups.Where(group => group.LineTypeNumber == lineTypeNumber).Select(group => group.StepId).Distinct();

    private static decimal PriceOf(PriceModelFacts model, Guid? categoryId, Guid? distanceId, Guid stepId) =>
        categoryId is { } category && distanceId is { } distance
            ? model.Prices.FirstOrDefault(price => price.CategoryId == category && price.DistanceId == distance && price.StepId == stepId)?.Price ?? 0m
            : 0m;
}
