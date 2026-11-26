namespace Helios.Modules.Order.Domain.Feedback;

/// <summary>
/// Regeln der Amortisation im Reiter «Auftragsdetail» (RF-02, RF-03, RF-08, RF-10). Rein: ohne
/// Datenbank, Uhr und Benutzer.
/// </summary>
/// <remarks>Fundstelle: <c>usp_ORDE_GetPostOrderDetail.sql:111-160</c>, <c>xsPostOrderDetailManager.cs:96-103</c>.</remarks>
public static class AmortizationRules
{
    /// <summary>Art der Artikelgruppe «Verkauf».</summary>
    public const int SaleGroupType = 1;

    /// <summary>Art der Artikelgruppe «Miete».</summary>
    public const int RentGroupType = 3;

    /// <summary>Grösster interner Preis einer Amortisationszeile (Entwurf 5.3).</summary>
    public const decimal MaxUnitPrice = 99_999_999.99m;

    public const string ItemTypeInvalidRule = "order.feedback.item_type_invalid";
    public const string QuantityInvalidRule = "order.feedback.quantity_invalid";
    public const string PriceInvalidRule = "order.feedback.price_invalid";

    /// <summary>
    /// RF-02: Material ist ein Artikel der Art 1 (Verkauf) oder 3 (Miete), der nicht Lagermiete ist.
    /// Es entscheiden die Momentaufnahmen der Position.
    /// </summary>
    public static bool IsMaterial(int groupTypeNumber, bool isWarehouseRent) =>
        IsSelectableItem(groupTypeNumber) && !isWarehouseRent;

    /// <summary>RF-08: Als Zusatzposition wählbar sind Artikel der Arten 1 und 3.</summary>
    public static bool IsSelectableItem(int groupTypeNumber) => groupTypeNumber is SaleGroupType or RentGroupType;

    /// <summary>
    /// RF-03: Vorgabe «Menge Amort.»: Art 3 (Miete) → 0; sonst die Liefermenge, wenn sie grösser als 0
    /// ist, sonst die Menge (<c>GPD:130</c>).
    /// </summary>
    public static decimal DefaultQuantity(int groupTypeNumber, decimal quantity, decimal deliveredQuantity)
    {
        if (groupTypeNumber == RentGroupType)
        {
            return 0m;
        }

        return deliveredQuantity > 0m ? deliveredQuantity : quantity;
    }

    /// <summary>
    /// RF-10: Gesamt = Menge Amort. × Preis, kaufmännisch auf zwei Stellen. Der Server rechnet bei
    /// jedem Speichern (berichtigt F-Rm-14: Im Original bleibt nach einer Preisänderung der alte
    /// Betrag stehen).
    /// </summary>
    public static decimal Amount(decimal amortizedQuantity, decimal unitPrice) =>
        Math.Round(amortizedQuantity * unitPrice, 2, MidpointRounding.AwayFromZero);

    /// <summary>Zusatz zum Artikeltext: «(V)» für Verkauf, «(M)» für Miete, sonst leer (<c>GPD:121-126</c>).</summary>
    public static string TypeSuffix(int groupTypeNumber) => groupTypeNumber switch
    {
        SaleGroupType => "(V)",
        RentGroupType => "(M)",
        _ => string.Empty,
    };
}
