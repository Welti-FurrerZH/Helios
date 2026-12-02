using Helios.Modules.Order.Domain.Calculation;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Position einer Etappe (Tabelle <c>orders.order_positions</c>; Altsystem <c>tblOrderDetail</c>;
/// Entwurf Auftrag 3.4).
/// </summary>
/// <remarks>
/// <para>
/// Eigene Zeile mit eigener Versionsmarke. Die Beträge rechnet allein der gemeinsame Rechenkern
/// <c>Helios.Shared.Domain.Pricing</c> (Vertrag 4); die Position übernimmt sein Ergebnis mit
/// <see cref="ApplyCalculation"/>. Bei der Umwandlung einer Offerte und bei der Datenübernahme
/// werden die vorhandenen Beträge auf demselben Weg unverändert übernommen (Vertrag 2.7).
/// </para>
/// <para>
/// Ob die Etappe bearbeitbar ist, prüft der Befehl vorher an der Etappe
/// (<see cref="OrderTask.EnsureEditable"/>): Die Neuberechnung nach einer Änderung am Kopf
/// (R-19) rechnet auch Positionen disponierter Etappen.
/// </para>
/// </remarks>
public sealed class OrderPosition : AuditableEntity<OrderPositionId>
{
    public const int ItemNumberMaxLength = 50;
    public const int ItemNameMaxLength = 500;
    public const int RoomMaxLength = OrderValues.NameMaxLength;

    /// <summary>Regelname, wenn <see cref="ReplaceItem"/> den Artikel nicht ersetzen darf.</summary>
    public const string ReplaceItemNotAllowedRule = "order.position.replace_item_not_allowed";

    private OrderPosition(OrderPositionId id)
        : base(id)
    {
    }

    private OrderPosition()
    {
    }

    /// <summary>Der Auftrag (<c>intOrderID</c>).</summary>
    public OrderEntryId OrderId { get; private set; }

    /// <summary>Die Etappe (<c>intOrderTaskID</c>).</summary>
    public OrderTaskId TaskId { get; private set; }

    /// <summary>Reihenfolge der Erfassung in der Etappe (neu; das Original sortiert nach Schlüssel).</summary>
    public int Sequence { get; private set; }

    public Guid ItemId { get; private set; }
    public string ItemNumber { get; private set; } = string.Empty;
    public string ItemName { get; private set; } = string.Empty;
    public int UnitNumber { get; private set; }
    public int GroupTypeNumber { get; private set; }
    public bool IsWarehouseRent { get; private set; }
    public bool IsDiscountAllowed { get; private set; }
    public bool IsFlatPrice { get; private set; }

    /// <summary>Inland-MwSt.-Code des Artikels (Momentaufnahme); daraus rechnet der Druck die MwSt. (4.6).</summary>
    public Guid? VatCodeId { get; private set; }

    public decimal Quantity { get; private set; } = 1m;
    public decimal Factor { get; private set; }
    public decimal GrossFactor { get; private set; }

    /// <summary>Gelieferte Menge (<c>decQtyDelivered</c>); schreibt das Lager.</summary>
    public decimal DeliveredQuantity { get; private set; }

    public decimal UnitPrice { get; private set; }
    public decimal UnitPriceForeign { get; private set; }

    /// <summary>Rabatt der Zeile in Prozent; nach der Rechnung der wirksame Rabatt (RK-4).</summary>
    public decimal DiscountPercent { get; private set; }

    public decimal NetAmount { get; private set; }
    public decimal Discount1Amount { get; private set; }
    public decimal Discount2Amount { get; private set; }
    public decimal Discount3Amount { get; private set; }
    public decimal Discount4Amount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public decimal NetAmountForeign { get; private set; }
    public decimal Discount1AmountForeign { get; private set; }
    public decimal Discount2AmountForeign { get; private set; }
    public decimal Discount3AmountForeign { get; private set; }
    public decimal Discount4AmountForeign { get; private set; }
    public decimal TotalAmountForeign { get; private set; }

    /// <summary>Status (<c>intStatus</c>, Liste 1092); Vorgabe 15.</summary>
    public int Status { get; private set; } = OrderEntry.CapturedStatus;

    /// <summary>Rechnung (<c>intInvoiceID</c>) → Modul Rechnung; leer = keine.</summary>
    public Guid? InvoiceId { get; private set; }

    public int OrderTypeNumber { get; private set; }
    public string Room { get; private set; } = string.Empty;

    /// <summary>Position des Referenzauftrags, aus der diese entstand (<c>intReferenceOrderDID</c>).</summary>
    public OrderPositionId? SourcePositionId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblOrderDetail.intOrderDID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// Art der Position für den Rechenkern (Vertrag 4.2). Die Abbildung auf <c>PriceLine</c> baut
    /// <c>OrderPricingMapping</c> (Paket 4).
    /// </summary>
    public PriceLineKind Kind => PriceLineKinds.FromItemGroup(GroupTypeNumber, IsWarehouseRent);

    /// <summary>Die Beträge in Hauswährung als Wert des Rechenkerns.</summary>
    public PriceAmounts HomeAmounts =>
        new(NetAmount, Discount1Amount, Discount2Amount, Discount3Amount, Discount4Amount, TotalAmount);

    /// <summary>Die Beträge in Fremdwährung als Wert des Rechenkerns.</summary>
    public PriceAmounts ForeignAmounts =>
        new(NetAmountForeign, Discount1AmountForeign, Discount2AmountForeign, Discount3AmountForeign, Discount4AmountForeign, TotalAmountForeign);

    /// <summary>
    /// Legt eine Position an; alle Beträge sind 0, bis <see cref="ApplyCalculation"/> sie setzt.
    /// </summary>
    /// <param name="id">Id der Position.</param>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="sequence">Reihenfolge der Erfassung in der Etappe, 0 oder grösser.</param>
    /// <param name="item">Momentaufnahme des Artikels.</param>
    /// <param name="data">Eingaben der Position.</param>
    /// <param name="sourcePositionId">Position des Referenzauftrags.</param>
    /// <param name="legacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
    public static OrderPosition Create(
        OrderPositionId id,
        OrderEntryId orderId,
        OrderTaskId taskId,
        int sequence,
        OrderPositionItem item,
        OrderPositionData data,
        OrderPositionId? sourcePositionId = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Position darf nicht leer sein.", nameof(id));
        }

        if (orderId.IsEmpty || taskId.IsEmpty)
        {
            throw new ArgumentException("Die Position braucht einen Auftrag und eine Etappe.", nameof(taskId));
        }

        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(data);

        if (sourcePositionId is { } source && (source.IsEmpty || source == id))
        {
            throw new BusinessRuleViolationException("order.position.source_invalid", "Die Position kann nicht auf sich selbst verweisen.");
        }

        var position = new OrderPosition(id)
        {
            OrderId = orderId,
            TaskId = taskId,
            Sequence = OrderValues.NotNegative(sequence, "order.position.sequence_invalid", "Die Reihenfolge"),
            SourcePositionId = sourcePositionId,
            LegacyId = legacyId,
        };
        position.ApplyItem(item);
        position.Apply(data);
        return position;
    }

    /// <summary>
    /// Ändert die Eingaben. Die Beträge bleiben, bis der Befehl neu rechnet und
    /// <see cref="ApplyCalculation"/> aufruft.
    /// </summary>
    public void Update(OrderPositionData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Apply(data);
    }

    /// <summary>
    /// Übernimmt das Ergebnis des Rechenkerns: den wirksamen Rabatt (RK-4) als Rabatt der Zeile
    /// und alle Beträge in Haus- und Fremdwährung (RK-3 bis RK-6).
    /// </summary>
    public void ApplyCalculation(PriceLineResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Key != Id.Value)
        {
            throw new ArgumentException("Das Ergebnis gehört zu einer anderen Position.", nameof(result));
        }

        const string Rule = "order.position.amount_invalid";
        var discount = OrderValues.Percent(result.EffectiveDiscountPercent, "order.position.discount_invalid", "Der Rabatt");
        var home = CheckAmounts(result.Home, Rule);
        var foreign = CheckAmounts(result.Foreign, Rule);

        DiscountPercent = discount;
        NetAmount = home.Net;
        Discount1Amount = home.Discount1;
        Discount2Amount = home.Discount2;
        Discount3Amount = home.Discount3;
        Discount4Amount = home.Discount4;
        TotalAmount = home.Total;
        NetAmountForeign = foreign.Net;
        Discount1AmountForeign = foreign.Discount1;
        Discount2AmountForeign = foreign.Discount2;
        Discount3AmountForeign = foreign.Discount3;
        Discount4AmountForeign = foreign.Discount4;
        TotalAmountForeign = foreign.Total;
    }

    /// <summary>Hebt den Status an; er sinkt dabei nie (Entwurf 3.9).</summary>
    public void RaiseStatus(int status) => Status = OrderStatusRules.Raise(Status, status);

    /// <summary>
    /// Setzt Rechnung und Status ausdrücklich (Rechnung erfasst 35/45, gelöscht → 30 ohne Rechnung;
    /// Entwurf 6.3). Auch die Datenübernahme setzt so den Stand des Altsystems.
    /// </summary>
    public void SetInvoice(Guid? invoiceId, int status)
    {
        Status = OrderValues.NotNegative(status, "order.position.status_invalid", "Der Status");
        InvoiceId = OrderValues.OptionalId(invoiceId);
    }

    /// <summary>Gelieferte Menge; schreibt das Lager (<c>SetDeliveredQuantity</c>, Entwurf 6.3).</summary>
    public void SetDeliveredQuantity(decimal quantity) =>
        DeliveredQuantity = OrderValues.Quantity(quantity, "order.position.delivered_quantity_invalid", "Die gelieferte Menge");

    /// <summary>
    /// Ersetzt den Artikel durch einen Ersatzartikel (Entwurf Lager R-L30, 6.4): nur, solange nichts
    /// geliefert ist und die Art der Position (<see cref="Kind"/>) gleich bleibt. Die Momentaufnahme
    /// des Artikels wird neu gesetzt; Eingaben (Menge, Faktor, Preise, Rabatt) und Beträge bleiben, bis
    /// der Befehl neu rechnet. Berichtigt das Original, das den Artikel still überschreibt, auch über
    /// eine Lieferung und eine andere Art hinweg (<c>usp_WARE_SaveSimpleRemoval.sql:134</c>).
    /// </summary>
    /// <param name="item">Momentaufnahme des Ersatzartikels.</param>
    /// <exception cref="BusinessRuleViolationException">
    /// <see cref="ReplaceItemNotAllowedRule"/>: Die Position hat schon eine Lieferung, oder der
    /// Ersatzartikel gehört einer anderen Art an.
    /// </exception>
    public void ReplaceItem(OrderPositionItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (DeliveredQuantity != 0m)
        {
            throw new BusinessRuleViolationException(
                ReplaceItemNotAllowedRule,
                "Der Artikel einer Position lässt sich nur ersetzen, solange nichts geliefert ist.");
        }

        if (PriceLineKinds.FromItemGroup(item.GroupTypeNumber, item.IsWarehouseRent) != Kind)
        {
            throw new BusinessRuleViolationException(
                ReplaceItemNotAllowedRule,
                "Der Ersatzartikel muss derselben Art angehören wie der Artikel der Position.");
        }

        ApplyItem(item);
    }

    /// <summary>Die Momentaufnahme des Artikels als Wert, z. B. um die Position zu kopieren.</summary>
    public OrderPositionItem ToItem() =>
        new(ItemId, ItemNumber, ItemName, UnitNumber, GroupTypeNumber, IsWarehouseRent, IsDiscountAllowed, IsFlatPrice, VatCodeId);

    /// <summary>Die Eingaben als Wert, z. B. um die Position zu kopieren.</summary>
    public OrderPositionData ToData() => new()
    {
        Quantity = Quantity,
        Factor = Factor,
        UnitPrice = UnitPrice,
        UnitPriceForeign = UnitPriceForeign,
        DiscountPercent = DiscountPercent,
        GrossFactor = GrossFactor,
        OrderTypeNumber = OrderTypeNumber,
        Room = Room,
    };

    private static PriceAmounts CheckAmounts(PriceAmounts amounts, string rule)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        return new PriceAmounts(
            OrderValues.Money(amounts.Net, rule, "Der Nettobetrag"),
            OrderValues.Money(amounts.Discount1, rule, "Der Rabattbetrag 1"),
            OrderValues.Money(amounts.Discount2, rule, "Der Rabattbetrag 2"),
            OrderValues.Money(amounts.Discount3, rule, "Der Rabattbetrag 3"),
            OrderValues.Money(amounts.Discount4, rule, "Der Rabattbetrag 4"),
            OrderValues.Money(amounts.Total, rule, "Der Gesamtbetrag"));
    }

    private void ApplyItem(OrderPositionItem item)
    {
        if (item.ItemId == Guid.Empty)
        {
            throw new BusinessRuleViolationException("order.position.item_required", "Die Position braucht einen Artikel.");
        }

        var number = OrderValues.Text(item.ItemNumber, ItemNumberMaxLength, "order.position.item_number_too_long", "Die Artikelnummer");
        var name = OrderValues.Text(item.ItemName, ItemNameMaxLength, "order.position.item_name_too_long", "Die Bezeichnung des Artikels");
        var unit = OrderValues.NotNegative(item.UnitNumber, "order.position.unit_invalid", "Die Einheit");
        var group = OrderValues.NotNegative(item.GroupTypeNumber, "order.position.group_type_invalid", "Die Art der Artikelgruppe");

        ItemId = item.ItemId;
        ItemNumber = number;
        ItemName = name;
        UnitNumber = unit;
        GroupTypeNumber = group;
        IsWarehouseRent = item.IsWarehouseRent;
        IsDiscountAllowed = item.IsDiscountAllowed;
        IsFlatPrice = item.IsFlatPrice;
        VatCodeId = OrderValues.OptionalId(item.VatCodeId);
    }

    private void Apply(OrderPositionData data)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Position unberührt.
        const string Prefix = "order.position.";
        var quantity = OrderValues.Quantity(data.Quantity, Prefix + "quantity_invalid", "Die Menge");
        var factor = OrderValues.Quantity(data.Factor, Prefix + "factor_invalid", "Der Faktor");
        var grossFactor = OrderValues.Quantity(data.GrossFactor, Prefix + "factor_invalid", "Der Faktor brutto");
        var price = OrderValues.Money(data.UnitPrice, Prefix + "price_invalid", "Der Preis");
        var priceForeign = OrderValues.Money(data.UnitPriceForeign, Prefix + "price_invalid", "Der Preis in Fremdwährung");
        var discount = OrderValues.Percent(data.DiscountPercent, Prefix + "discount_invalid", "Der Rabatt");
        var orderType = OrderValues.NotNegative(data.OrderTypeNumber, Prefix + "order_type_invalid", "Die Auftragsart");
        var room = OrderValues.Text(data.Room, RoomMaxLength, Prefix + "room_too_long", "Der Raum");

        Quantity = quantity;
        Factor = factor;
        GrossFactor = grossFactor;
        UnitPrice = price;
        UnitPriceForeign = priceForeign;
        DiscountPercent = discount;
        OrderTypeNumber = orderType;
        Room = room;
    }
}
