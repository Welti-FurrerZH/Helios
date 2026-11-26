using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Feedback;

/// <summary>
/// Amortisationszeile: die Menge an Verkaufs- und Mietmaterial, die einer Etappe zum internen Preis
/// belastet wird (Tabelle <c>orders.order_position_reports</c>; Altsystem <c>tblPostOrderDetail</c>;
/// Entwurf Rückmeldung 3.5). Eigenes Aggregat mit eigener Versionsmarke.
/// </summary>
/// <remarks>
/// Ohne <see cref="PositionId"/> ist die Zeile eine Zusatzposition aus «Hinzufügen» (RF-08).
/// Nummer, Bezeichnung und Art des Artikels sind eine Momentaufnahme wie bei <see cref="OrderPosition"/>.
/// Der Betrag wird immer gerechnet (RF-10; berichtigt F-Rm-14: Das Original schreibt beim Ändern
/// Menge und Preis, aber nicht den Betrag). Fremdwährung, Abschriften von Menge, Liefermenge und
/// Faktor und der Status der Zeile werden nicht geführt (W-Rm-06; damit entfällt auch F-Rm-16).
/// </remarks>
public sealed class OrderPositionReport : AuditableEntity<OrderPositionReportId>
{
    public const int ItemNumberMaxLength = OrderPosition.ItemNumberMaxLength;
    public const int ItemNameMaxLength = OrderPosition.ItemNameMaxLength;

    private const string Prefix = "order.feedback.";

    private OrderPositionReport(OrderPositionReportId id)
        : base(id)
    {
    }

    private OrderPositionReport()
    {
    }

    /// <summary>Der Auftrag (<c>intOrderID</c>).</summary>
    public OrderEntryId OrderId { get; private set; }

    /// <summary>Die Etappe (<c>intOrderTaskID</c>).</summary>
    public OrderTaskId TaskId { get; private set; }

    /// <summary>Die Position (<c>intOrderDID</c>; 0 wird leer); leer = Zusatzposition.</summary>
    public OrderPositionId? PositionId { get; private set; }

    /// <summary>Der Artikel (<c>intItemID</c>) → Modul Artikel.</summary>
    public Guid ItemId { get; private set; }

    public string ItemNumber { get; private set; } = string.Empty;
    public string ItemName { get; private set; } = string.Empty;

    /// <summary>Art der Artikelgruppe: 1 Verkauf, 3 Miete.</summary>
    public int GroupTypeNumber { get; private set; }

    /// <summary>«Menge Amort.» (<c>decQtyPost</c>).</summary>
    public decimal AmortizedQuantity { get; private set; }

    /// <summary>Interner Preis (<c>decPrice</c>).</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>Gesamt (<c>decGrossAmount</c>): immer <see cref="AmortizationRules.Amount"/>.</summary>
    public decimal Amount { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblPostOrderDetail.intPostOrderDID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Zusatzposition aus «Hinzufügen»: ohne Position des Auftrags.</summary>
    public bool IsAdditional => PositionId is null;

    /// <summary>
    /// Legt eine Amortisationszeile an und rechnet den Betrag (RF-10).
    /// </summary>
    /// <remarks>
    /// Der Artikel muss die Art 1 (Verkauf) oder 3 (Miete) haben (RF-08); Menge und Preis liegen
    /// zwischen 0 und 99999999.99 (Entwurf 5.3). Bei der Datenübernahme (<paramref name="legacyId"/>
    /// gesetzt) gelten nur die Grenzen der Spalten: Altdaten bleiben, wie sie sind.
    /// </remarks>
    /// <param name="id">Id der Zeile.</param>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="positionId">Die Position; leer = Zusatzposition.</param>
    /// <param name="item">Momentaufnahme des Artikels; gelesen werden Id, Nummer, Bezeichnung und Art.</param>
    /// <param name="amortizedQuantity">«Menge Amort.».</param>
    /// <param name="unitPrice">Interner Preis.</param>
    /// <param name="legacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
    public static OrderPositionReport Create(
        OrderPositionReportId id,
        OrderEntryId orderId,
        OrderTaskId taskId,
        OrderPositionId? positionId,
        OrderPositionItem item,
        decimal amortizedQuantity,
        decimal unitPrice,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Amortisationszeile darf nicht leer sein.", nameof(id));
        }

        if (orderId.IsEmpty)
        {
            throw new ArgumentException("Die Amortisationszeile braucht einen Auftrag.", nameof(orderId));
        }

        if (taskId.IsEmpty)
        {
            throw new ArgumentException("Die Amortisationszeile braucht eine Etappe.", nameof(taskId));
        }

        if (positionId is { IsEmpty: true })
        {
            throw new ArgumentException("Die Position darf nicht leer sein; ohne Position ist die Angabe wegzulassen.", nameof(positionId));
        }

        ArgumentNullException.ThrowIfNull(item);
        if (item.ItemId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(Prefix + "item_required", "Die Amortisationszeile braucht einen Artikel.");
        }

        var isImport = legacyId is not null;
        if (!isImport && !AmortizationRules.IsSelectableItem(item.GroupTypeNumber))
        {
            throw new BusinessRuleViolationException(
                AmortizationRules.ItemTypeInvalidRule,
                "Rückgemeldet werden nur Artikel der Arten Verkauf und Miete.");
        }

        var report = new OrderPositionReport(id)
        {
            OrderId = orderId,
            TaskId = taskId,
            PositionId = positionId,
            ItemId = item.ItemId,
            ItemNumber = OrderValues.Text(item.ItemNumber, ItemNumberMaxLength, Prefix + "item_number_too_long", "Die Artikelnummer"),
            ItemName = OrderValues.Text(item.ItemName, ItemNameMaxLength, Prefix + "item_name_too_long", "Die Bezeichnung des Artikels"),
            GroupTypeNumber = OrderValues.NotNegative(item.GroupTypeNumber, AmortizationRules.ItemTypeInvalidRule, "Die Art des Artikels"),
            LegacyId = legacyId,
        };
        report.Apply(amortizedQuantity, unitPrice, isImport);
        return report;
    }

    /// <summary>
    /// Ändert Menge und Preis und rechnet den Betrag neu (RF-10; berichtigt F-Rm-14). Menge und Preis
    /// liegen zwischen 0 und 99999999.99.
    /// </summary>
    public void Change(decimal amortizedQuantity, decimal unitPrice) => Apply(amortizedQuantity, unitPrice, isImport: false);

    private void Apply(decimal amortizedQuantity, decimal unitPrice, bool isImport)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Zeile unberührt.
        var quantity = OrderValues.Quantity(amortizedQuantity, AmortizationRules.QuantityInvalidRule, "Die Menge Amort.");
        var price = isImport
            ? OrderValues.Money(unitPrice, AmortizationRules.PriceInvalidRule, "Der Preis")
            : OrderValues.Number(unitPrice, OrderValues.MoneyScale, AmortizationRules.MaxUnitPrice, AmortizationRules.PriceInvalidRule, "Der Preis");
        if (!isImport && quantity < 0m)
        {
            throw new BusinessRuleViolationException(AmortizationRules.QuantityInvalidRule, "Die Menge Amort. darf nicht negativ sein.");
        }

        if (!isImport && price < 0m)
        {
            throw new BusinessRuleViolationException(AmortizationRules.PriceInvalidRule, "Der Preis darf nicht negativ sein.");
        }

        var amount = OrderValues.Money(AmortizationRules.Amount(quantity, price), Prefix + "amount_invalid", "Der Betrag");

        AmortizedQuantity = quantity;
        UnitPrice = price;
        Amount = amount;
    }
}
