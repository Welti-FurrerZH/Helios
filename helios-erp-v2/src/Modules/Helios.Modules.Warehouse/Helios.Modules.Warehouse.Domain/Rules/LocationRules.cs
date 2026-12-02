using System.Globalization;
using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Domain.Rules;

/// <summary>
/// Regeln der Lagerstruktur (Entwurf «Lager» R-L01 bis R-L04, R-L09, R-L10): rein, ohne Datenzugriff.
/// </summary>
public static class LocationRules
{
    /// <summary>Zusatz eines Fachs im Zollfreilager (OZL).</summary>
    public const string BondedSuffix = "(OZL)";

    /// <summary>Zusatz eines Fachs in der Zollfreizone (ZFL).</summary>
    public const string FreeZoneSuffix = "(ZFL)";

    /// <summary>
    /// R-L09: Reihenfolge der Bezeichnungen je Ebene (de-CH, ohne Gross/Klein); dieselbe für den Baum
    /// (<see cref="LocationTree"/>) und die Kinder eines Orts aus dem Repository.
    /// </summary>
    public static StringComparer LabelOrder { get; } = StringComparer.Create(CultureInfo.GetCultureInfo("de-CH"), ignoreCase: true);

    /// <summary>
    /// R-L01: Lagerhaus → Stockwerk → Gestell → Fach → Container oder Liftvan; Container → Liftvan;
    /// Liftvan nichts.
    /// </summary>
    public static bool CanContain(StorageLocationKind parent, StorageLocationKind child) => (parent, child) switch
    {
        (StorageLocationKind.Warehouse, StorageLocationKind.Floor) => true,
        (StorageLocationKind.Floor, StorageLocationKind.Rack) => true,
        (StorageLocationKind.Rack, StorageLocationKind.Bin) => true,
        (StorageLocationKind.Bin, StorageLocationKind.Container or StorageLocationKind.Liftvan) => true,
        (StorageLocationKind.Container, StorageLocationKind.Liftvan) => true,
        _ => false,
    };

    /// <summary>Fach, Container oder Liftvan: Orte mit Bestand und Freigaben (Arten 4 bis 6).</summary>
    public static bool IsStockLocation(StorageLocationKind kind) =>
        kind is StorageLocationKind.Bin or StorageLocationKind.Container or StorageLocationKind.Liftvan;

    /// <summary>Container und Liftvan: dürfen «nicht im Lager» sein (R-L02) und heissen nach ihrer Nummer.</summary>
    public static bool IsMovable(StorageLocationKind kind) =>
        kind is StorageLocationKind.Container or StorageLocationKind.Liftvan;

    /// <summary>Name der Art für Meldungen.</summary>
    public static string KindName(StorageLocationKind kind) => kind switch
    {
        StorageLocationKind.Warehouse => "Lagerhaus",
        StorageLocationKind.Floor => "Stockwerk",
        StorageLocationKind.Rack => "Gestell",
        StorageLocationKind.Bin => "Fach",
        StorageLocationKind.Container => "Container",
        StorageLocationKind.Liftvan => "Liftvan",
        _ => "Ort",
    };

    /// <summary>
    /// Element des Pfads ohne Zusatz: Container und Liftvan mit ihrer Nummer (ohne Nummer der Name),
    /// alle anderen mit dem Namen. Liftvans heissen nie leer (im Original leer, F-L25).
    /// </summary>
    public static string PathElement(StorageLocationKind kind, string? name, string? number)
    {
        var cleanName = (name ?? string.Empty).Trim();
        var cleanNumber = (number ?? string.Empty).Trim();
        if (IsMovable(kind))
        {
            return cleanNumber.Length > 0 ? cleanNumber : cleanName;
        }

        return cleanName;
    }

    /// <summary>
    /// R-L09: Bezeichnung im Baum. Fach mit « (OZL)» oder « (ZFL)», nur ein Zusatz, OZL hat Vorrang;
    /// Container und Liftvan mit ihrer Nummer.
    /// </summary>
    public static string Label(StorageLocationKind kind, string? name, string? number, bool isBonded, bool isFreeZone)
    {
        var element = PathElement(kind, name, number);
        if (kind != StorageLocationKind.Bin)
        {
            return element;
        }

        return isBonded ? $"{element} {BondedSuffix}"
            : isFreeZone ? $"{element} {FreeZoneSuffix}"
            : element;
    }

    /// <summary>R-L09: Bezeichnung eines Bestands im Baum: «Artikelbezeichnung (V)» bei Verkauf (1), «(M)» bei Miete (3).</summary>
    public static string StockLabel(string? itemName, int groupTypeNumber)
    {
        var name = (itemName ?? string.Empty).Trim();
        return groupTypeNumber switch
        {
            1 => $"{name} (V)",
            3 => $"{name} (M)",
            _ => name,
        };
    }

    /// <summary>R-L10: Bezeichnungen vom Lagerhaus bis zum Ort, mit «/» verbunden (leere ausgelassen).</summary>
    public static string Path(IReadOnlyList<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        return string.Join('/', labels.Where(label => !string.IsNullOrWhiteSpace(label)).Select(label => label.Trim()));
    }

    /// <summary>
    /// R-L10: Pfad in Auswahllisten. Fach mit «; (OZL)» bzw. «; (ZFL)» (OZL hat Vorrang), Quellen
    /// zusätzlich « (Menge)».
    /// </summary>
    /// <param name="path">Pfad nach <see cref="Path"/>.</param>
    /// <param name="isBonded">Fach im Zollfreilager.</param>
    /// <param name="isFreeZone">Fach in der Zollfreizone.</param>
    /// <param name="quantity">Bestand an der Quelle; leer bei Zielen.</param>
    public static string SelectionPath(string? path, bool isBonded, bool isFreeZone, decimal? quantity)
    {
        var text = (path ?? string.Empty).Trim();
        if (isBonded)
        {
            text += "; " + BondedSuffix;
        }
        else if (isFreeZone)
        {
            text += "; " + FreeZoneSuffix;
        }

        if (quantity is { } value)
        {
            text += $" ({WarehouseValues.FormatQuantity(value)})";
        }

        return text;
    }

    /// <summary>R-L04: Löschen nur ohne untergeordnete Orte, ohne Bestand und ohne Belegung; <c>null</c> = löschbar, sonst der Regelname.</summary>
    public static string? CannotDeleteRule(bool hasChildren, bool hasStock, bool hasOccupancy) =>
        hasChildren ? WarehouseRuleNames.LocationHasChildren
        : hasStock ? WarehouseRuleNames.LocationHasStock
        : hasOccupancy ? WarehouseRuleNames.LocationHasOccupancy
        : null;
}
