namespace Helios.Modules.Warehouse.Domain.Rental.Rules;

/// <summary>
/// Saldo einer Position aus ihren Bewegungen nach Valuta (Entwurf Mietkonto 4.14): Saldo vor und an einem
/// Tag, höchster Saldo in einem Zeitraum (R-35), letzte Rückgabe (R-34).
/// </summary>
public static class RentBalance
{
    /// <summary>Saldo zu Beginn des Tages (Bewegungen mit Valuta vor dem Tag).</summary>
    public static decimal Before(IReadOnlyList<RentMovement> movements, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(movements);
        return movements.Where(m => m.ValueDate < day).Sum(m => m.SignedQuantity);
    }

    /// <summary>Saldo am Ende des Tages (Bewegungen mit Valuta bis und mit dem Tag).</summary>
    public static decimal At(IReadOnlyList<RentMovement> movements, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(movements);
        return movements.Where(m => m.ValueDate <= day).Sum(m => m.SignedQuantity);
    }

    /// <summary>
    /// Höchster Saldo im Zeitraum (R-35): Saldo zu Beginn von <paramref name="from"/> und am Ende jedes Tages
    /// mit Bewegung bis <paramref name="to"/>.
    /// </summary>
    public static decimal Highest(IReadOnlyList<RentMovement> movements, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var highest = Before(movements, from);
        foreach (var day in movements.Select(m => m.ValueDate).Where(d => d >= from && d <= to).Distinct())
        {
            highest = Math.Max(highest, At(movements, day));
        }

        return highest;
    }

    /// <summary>Valuta der letzten Rückgabe (Rücknahme, Verkauf, automatische Rücknahme), sonst <c>null</c>.</summary>
    public static DateOnly? LastReturn(IReadOnlyList<RentMovement> movements)
    {
        ArgumentNullException.ThrowIfNull(movements);
        DateOnly? last = null;
        foreach (var movement in movements)
        {
            if (movement.IsReturn && (last is null || movement.ValueDate > last))
            {
                last = movement.ValueDate;
            }
        }

        return last;
    }

    /// <summary>Saldo nach allen Bewegungen.</summary>
    public static decimal Total(IReadOnlyList<RentMovement> movements)
    {
        ArgumentNullException.ThrowIfNull(movements);
        return movements.Sum(m => m.SignedQuantity);
    }

    /// <summary>
    /// Die Bewegungen eines Journals nach Valuta: Lieferung positiv, Rücknahme, Verkauf und automatische
    /// Rücknahme negativ; eine übernommene Korrektur mit negativer Menge kehrt das Vorzeichen um und gilt
    /// dann als Rückgabe.
    /// </summary>
    public static IReadOnlyList<RentMovement> MovementsOf(IEnumerable<RentJournalEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries
            .OrderBy(e => e.ValueDate)
            .ThenBy(e => e.MovedAt)
            .Select(e => new RentMovement(e.ValueDate, e.SignedQuantity, e.SignedQuantity < 0m))
            .ToList();
    }

    /// <summary>Späteste Valuta des Journals, sonst <c>null</c> (R-47).</summary>
    public static DateOnly? LatestValueDate(IEnumerable<RentJournalEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        DateOnly? latest = null;
        foreach (var entry in entries)
        {
            if (latest is null || entry.ValueDate > latest)
            {
                latest = entry.ValueDate;
            }
        }

        return latest;
    }
}
