namespace Helios.Modules.Warehouse.Domain.Rental.Rules;

/// <summary>Anteil einer Rücknahme an einer Position (R-03).</summary>
/// <param name="LineId">Position.</param>
/// <param name="Quantity">Menge, höchstens ihr Saldo.</param>
public sealed record RentReturnShare(RentAccountLineId LineId, decimal Quantity);

/// <summary>
/// Verteilt eine Rücknahme auf die Positionen desselben Auftrags und Artikels (R-03): in der Reihenfolge des
/// Eingangs (älteste zuerst), je höchstens bis zum Saldo. Ein Rest, der auf keine Position passt, wird nicht
/// verteilt; der Aufrufer lehnt ihn ab (Summe der Anteile kleiner als die Menge).
/// </summary>
public static class RentReturnAllocator
{
    /// <summary>Verteilt <paramref name="quantity"/>.</summary>
    /// <param name="lines">Kandidaten mit Eingang und Saldo; Positionen mit Saldo ≤ 0 erhalten nichts.</param>
    /// <param name="quantity">Menge der Rücknahme.</param>
    /// <returns>Die Anteile in der Reihenfolge der Verteilung.</returns>
    public static IReadOnlyList<RentReturnShare> Allocate(
        IReadOnlyList<(RentAccountLineId Id, DateTimeOffset EnteredAt, decimal Balance)> lines,
        decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var shares = new List<RentReturnShare>();
        var rest = quantity;
        foreach (var line in lines.OrderBy(l => l.EnteredAt).ThenBy(l => l.Id.Value))
        {
            if (rest <= 0m)
            {
                break;
            }

            if (line.Balance <= 0m)
            {
                continue;
            }

            var share = Math.Min(rest, line.Balance);
            shares.Add(new RentReturnShare(line.Id, share));
            rest -= share;
        }

        return shares;
    }
}
