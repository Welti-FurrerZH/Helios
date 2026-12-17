namespace Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

/// <summary>
/// Grenzen einer Scanliste (Entwurf «Scanner-App» WR-S22, WR-S28). Die Höchstzahl der Zeilen ist auch die Grenze eines
/// Buchungsvorgangs von Teil 1 (<c>WmsBookingLimits.MaxLines</c>), damit jede Liste in einem Abschluss bucht.
/// </summary>
public static class DraftLimits
{
    /// <summary>Kleinste Menge eines Mengenartikels.</summary>
    public const decimal MinQuantity = 1;

    /// <summary>Grösste Menge eines Mengenartikels (Eingabe höchstens vier Ziffern).</summary>
    public const decimal MaxQuantity = 9999;

    /// <summary>Höchstens so viele Zeilen je Liste.</summary>
    public const int MaxLines = 2000;

    /// <summary>Länge des Codes einer Zeile (wie <c>ScanText.MaxLength</c>).</summary>
    public const int CodeMaxLength = 200;

    /// <summary>Länge des Platzcodes an Liste und Zeile.</summary>
    public const int TargetCodeMaxLength = 100;

    /// <summary>Ganze Zahl von 1 bis 9'999 (WR-S22).</summary>
    public static bool IsValidQuantity(decimal quantity) =>
        quantity >= MinQuantity && quantity <= MaxQuantity && quantity == decimal.Truncate(quantity);
}
