using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Common;

/// <summary>Titel und Zuordnungen der Funktionen (Texte fest deutsch wie heute, WR-S54; Menü <c>APP/AppShell.cs</c>).</summary>
public static class ScanFunctionTexts
{
    /// <summary>Titel der Seite.</summary>
    public static string Title(ScanFunction function) => function switch
    {
        ScanFunction.AddSerials => "Hinzufügen",
        ScanFunction.StoreIn => "Einlagern",
        ScanFunction.Dispose => "Entsorgen",
        ScanFunction.TransferOut => "Umlagern Ausgang",
        ScanFunction.TransferIn => "Umlagern Eingang",
        ScanFunction.OrderIssue => "Auftrag Auslagern",
        ScanFunction.OrderReceipt => "Auftrag Einlagern",
        _ => function.ToString(),
    };

    /// <summary>Richtung der Etappe einer Auftragsfunktion; <c>null</c> bei freien Funktionen.</summary>
    public static WmsDirection? DirectionOf(ScanFunction function) => function switch
    {
        ScanFunction.OrderIssue => WmsDirection.Issue,
        ScanFunction.OrderReceipt => WmsDirection.Receipt,
        _ => null,
    };

    /// <summary>Auftragsfunktion einer Richtung.</summary>
    public static ScanFunction FunctionOf(WmsDirection direction) =>
        direction == WmsDirection.Issue ? ScanFunction.OrderIssue : ScanFunction.OrderReceipt;

    /// <summary>Die Funktion verlangt einen gescannten Platz für den Abschluss (WR-S25, WR-S43).</summary>
    public static bool NeedsTarget(ScanFunction function) =>
        function is ScanFunction.StoreIn or ScanFunction.TransferIn;
}
