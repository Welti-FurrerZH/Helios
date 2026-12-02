using System.Globalization;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Papers;

namespace Helios.Modules.Order.Application.Papers.MaterialSlips;

/// <summary>
/// Zeilen des Materials und ihre Verteilung auf zwei Hälften (MS-01 bis MS-05; Original
/// <c>usp_ORDE_GetOrderDetailSalesRent.sql</c> und <c>usp_ORDE_LL_InitOrderTaskDeliveryNote.sql:747-835</c>).
/// Rein: liest nur die übergebenen Positionen.
/// </summary>
public static class MaterialSlipLayout
{
    private static readonly StringComparer _byText = StringComparer.Create(CultureInfo.GetCultureInfo("de-CH"), ignoreCase: true);

    /// <summary>
    /// Die Zeilen eines Rüst- oder Lieferscheins: nicht gelöschte Materialpositionen (MS-01), Menge nach
    /// MS-02 (Zeilen ohne Menge entfallen), Text mit « (V)»/« (M)» (MS-04), sortiert nach Text (de-CH,
    /// ohne Gross/Klein), bei gleichem Text nach der Reihenfolge der Erfassung (MS-05).
    /// </summary>
    public static IReadOnlyList<MaterialSlipLine> Lines(MaterialSlipVariant variant, bool showOrderedQuantity, IEnumerable<OrderPosition> positions)
    {
        ArgumentNullException.ThrowIfNull(positions);
        return Printed(variant, showOrderedQuantity, positions)
            .Select(entry => new MaterialSlipLine(entry.Position.Id.Value, ItemText(entry.Position), entry.Quantity))
            .ToList();
    }

    /// <summary>
    /// Die Zeilen des leeren Scheins (MS-11): Artikel der Arten Verkauf und Miete mit der Bezeichnung
    /// ohne « (V)»/« (M)» (MS-04), ohne Menge, sortiert nach Bezeichnung (bei Gleichheit nach Nummer).
    /// </summary>
    public static IReadOnlyList<MaterialSlipLine> CatalogueLines(IEnumerable<MaterialSlipCatalogItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items
            .Where(item => item is not null && MaterialSlipRules.IsMaterial(item.Kind))
            .Select(item => (Item: item, Text: (item.Name ?? string.Empty).Trim()))
            .OrderBy(entry => entry.Text, _byText)
            .ThenBy(entry => entry.Item.Number ?? string.Empty, StringComparer.Ordinal)
            .Select(entry => new MaterialSlipLine(null, entry.Text, null))
            .ToList();
    }

    /// <summary>
    /// MS-05: Zweispaltig. Links die ersten ⌈n/2⌉ Zeilen, rechts der Rest, Zeile für Zeile gepaart; bei
    /// ungerader Zahl bleibt rechts die letzte Zeile leer.
    /// </summary>
    public static IReadOnlyList<MaterialSlipRow> Pair(IReadOnlyList<MaterialSlipLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var left = MaterialSlipRules.LeftColumnRows(lines.Count);
        var rows = new List<MaterialSlipRow>(left);
        for (var index = 0; index < left; index++)
        {
            var right = left + index;
            rows.Add(new MaterialSlipRow(lines[index], right < lines.Count ? lines[right] : null));
        }

        return rows;
    }

    /// <summary>Die gedruckten Positionen mit ihrer Menge, in der Reihenfolge des Scheins.</summary>
    internal static IReadOnlyList<(OrderPosition Position, decimal Quantity)> Printed(
        MaterialSlipVariant variant,
        bool showOrderedQuantity,
        IEnumerable<OrderPosition> positions)
    {
        var printed = new List<(OrderPosition Position, decimal Quantity, string Text)>();
        foreach (var position in positions)
        {
            if (position is null || position.IsDeleted || !MaterialSlipRules.IsMaterial(position.GroupTypeNumber, position.IsWarehouseRent))
            {
                continue;
            }

            if (MaterialSlipRules.PrintedQuantity(variant, showOrderedQuantity, position.Quantity, position.DeliveredQuantity) is { } quantity)
            {
                printed.Add((position, quantity, ItemText(position)));
            }
        }

        return printed
            .OrderBy(entry => entry.Text, _byText)
            .ThenBy(entry => entry.Position.Sequence)
            .Select(entry => (entry.Position, entry.Quantity))
            .ToList();
    }

    /// <summary>MS-04: Bezeichnung der Position (Momentaufnahme, An-01) mit « (V)» bzw. « (M)».</summary>
    private static string ItemText(OrderPosition position) =>
        position.ItemName.Trim() + MaterialSlipRules.KindSuffix(position.Kind);
}
