using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Papers;

namespace Helios.Modules.Order.Application.Papers;

/// <summary>
/// Die Auftragspapiere dieser Fassung (Entwurf Auftrag 5.9; laut A09 4.1, 4.3 und A06 4.1, 4.5).
/// Die Varianten des Originals (Firma 2, Projekt, Einlagerung, Logo, PDF, Etiketten) und die Ablage
/// am Dossier folgen später; den leeren Materialschein baut <c>MaterialSlipFactory.BuildBlank</c>.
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
    /// «Rüstschein» je Etappe (Formular <c>Materialschein.lst</c> aus dem Dossier, Entwurf Materialschein
    /// 4.2): Material (Verkauf und Miete ohne Lagermiete) mit der bestellten Menge, zweispaltig, alle
    /// Adressen der Etappe. Gedruckt hebt er die gedruckten Materialpositionen auf 20 (V-01).
    /// </summary>
    PickingSlip = 2,

    /// <summary>
    /// «Lieferschein» je Etappe (dasselbe Formular aus «Materialschein drucken» und als Anhang der
    /// Agentur-Bestellung): Material mit der Liefermenge, Zeilen ohne Liefermenge entfallen; in den
    /// Bereichen der Einstellung (MS-03) die bestellte Menge. Gedruckt hebt er die gedruckten
    /// Materialpositionen und die Etappe auf 22 (V-01, V-02).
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
        _ => MaterialSlipVariants.From(kind) is { } variant ? MaterialSlipRules.TaskStatusAfterPrint(variant) : null,
    };

    /// <summary>
    /// Status der gedruckten Materialpositionen nach dem Druck; <c>null</c> = keiner
    /// (<c>BL/clsOrder.cs:2077-2085</c>; Regel V-01 in <see cref="MaterialSlipRules"/>).
    /// </summary>
    public static int? PositionStatusAfterPrint(OrderPaperKind kind) =>
        MaterialSlipVariants.From(kind) is { } variant ? MaterialSlipRules.PositionStatusAfterPrint(variant) : null;
}
