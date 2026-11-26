using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Abgeleitete Summen eines Auftrags, eine Zeile je Auftrag (Tabelle <c>orders.order_totals</c>;
/// Entwurf Auftrag 3.7). Schlüssel ist die Id des Auftrags.
/// </summary>
/// <remarks>
/// <para>
/// Die Summen liegen in einer eigenen Zeile, damit das Speichern einer Position die Versionsmarke
/// des Kopfs nicht ändert (Entwurf 3.1). Sie sind die Summen der Zeilen aus dem Rechenkern
/// (<c>PriceCalculation.LineTotals</c>; RK-8, RK-9). Im Pauschal-Modus gilt für Abnehmer der
/// Pauschalbetrag des Kopfs statt <see cref="TotalAmount"/> (R-21, 4.4).
/// </para>
/// <para>
/// Herkunft im Altsystem: <c>decNetFlatRate</c>, <c>decDiscAmount</c>, <c>decGrossFlatRate</c> und
/// die <c>FC</c>-Spalten von <c>tblOrder</c>, wenn <c>IsFlatRate = 0</c>. Das Altsystem führt nur
/// den Rabattbetrag der Stufe 1 in der Summe; die Stufen 2–4 sind neu ausgewiesen (F-04, R-13).
/// </para>
/// </remarks>
public sealed class OrderTotals : AuditableEntity<OrderEntryId>
{
    private OrderTotals(OrderEntryId orderId)
        : base(orderId)
    {
    }

    private OrderTotals()
    {
    }

    /// <summary>Der Auftrag; zugleich Schlüssel der Zeile.</summary>
    public OrderEntryId OrderId => Id;

    public decimal NetAmount { get; private set; }
    public decimal Discount1Amount { get; private set; }
    public decimal Discount2Amount { get; private set; }
    public decimal Discount3Amount { get; private set; }
    public decimal Discount4Amount { get; private set; }

    /// <summary>Summe der vier Rabattstufen (R-13).</summary>
    public decimal DiscountAmount { get; private set; }

    /// <summary>Gesamtbetrag; bei Hauswährung CHF auf 5 Rappen gerundet (R-11).</summary>
    public decimal TotalAmount { get; private set; }

    public decimal NetAmountForeign { get; private set; }
    public decimal Discount1AmountForeign { get; private set; }
    public decimal Discount2AmountForeign { get; private set; }
    public decimal Discount3AmountForeign { get; private set; }
    public decimal Discount4AmountForeign { get; private set; }
    public decimal DiscountAmountForeign { get; private set; }
    public decimal TotalAmountForeign { get; private set; }

    /// <summary>Zeitpunkt der letzten Rechnung; leer, solange nie gerechnet wurde.</summary>
    public DateTimeOffset? CalculatedAt { get; private set; }

    /// <summary>Legt die Summen eines Auftrags an: alle 0 (R-14).</summary>
    public static OrderTotals Create(OrderEntryId orderId)
    {
        if (orderId.IsEmpty)
        {
            throw new ArgumentException("Die Summen brauchen einen Auftrag.", nameof(orderId));
        }

        return new OrderTotals(orderId);
    }

    /// <summary>Übernimmt die Summen aus dem Rechenkern.</summary>
    /// <param name="totals">Die Summen (<c>PriceCalculation.LineTotals</c>).</param>
    /// <param name="calculatedAt">Zeitpunkt der Rechnung.</param>
    public void Apply(PriceTotals totals, DateTimeOffset calculatedAt)
    {
        ArgumentNullException.ThrowIfNull(totals);
        const string Rule = "order.totals.amount_invalid";
        var home = totals.Home;
        var foreign = totals.Foreign;

        var net = OrderValues.Money(home.Net, Rule, "Die Nettosumme");
        var discount1 = OrderValues.Money(home.Discount1, Rule, "Der Rabatt 1");
        var discount2 = OrderValues.Money(home.Discount2, Rule, "Der Rabatt 2");
        var discount3 = OrderValues.Money(home.Discount3, Rule, "Der Rabatt 3");
        var discount4 = OrderValues.Money(home.Discount4, Rule, "Der Rabatt 4");
        var total = OrderValues.Money(home.Total, Rule, "Die Gesamtsumme");
        var netForeign = OrderValues.Money(foreign.Net, Rule, "Die Nettosumme in Fremdwährung");
        var discount1Foreign = OrderValues.Money(foreign.Discount1, Rule, "Der Rabatt 1 in Fremdwährung");
        var discount2Foreign = OrderValues.Money(foreign.Discount2, Rule, "Der Rabatt 2 in Fremdwährung");
        var discount3Foreign = OrderValues.Money(foreign.Discount3, Rule, "Der Rabatt 3 in Fremdwährung");
        var discount4Foreign = OrderValues.Money(foreign.Discount4, Rule, "Der Rabatt 4 in Fremdwährung");
        var totalForeign = OrderValues.Money(foreign.Total, Rule, "Die Gesamtsumme in Fremdwährung");

        NetAmount = net;
        Discount1Amount = discount1;
        Discount2Amount = discount2;
        Discount3Amount = discount3;
        Discount4Amount = discount4;
        DiscountAmount = discount1 + discount2 + discount3 + discount4;
        TotalAmount = total;
        NetAmountForeign = netForeign;
        Discount1AmountForeign = discount1Foreign;
        Discount2AmountForeign = discount2Foreign;
        Discount3AmountForeign = discount3Foreign;
        Discount4AmountForeign = discount4Foreign;
        DiscountAmountForeign = discount1Foreign + discount2Foreign + discount3Foreign + discount4Foreign;
        TotalAmountForeign = totalForeign;
        CalculatedAt = calculatedAt;
    }

    /// <summary>Die Summen in Hauswährung als Wert des Rechenkerns.</summary>
    public PriceAmounts HomeAmounts =>
        new(NetAmount, Discount1Amount, Discount2Amount, Discount3Amount, Discount4Amount, TotalAmount);

    /// <summary>Die Summen in Fremdwährung als Wert des Rechenkerns.</summary>
    public PriceAmounts ForeignAmounts =>
        new(NetAmountForeign, Discount1AmountForeign, Discount2AmountForeign, Discount3AmountForeign, Discount4AmountForeign, TotalAmountForeign);
}
