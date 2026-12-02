namespace Helios.Modules.Warehouse.Domain.Rental.Rules;

/// <summary>
/// Umsetzung der Journalzeilen des Altsystems (Entwurf Mietkonto 7.4): Art aus Bewegungstyp und Text, Merker
/// «im Mietverlauf erfasst» aus <c>intInvoiceItemPeriodID</c> und Text. Texte werden wie im Original ohne
/// Rücksicht auf Gross- und Kleinschreibung verglichen (SQL Server, <c>LIKE</c>).
/// </summary>
public static class RentLegacyEntryKinds
{
    /// <summary>Text der Verkaufsbuchung im Altsystem (<c>Sale:140</c>).</summary>
    public const string SaleMarker = "Verkauf ausstehender Saldo";

    /// <summary>Beginn des Texts der automatischen Rücknahme (<c>AutoClose:75</c>).</summary>
    public const string AutoReturnMarker = "Automatische Rücknahme";

    /// <summary>Beginn des Texts einer Korrekturbuchung.</summary>
    public const string CorrectionMarker = "Korrekturbuchung";

    /// <summary>Teiltext, den der Mietverlauf des Originals als Verkauf liest (<c>History:141</c>).</summary>
    public const string HistorySaleMarker = "Verkauf";

    /// <summary>
    /// Art 1 → Lieferung; sonst Text enthält «Verkauf ausstehender Saldo» → Verkauf, beginnt mit «Automatische
    /// Rücknahme» → automatische Rücknahme, beginnt mit «Korrekturbuchung» → Korrektur, sonst Rücknahme.
    /// </summary>
    /// <param name="moveType"><c>intMoveType</c>.</param>
    /// <param name="text"><c>strText</c>.</param>
    public static RentEntryKind FromLegacy(int moveType, string? text)
    {
        if (moveType == (int)RentMoveType.Delivery)
        {
            return RentEntryKind.Delivery;
        }

        var value = (text ?? string.Empty).TrimStart();
        if (value.Contains(SaleMarker, StringComparison.OrdinalIgnoreCase))
        {
            return RentEntryKind.Sale;
        }

        if (value.StartsWith(AutoReturnMarker, StringComparison.OrdinalIgnoreCase))
        {
            return RentEntryKind.AutoReturn;
        }

        return value.StartsWith(CorrectionMarker, StringComparison.OrdinalIgnoreCase)
            ? RentEntryKind.Correction
            : RentEntryKind.Return;
    }

    /// <summary><c>intMoveType</c>: 1 → Lieferung, jeder andere Wert (auch leer) → Rücknahme (wie <c>Book:61</c>).</summary>
    public static RentMoveType MoveTypeFromLegacy(int? moveType) =>
        moveType == (int)RentMoveType.Delivery ? RentMoveType.Delivery : RentMoveType.Return;

    /// <summary>
    /// «Im Mietverlauf erfasst»: wahr bei jedem Wert ≠ 0 (Merker 999'999'999 oder Verweis einer
    /// Rechnungsperiode) oder wenn der Text «Verkauf» nicht enthält (das Original erfasst nur Zeilen mit 0 und
    /// «Verkauf» im Text, <c>History:141-142</c>).
    /// </summary>
    /// <param name="invoicePeriodId"><c>intInvoiceItemPeriodID</c>; leer gilt als 0.</param>
    /// <param name="text"><c>strText</c>.</param>
    public static bool IsRecordedInHistory(int invoicePeriodId, string? text) =>
        invoicePeriodId != 0 || !(text ?? string.Empty).Contains(HistorySaleMarker, StringComparison.OrdinalIgnoreCase);
}
