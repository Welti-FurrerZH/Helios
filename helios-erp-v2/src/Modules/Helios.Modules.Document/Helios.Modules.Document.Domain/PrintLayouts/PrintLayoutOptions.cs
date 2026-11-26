namespace Helios.Modules.Document.Domain.PrintLayouts;

/// <summary>Lage des Logos im Briefkopf (entspricht <c>PrintLogoPosition</c> des Druckdokuments).</summary>
public enum PrintLayoutLogoPosition
{
    /// <summary>Links; der Kopftext steht rechts daneben.</summary>
    Left = 0,

    /// <summary>In der Mitte; der Kopftext steht darunter.</summary>
    Center = 1,

    /// <summary>Rechts; der Kopftext steht links daneben.</summary>
    Right = 2,
}

/// <summary>
/// Seite des Adressfensters im Fenstercouvert C5/C6 (entspricht <c>PrintAddressWindowSide</c>
/// des Druckdokuments). Die Infozeilen (Datum, Nummer …) stehen auf der anderen Seite.
/// </summary>
public enum PrintLayoutAddressWindow
{
    /// <summary>Fenster links (Oberkante 45 mm, 25 mm vom linken Rand).</summary>
    Left = 0,

    /// <summary>Fenster rechts, wie beim Schweizer Brief üblich (Oberkante 45 mm, 118 mm vom linken Rand).</summary>
    Right = 1,
}

/// <summary>Schreibweise der Lage des Logos und des Adressfensters in der API.</summary>
public static class PrintLayoutOptionCodes
{
    public const string Left = "left";
    public const string Center = "center";
    public const string Right = "right";

    /// <summary>Alle Lagen des Logos in der Reihenfolge der Auswahl.</summary>
    public static IReadOnlyList<string> LogoPositions { get; } = [Left, Center, Right];

    /// <summary>Beide Seiten des Adressfensters in der Reihenfolge der Auswahl.</summary>
    public static IReadOnlyList<string> AddressWindows { get; } = [Left, Right];

    public static string ToCode(this PrintLayoutLogoPosition position) => position switch
    {
        PrintLayoutLogoPosition.Center => Center,
        PrintLayoutLogoPosition.Right => Right,
        _ => Left,
    };

    public static string ToCode(this PrintLayoutAddressWindow window) =>
        window == PrintLayoutAddressWindow.Right ? Right : Left;

    public static bool TryParseLogoPosition(string? code, out PrintLayoutLogoPosition position)
    {
        switch (code)
        {
            case Left:
                position = PrintLayoutLogoPosition.Left;
                return true;
            case Center:
                position = PrintLayoutLogoPosition.Center;
                return true;
            case Right:
                position = PrintLayoutLogoPosition.Right;
                return true;
            default:
                position = PrintLayoutLogoPosition.Left;
                return false;
        }
    }

    public static bool TryParseAddressWindow(string? code, out PrintLayoutAddressWindow window)
    {
        switch (code)
        {
            case Left:
                window = PrintLayoutAddressWindow.Left;
                return true;
            case Right:
                window = PrintLayoutAddressWindow.Right;
                return true;
            default:
                window = PrintLayoutAddressWindow.Left;
                return false;
        }
    }
}
