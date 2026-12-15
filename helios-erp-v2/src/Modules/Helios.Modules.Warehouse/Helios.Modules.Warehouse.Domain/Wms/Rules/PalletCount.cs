using Helios.Modules.Warehouse.Domain.Stock;

namespace Helios.Modules.Warehouse.Domain.Wms.Rules;

/// <summary>
/// Eine Tatsache für «Paletten (Seriennummern)» (WR-80): bei Artikeln mit Seriennummern eine Seriennummer (mit
/// <see cref="State"/>), bei Mengenartikeln ein Fach mit Bestand (<see cref="StockQuantity"/>).
/// </summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="LocationId">Fach; leer bei Seriennummern ohne Fach (nur Altdaten).</param>
/// <param name="IsAccessories">Gruppe «Zubehör».</param>
/// <param name="HasSerialNumbers">Artikel mit Seriennummern.</param>
/// <param name="State">Zustand der Seriennummer (nur mit Seriennummern).</param>
/// <param name="StockQuantity">Bestand im Fach (nur Mengenartikel).</param>
public sealed record SerialPalletFact(Guid ItemId, Guid? LocationId, bool IsAccessories, bool HasSerialNumbers, SerialState? State, decimal StockQuantity);

/// <summary>Summen von «Paletten (Seriennummern)» (WR-80, WR-82).</summary>
/// <param name="Pallets">Zahl der Gruppen mit Fach.</param>
/// <param name="Quantity">Zahl der Seriennummern der Grundmenge + 1 je gezähltem Mengenartikel.</param>
/// <param name="LocationCount">Zahl der verschiedenen Fächer der Gruppen.</param>
public sealed record PalletTotals(int Pallets, decimal Quantity, int LocationCount);

/// <summary>Eine Gruppe (Detailzeile des Nachtlaufs): Kundenartikel und Fach mit Menge.</summary>
public sealed record PalletGroup(Guid ItemId, Guid? LocationId, decimal Quantity);

/// <summary>Eine Bewegung für «Paletten (Lagerjournal)» (WR-81). Quelle und Ziel nur, wenn sie Fächer (Art 4) sind.</summary>
public sealed record JournalPalletFact(
    Guid ItemId,
    bool IsAccessories,
    StockMovementKind Kind,
    Guid? SourceBinId,
    Guid? TargetBinId,
    decimal Quantity,
    DateOnly ValueDate);

/// <summary>Die zwei Zählweisen der Paletten (WR-80 bis WR-83; A-WK-06).</summary>
public static class PalletCount
{
    /// <summary>
    /// Die Gruppen von «Paletten (Seriennummern)» (WR-80): Seriennummern im Zustand 1 ohne «Zubehör» je Kundenartikel
    /// und Fach (auch ohne Fach); je Mengenartikel ohne «Zubehör» mit Bestand &gt; 0 eine Gruppe mit Menge 1 im ersten
    /// Fach mit Bestand der Liste (der Aufrufer ordnet nach der jüngsten Einlagerung). Zustand 2 und der Bestand der
    /// Mengenartikel zählen nicht (F-WK-26).
    /// </summary>
    public static IReadOnlyList<PalletGroup> Groups(IReadOnlyList<SerialPalletFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var groups = new Dictionary<(Guid ItemId, Guid? LocationId), decimal>();
        var order = new List<(Guid ItemId, Guid? LocationId)>();
        var countedQuantityItems = new HashSet<Guid>();

        foreach (var fact in facts.Where(fact => !fact.IsAccessories))
        {
            (Guid, Guid?) key;
            if (fact.HasSerialNumbers)
            {
                if (fact.State != SerialState.InStock)
                {
                    continue;
                }

                key = (fact.ItemId, fact.LocationId);
            }
            else
            {
                if (fact.StockQuantity <= 0m || fact.LocationId is null || !countedQuantityItems.Add(fact.ItemId))
                {
                    continue;
                }

                key = (fact.ItemId, fact.LocationId);
            }

            if (!groups.ContainsKey(key))
            {
                order.Add(key);
                groups[key] = 0m;
            }

            groups[key] += 1m;
        }

        return order.Select(key => new PalletGroup(key.Item1, key.Item2, groups[key])).ToList();
    }

    /// <summary>
    /// «Paletten (Seriennummern)» (WR-80, WR-82): Paletten = Gruppen mit Fach; Menge = alle Gruppen (Seriennummern
    /// ohne Fach zählen nur hier); Lagerorte = verschiedene Fächer der Gruppen.
    /// </summary>
    public static PalletTotals OfSerials(IReadOnlyList<SerialPalletFact> facts)
    {
        var groups = Groups(facts);
        var withBin = groups.Where(group => group.LocationId is not null).ToList();
        return new PalletTotals(
            withBin.Count,
            groups.Sum(group => group.Quantity),
            withBin.Select(group => group.LocationId).Distinct().Count());
    }

    /// <summary>
    /// «Paletten (Lagerjournal)» (WR-81): Saldo je Kundenartikel und Fach aus den Bewegungen mit Valuta ≤
    /// <paramref name="date"/> ohne «Zubehör»; Zahl der Salden &gt; 0. Umlagerung wie im Original: + am Ziel, wenn ein
    /// Ziel gesetzt ist (die Quelle bleibt), sonst − an der Quelle; mit <paramref name="relocationAtBothBins"/>
    /// (Berichtigung, Einstellung <c>JournalPalletsRelocationAtBothBins</c>) − an der Quelle und + am Ziel.
    /// </summary>
    public static int OfJournal(IReadOnlyList<JournalPalletFact> movements, DateOnly date, bool relocationAtBothBins = false)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var balances = new Dictionary<(Guid ItemId, Guid BinId), decimal>();

        void Add(Guid itemId, Guid? binId, decimal quantity)
        {
            if (binId is { } bin)
            {
                balances[(itemId, bin)] = balances.GetValueOrDefault((itemId, bin)) + quantity;
            }
        }

        foreach (var movement in movements.Where(movement => !movement.IsAccessories && movement.ValueDate <= date))
        {
            switch (movement.Kind)
            {
                case StockMovementKind.Inbound:
                    Add(movement.ItemId, movement.TargetBinId, movement.Quantity);
                    break;
                case StockMovementKind.Outbound:
                    Add(movement.ItemId, movement.SourceBinId, -movement.Quantity);
                    break;
                case StockMovementKind.Transfer when relocationAtBothBins:
                    Add(movement.ItemId, movement.SourceBinId, -movement.Quantity);
                    Add(movement.ItemId, movement.TargetBinId, movement.Quantity);
                    break;
                case StockMovementKind.Transfer when movement.TargetBinId is not null:
                    Add(movement.ItemId, movement.TargetBinId, movement.Quantity);
                    break;
                case StockMovementKind.Transfer:
                    Add(movement.ItemId, movement.SourceBinId, -movement.Quantity);
                    break;
            }
        }

        return balances.Count(balance => balance.Value > 0m);
    }
}
