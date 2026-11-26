using Helios.Modules.Order.Domain.Calculation;

namespace Helios.Modules.Order.Application.Papers;

/// <summary>
/// Die Auftragspapiere dieser Fassung (Entwurf Auftrag 5.9; laut A09 4.1, 4.3 und A06 4.1, 4.5).
/// Die Varianten des Originals (Firma 2, Projekt, Einlagerung, Logo, PDF, leerer Materialschein,
/// Etiketten) und die Ablage am Dossier folgen später.
/// </summary>
public enum OrderPaperKind
{
    /// <summary>
    /// «Auftragsschein» je Etappe (<c>Auftragsschein.lst</c>, <c>usp_ORDE_LL_InitOrderTask</c>):
    /// Kopf, Etappe, Adressen, zugeteilte Ressourcen, Zusammenzug der bestellten Leistungen,
    /// Volumen der Verkehrsträger. Gedruckt hebt er eine disponierte Etappe auf 26.
    /// </summary>
    OrderSlip = 1,

    /// <summary>
    /// «Rüstschein» je Etappe (<c>Materialschein.lst</c> aus dem Dossier): Positionen der Arten
    /// Verkauf und Miete, Adressen mit «Materialschein». Gedruckt hebt er diese Positionen auf 20.
    /// </summary>
    PickingSlip = 2,

    /// <summary>
    /// «Lieferschein» je Etappe (<c>Materialschein.lst</c> aus «Materialschein drucken»): Inhalt wie
    /// der Rüstschein. Gedruckt hebt er die Positionen und die Etappe auf 22.
    /// </summary>
    DeliveryNote = 3,

    /// <summary>
    /// «Auftragsbestätigung» des ganzen Auftrags (Dokument je Checklistenschritt, im Original Word
    /// über <c>usp_ORDE_WORD_InitOrder</c>): Kopftexte, Etappen mit Positionen je Art, Optionen
    /// getrennt, Verkehrsträger, Zusammenzug mit MwSt. Ändert keinen Status.
    /// </summary>
    Confirmation = 4,
}

/// <summary>Kürzel, Titel und Statuswirkung der Papiere.</summary>
public static class OrderPaperKinds
{
    /// <summary>Alle Papiere in der Reihenfolge der Auswahl.</summary>
    public static IReadOnlyList<OrderPaperKind> All { get; } =
        [OrderPaperKind.OrderSlip, OrderPaperKind.PickingSlip, OrderPaperKind.DeliveryNote, OrderPaperKind.Confirmation];

    /// <summary>Kürzel in der Route, z. B. <c>order-slip</c>.</summary>
    public static string Code(OrderPaperKind kind) => kind switch
    {
        OrderPaperKind.OrderSlip => "order-slip",
        OrderPaperKind.PickingSlip => "picking-slip",
        OrderPaperKind.DeliveryNote => "delivery-note",
        OrderPaperKind.Confirmation => "confirmation",
        _ => string.Empty,
    };

    /// <summary>Liest ein Kürzel der Route (Gross- und Kleinschreibung zählt nicht).</summary>
    public static bool TryParse(string? code, out OrderPaperKind kind)
    {
        foreach (var candidate in All)
        {
            if (string.Equals(Code(candidate), code?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                kind = candidate;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <summary>Titel des Papiers.</summary>
    public static string Title(OrderPaperKind kind) => kind switch
    {
        OrderPaperKind.OrderSlip => "Auftragsschein",
        OrderPaperKind.PickingSlip => "Rüstschein",
        OrderPaperKind.DeliveryNote => "Lieferschein",
        OrderPaperKind.Confirmation => "Auftragsbestätigung",
        _ => "Auftragspapier",
    };

    /// <summary>Gehört das Papier zu einer Etappe (sonst zum ganzen Auftrag)?</summary>
    public static bool IsTaskPaper(OrderPaperKind kind) => kind is not OrderPaperKind.Confirmation;

    /// <summary>
    /// Status der Etappe nach dem Druck (Entwurf 3.9; <c>BL/clsOrder.cs:2030</c>, <c>:2077-2081</c>);
    /// <c>null</c> = keiner. Der Auftragsschein hebt nur disponierte Etappen (ab 25): Die Maske
    /// «Auftragsscheine drucken» zeigt nur solche (laut A06 11.1: «neu zu drucken» = 25).
    /// </summary>
    public static int? TaskStatusAfterPrint(OrderPaperKind kind) => kind switch
    {
        OrderPaperKind.OrderSlip => OrderStatusRules.PaperPrinted,
        OrderPaperKind.DeliveryNote => OrderStatusRules.DeliverySlipPrinted,
        _ => null,
    };

    /// <summary>
    /// Status der gedruckten Positionen (Arten Verkauf und Miete) nach dem Druck; <c>null</c> = keiner
    /// (<c>BL/clsOrder.cs:2077-2085</c>).
    /// </summary>
    public static int? PositionStatusAfterPrint(OrderPaperKind kind) => kind switch
    {
        OrderPaperKind.PickingSlip => OrderStatusRules.Ready,
        OrderPaperKind.DeliveryNote => OrderStatusRules.DeliverySlipPrinted,
        _ => null,
    };
}
