namespace Helios.Modules.Warehouse.Domain.Rental.Rules;

/// <summary>Eine Bewegung für die Periodenrechnung.</summary>
/// <param name="ValueDate">Valuta.</param>
/// <param name="SignedQuantity">Menge mit Vorzeichen (Lieferung +, Rückgabe −).</param>
/// <param name="IsReturn">Rücknahme, Verkauf oder automatische Rücknahme (R-37).</param>
public sealed record RentMovement(DateOnly ValueDate, decimal SignedQuantity, bool IsReturn);

/// <summary>Eingabe der Periodenrechnung einer Position (R-30 bis R-37).</summary>
/// <param name="Grid">Raster (R-33).</param>
/// <param name="EnteredOn">Eingangsdatum in Schweizer Zeit.</param>
/// <param name="BilledThrough">Fakturiert bis <c>F</c> (R-31), sonst <c>null</c>.</param>
/// <param name="PeriodEnd">Periodenende <c>E</c>.</param>
/// <param name="Movements">Bewegungen der Position.</param>
public sealed record RentPeriodInput(
    RentGridKind Grid,
    DateOnly EnteredOn,
    DateOnly? BilledThrough,
    DateOnly PeriodEnd,
    IReadOnlyList<RentMovement> Movements);

/// <summary>Eine Periodenzeile (R-36, R-37).</summary>
/// <param name="DateFrom">«von».</param>
/// <param name="DateTo">«bis», immer ein Zellende (R-38).</param>
/// <param name="Quantity">Menge (höchster Saldo der Zellen, R-35).</param>
/// <param name="Period">Summe der Zellen (0.5 bzw. 1 je Zelle).</param>
/// <param name="HasReturns">«Rücklieferungen».</param>
/// <param name="IsFinal">«Abschlussrechnung»: enthält das Mietende einer ganz zurückgegebenen Position.</param>
public sealed record RentPeriodSegment(DateOnly DateFrom, DateOnly DateTo, decimal Quantity, decimal Period, bool HasReturns, bool IsFinal);

/// <summary>
/// Mietperioden einer Position für die Rechnung (Entwurf Mietkonto 4.6): eine Regel für Einzelrechnung und
/// Serie (F-08), ohne Nebenwirkung (R-38).
/// </summary>
/// <remarks>
/// <list type="number">
/// <item>Beginn <c>S</c> = <c>F</c> + 1; ohne <c>F</c> das Frühere aus erster Valuta und Eingang (R-32).</item>
/// <item>Fakturierbar sind die Zellen ab der Zelle mit <c>S</c> bis zur letzten Zelle, die spätestens am
/// Periodenende <c>E</c> endet; bei ganz zurückgegebener Position mit letzter Rückgabe <c>R</c> zwischen
/// <c>S</c> und <c>E</c> zusätzlich die Zelle mit <c>R</c> (Mietende), danach nichts mehr (R-34).</item>
/// <item>Menge einer Zelle = höchster Saldo in der Zelle ab <c>S</c>; Zellen mit Menge ≤ 0 entfallen und
/// trennen die Zeilen (R-35).</item>
/// <item>Aufeinanderfolgende Zellen gleicher Menge bilden eine Zeile (R-36).</item>
/// </list>
/// </remarks>
public static class RentPeriodCalculator
{
    /// <summary>Rechnet die Periodenzeilen.</summary>
    /// <param name="input">Die Position.</param>
    /// <returns>Die Zeilen nach «von»; leer, wenn nichts zu fakturieren ist.</returns>
    public static IReadOnlyList<RentPeriodSegment> Calculate(RentPeriodInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var movements = (input.Movements ?? []).OrderBy(m => m.ValueDate).ToList();
        var start = StartOf(input, movements);
        var end = input.PeriodEnd;
        if (end < start)
        {
            return [];
        }

        var finalDay = FinalDay(movements, start, end);
        var unit = RentGrid.UnitOf(input.Grid);
        var segments = new List<RentPeriodSegment>();
        RentPeriodSegment? current = null;
        var cell = RentGrid.CellOf(start, input.Grid);
        while (cell.Start <= end)
        {
            var containsFinal = finalDay is { } day && day >= cell.Start && day <= cell.End;
            if (cell.End > end && !containsFinal)
            {
                break;
            }

            var from = start > cell.Start ? start : cell.Start;
            var quantity = RentBalance.Highest(movements, from, cell.End);
            if (quantity > 0m)
            {
                var hasReturns = movements.Exists(m => m.IsReturn && m.ValueDate >= from && m.ValueDate <= cell.End);
                if (current is not null && current.Quantity == quantity && current.DateTo.AddDays(1) == cell.Start)
                {
                    current = current with
                    {
                        DateTo = cell.End,
                        Period = current.Period + unit,
                        HasReturns = current.HasReturns || hasReturns,
                        IsFinal = current.IsFinal || containsFinal,
                    };
                    segments[^1] = current;
                }
                else
                {
                    current = new RentPeriodSegment(from, cell.End, quantity, unit, hasReturns, containsFinal);
                    segments.Add(current);
                }
            }
            else
            {
                current = null;
            }

            if (containsFinal)
            {
                break;
            }

            cell = RentGrid.CellOf(cell.End.AddDays(1), input.Grid);
        }

        return segments;
    }

    /// <summary>Beginn <c>S</c> (R-32).</summary>
    public static DateOnly StartOf(RentPeriodInput input, IReadOnlyList<RentMovement> movements)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(movements);
        if (input.BilledThrough is { } billed)
        {
            return billed.AddDays(1);
        }

        var first = movements.Count == 0 ? input.EnteredOn : movements.Min(m => m.ValueDate);
        return first < input.EnteredOn ? first : input.EnteredOn;
    }

    /// <summary>
    /// Mietende <c>R</c> (R-34): letzte Rückgabe einer ganz zurückgegebenen Position (Saldo nach allen
    /// Bewegungen ≤ 0), wenn sie zwischen <paramref name="start"/> und <paramref name="end"/> liegt.
    /// </summary>
    private static DateOnly? FinalDay(IReadOnlyList<RentMovement> movements, DateOnly start, DateOnly end)
    {
        if (RentBalance.Total(movements) > 0m || RentBalance.LastReturn(movements) is not { } last)
        {
            return null;
        }

        return last >= start && last <= end ? last : null;
    }
}
