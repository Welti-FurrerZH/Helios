namespace Helios.Modules.Warehouse.Domain.Rental.Rules;

/// <summary>
/// Laufender Saldo des Journals im Druck (R-71): Summe mit Vorzeichen in der gegebenen Reihenfolge
/// (Original beginnt nach einem Saldo 0 neu mit der nächsten Menge, auch bei einer Rücknahme, F-07).
/// </summary>
public static class RentRunningBalance
{
    /// <summary>Je Zeile der Saldo nach dieser Zeile.</summary>
    /// <param name="entriesInOrder">Bewegungen in der Reihenfolge Datum, Zeit.</param>
    public static IReadOnlyList<decimal> Compute(IReadOnlyList<(RentMoveType MoveType, decimal Quantity)> entriesInOrder)
    {
        ArgumentNullException.ThrowIfNull(entriesInOrder);
        var result = new List<decimal>(entriesInOrder.Count);
        var balance = 0m;
        foreach (var (moveType, quantity) in entriesInOrder)
        {
            balance += moveType == RentMoveType.Delivery ? quantity : -quantity;
            result.Add(balance);
        }

        return result;
    }
}
