using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.Rules;

/// <summary>Was die Rechnung am Stichtag von einer Bewegung braucht.</summary>
/// <param name="ItemId">Artikel.</param>
/// <param name="Kind">Art.</param>
/// <param name="Quantity">Menge (negativ nur aus der Übernahme).</param>
/// <param name="ValueDate">Valuta.</param>
/// <param name="From">Quelle.</param>
/// <param name="To">Ziel.</param>
public sealed record MovementDelta(Guid ItemId, StockMovementKind Kind, decimal Quantity, DateOnly ValueDate, StorageLocationId? From, StorageLocationId? To);

/// <summary>
/// R-L50, R-L52: Bestand am Ende des Stichtags S = heutiger Bestand − Einlagerungen mit Valuta &gt; S +
/// Auslagerungen mit Valuta &gt; S; Umlagerungen je Ort (− Quelle + Ziel), im Gesamtbestand neutral.
/// Das Original summierte mit Stichtag das Journal ohne Filter der Art; Umlagerungen zählten als
/// Abgang (F-L34).
/// </summary>
public static class StockAtDate
{
    /// <summary>Gesamtbestand des Artikels am Stichtag (die Bewegungen sind die des Artikels nach S).</summary>
    public static decimal Total(decimal currentTotal, IEnumerable<MovementDelta> movementsAfter)
    {
        ArgumentNullException.ThrowIfNull(movementsAfter);
        var total = currentTotal;
        foreach (var movement in movementsAfter)
        {
            total += movement.Kind switch
            {
                StockMovementKind.Inbound => -movement.Quantity,
                StockMovementKind.Outbound => movement.Quantity,
                _ => 0m,
            };
        }

        return total;
    }

    /// <summary>Bestand des Artikels am Ort am Stichtag.</summary>
    public static decimal AtLocation(decimal current, StorageLocationId location, IEnumerable<MovementDelta> movementsAfter)
    {
        ArgumentNullException.ThrowIfNull(movementsAfter);
        var total = current;
        foreach (var movement in movementsAfter)
        {
            if (movement.To == location && movement.Kind is StockMovementKind.Inbound or StockMovementKind.Transfer)
            {
                total -= movement.Quantity;
            }

            if (movement.From == location && movement.Kind is StockMovementKind.Outbound or StockMovementKind.Transfer)
            {
                total += movement.Quantity;
            }
        }

        return total;
    }
}

/// <summary>Zeile des Inventurvergleichs (R-L43).</summary>
/// <param name="LocationId">Ort.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="LineId">Inventurzeile; leer bei «nicht gezählt».</param>
/// <param name="Counted">«Menge Inventar».</param>
/// <param name="System">«Menge an Lager» (verbucht: der festgehaltene Wert).</param>
/// <param name="IsUncounted">Bestand an einem gezählten Ort ohne Zählung.</param>
public sealed record ComparisonRow(StorageLocationId LocationId, Guid ItemId, Guid? LineId, decimal Counted, decimal System, bool IsUncounted);

/// <summary>
/// R-L43: je Inventurzeile gezählte und heutige Menge, dazu jeder Bestand an einem gezählten Ort ohne
/// Zählung (gezählt 0, «nicht gezählt»). Im Original fehlten Bestand ohne Zählung und Zählung ohne
/// Bestand, und Container und Liftvans blieben aussen vor (F-L18).
/// </summary>
public static class InventoryComparison
{
    /// <summary>Baut den Vergleich.</summary>
    /// <param name="lines">Die Inventurzeilen des Laufs.</param>
    /// <param name="balancesAtCountedLocations">Bestände an den Orten der Zeilen (andere werden übergangen).</param>
    public static IReadOnlyList<ComparisonRow> Build(IReadOnlyList<InventoryLine> lines, IReadOnlyList<StockBalance> balancesAtCountedLocations)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(balancesAtCountedLocations);

        var stock = new Dictionary<(StorageLocationId, Guid), decimal>();
        foreach (var balance in balancesAtCountedLocations)
        {
            var key = (balance.LocationId, balance.ItemId);
            stock[key] = stock.GetValueOrDefault(key) + balance.Quantity;
        }

        var rows = new List<ComparisonRow>(lines.Count);
        var counted = new HashSet<(StorageLocationId, Guid)>();
        var locations = new HashSet<StorageLocationId>();
        foreach (var line in lines)
        {
            var key = (line.LocationId, line.ItemId);
            counted.Add(key);
            locations.Add(line.LocationId);
            var system = line.IsBooked && line.SystemQuantity is { } recorded ? recorded : stock.GetValueOrDefault(key);
            rows.Add(new ComparisonRow(line.LocationId, line.ItemId, line.Id, line.CountedQuantity, system, IsUncounted: false));
        }

        foreach (var ((locationId, itemId), quantity) in stock)
        {
            if (locations.Contains(locationId) && !counted.Contains((locationId, itemId)) && quantity != 0m)
            {
                rows.Add(new ComparisonRow(locationId, itemId, null, 0m, quantity, IsUncounted: true));
            }
        }

        return rows;
    }
}

/// <summary>Geplante Korrekturbewegung einer Vergleichszeile.</summary>
/// <param name="LineId">Inventurzeile; leer bei «nicht gezählt» (der Aufrufer legt sie an).</param>
/// <param name="LocationId">Ort.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="Kind">Einlagerung oder Auslagerung.</param>
/// <param name="Quantity">Menge &gt; 0.</param>
public sealed record CorrectionPlan(Guid? LineId, StorageLocationId LocationId, Guid ItemId, StockMovementKind Kind, decimal Quantity);

/// <summary>
/// R-L44: jede Zeile mit gesetzter Korrektur ≠ «Menge an Lager» bucht die Differenz ein oder aus;
/// leer = keine Korrektur, 0 ist zulässig (im Original nicht möglich, F-L19).
/// </summary>
public static class InventoryCorrection
{
    /// <summary>Die Korrekturbewegungen (nur Zeilen mit Differenz).</summary>
    public static IReadOnlyList<CorrectionPlan> Plan(IReadOnlyList<(ComparisonRow Row, decimal? Corrected)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var plans = new List<CorrectionPlan>();
        foreach (var (row, corrected) in rows)
        {
            ArgumentNullException.ThrowIfNull(row);
            if (corrected is not { } value)
            {
                continue;
            }

            if (value < 0m || value > WarehouseValues.MaxQuantity || !WarehouseValues.HasValidScale(value))
            {
                throw new BusinessRuleViolationException(
                    WarehouseRuleNames.InventoryCorrectionNegative,
                    "Die effektive Lagermenge ist eine Menge ab 0 mit höchstens zwei Nachkommastellen.");
            }

            var difference = value - row.System;
            if (difference > 0m)
            {
                plans.Add(new CorrectionPlan(row.LineId, row.LocationId, row.ItemId, StockMovementKind.Inbound, difference));
            }
            else if (difference < 0m)
            {
                plans.Add(new CorrectionPlan(row.LineId, row.LocationId, row.ItemId, StockMovementKind.Outbound, -difference));
            }
        }

        return plans;
    }
}

/// <summary>
/// R-L08: Lagerhaus-Summen zur Anzeige: Gestelle und Fächer darunter, Volumen = Summe der Fachvolumen.
/// «Verfügbar» und «Belegt» entfallen (im Original ohne Schreiber).
/// </summary>
public static class LocationTotals
{
    /// <summary>Die Summen unter dem Lagerhaus (Struktur ohne gelöschte Orte).</summary>
    public static (int Racks, int Bins, decimal Volume) Of(StorageLocation warehouse, IReadOnlyList<StorageLocation> structure)
    {
        ArgumentNullException.ThrowIfNull(warehouse);
        ArgumentNullException.ThrowIfNull(structure);

        var children = structure
            .Where(location => location.ParentId is not null && !location.IsDeleted)
            .GroupBy(location => location.ParentId!.Value)
            .ToDictionary(group => group.Key, group => group.ToList());

        var racks = 0;
        var bins = 0;
        var volume = 0m;
        var seen = new HashSet<StorageLocationId> { warehouse.Id };
        var pending = new Stack<StorageLocationId>();
        pending.Push(warehouse.Id);
        while (pending.Count > 0)
        {
            if (!children.TryGetValue(pending.Pop(), out var list))
            {
                continue;
            }

            foreach (var child in list)
            {
                if (!seen.Add(child.Id))
                {
                    continue;
                }

                if (child.Kind == StorageLocationKind.Rack)
                {
                    racks++;
                }
                else if (child.Kind == StorageLocationKind.Bin)
                {
                    bins++;
                    volume += child.VolumeM3;
                }

                pending.Push(child.Id);
            }
        }

        return (racks, bins, volume);
    }
}

/// <summary>
/// Zeitraum einer Liste oder einer Suche im Journal (Entwurf «Lager» 8.3 <c>MaxListRangeDays</c>,
/// 8.4 «L6»): Ende nicht vor Beginn, höchstens so viele Tage, beide Tage eingeschlossen.
/// </summary>
public static class ListRange
{
    /// <summary>Tage von <paramref name="from"/> bis <paramref name="to"/>, beide eingeschlossen; 0, wenn das Ende vor dem Beginn liegt.</summary>
    public static int Days(DateOnly from, DateOnly to) => to < from ? 0 : to.DayNumber - from.DayNumber + 1;

    /// <summary>Der Zeitraum ist zulässig (Ende nicht vor Beginn, höchstens <paramref name="maxDays"/> Tage).</summary>
    public static bool IsValid(DateOnly from, DateOnly to, int maxDays) => to >= from && Days(from, to) <= maxDays;
}
